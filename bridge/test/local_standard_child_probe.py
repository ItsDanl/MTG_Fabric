"""Prove private Java Local Standard launch, mutual authentication, ownership and genuine Forge play."""
import argparse
import hashlib
import hmac
import json
import os
from pathlib import Path
import queue
import re
import secrets
import shutil
import socket
import subprocess
import tempfile
import threading
import time

from standard_loopback_probe import CREATURES, MAIN, require

MAGIC = "MTGFABRIC-LOCAL-STANDARD/1"
READY = re.compile(r"^READY LOCAL-STANDARD 127\.0\.0\.1:(\d+)$")
HEX64 = re.compile(r"[0-9a-f]{64}")


class Child:
    def __init__(self, jar, assets, base, name, args=None, record=None, silence=False, rotated=False,
                 wrong_profile=False, reused_profile=False, too_many_cards=False):
        self.root = base / name
        self.root.mkdir()
        self.log = self.root / "child.log"
        self.session = secrets.token_hex(16)
        self.secret = secrets.token_bytes(32)
        self.pending = queue.Queue()
        self.port = None
        human, ai = self.root / "private-human-list.txt", self.root / "private-ai-list.txt"
        human.write_text(MAIN, encoding="utf-8")
        ai_text = "Deck\n60 Plains\n\nSideboard:\n1 Plains\n"
        if rotated:
            ai_text = "Deck\n59 Mountain\n1 Sol Ring (C21) 263\n"
        if too_many_cards:
            ai_text = "Deck\n250 Plains\n\nSideboard:\n7 Plains\n"
        ai.write_text(ai_text, encoding="utf-8")
        profile = self.root / "profile"
        profile.mkdir()
        env = os.environ.copy()
        for name in ("APPDATA", "LOCALAPPDATA", "HOME", "USERPROFILE", "TEMP"):
            directory = profile / name
            directory.mkdir()
            env[name] = str(directory)
        env["TMP"] = env["TEMP"]
        env["TMPDIR"] = env["TEMP"]
        if reused_profile:
            (profile / ".local-standard-used").touch()
        home = env["USERPROFILE"] if wrong_profile else env["HOME"]
        launch = ["java", "-Djava.awt.headless=true", "-Dfile.encoding=UTF-8", "-Duser.home=" + home,
                  "-Djava.io.tmpdir=" + env["TEMP"], "-cp", str(jar), "mtgbridge.human.LocalStandardServer",
                  "--local-standard-v1", "--bind", "127.0.0.1", "--port", "0",
                  str(self.root), str(assets), str(human), str(ai)]
        if args is not None:
            launch = args(launch)
        self.process = subprocess.Popen(launch, stdin=subprocess.PIPE, stdout=subprocess.PIPE, stderr=subprocess.STDOUT,
                                        cwd=self.root, env=env)

        def drain():
            with self.log.open("w", encoding="utf-8") as log:
                for line in self.process.stdout:
                    message = line.decode("utf-8", errors="replace")
                    log.write(message)
                    log.flush()
                    self.pending.put(message.rstrip("\r\n"))
            self.pending.put(None)

        self.reader = threading.Thread(target=drain, daemon=True)
        self.reader.start()
        if not silence:
            actual = record if record is not None else f"{MAGIC} START {self.session} {self.secret.hex()}\n"
            try:
                self.process.stdin.write(actual.encode("ascii"))
                self.process.stdin.flush()
            except BrokenPipeError:
                pass  # option rejection may exit before the sender writes

    def ready(self):
        until = time.monotonic() + 60
        while True:
            try:
                line = self.pending.get(timeout=max(.1, until - time.monotonic()))
            except queue.Empty:
                raise AssertionError(f"No READY from {self.log}") from None
            require(line is not None, f"Child exited before READY; see {self.log}")
            match = READY.fullmatch(line)
            if match:
                require(1 <= int(match.group(1)) <= 65535, "invalid ready port")
                self.port = int(match.group(1))
                return self.port

    def end(self, expected, timeout=15):
        actual = self.process.wait(timeout=timeout)
        self.reader.join(3)
        output = self.log.read_text(encoding="utf-8")
        require(self.secret.hex() not in output, "owner secret leaked in child output")
        require(actual == expected, f"Unexpected exit {actual}, expected {expected}; see {self.log}")
        return output

    def connect(self):
        return socket.create_connection(("127.0.0.1", self.port), timeout=4)

    def close_owner(self):
        try:
            self.process.stdin.close()
        except BrokenPipeError:
            pass

    def __enter__(self):
        return self

    def __exit__(self, *_):
        self.close_owner()
        if self.process.poll() is None:
            self.process.terminate()
            self.process.wait(timeout=10)
        self.reader.join(3)


def wire(peer, *fields):
    peer.sendall((" ".join(fields) + "\n").encode("ascii"))


def read_line(peer):
    # No reader buffer beyond the handshake line: the real Forge driver receives every JSON byte intact.
    line = bytearray()
    for _ in range(301):
        char = peer.recv(1)
        require(char, "peer disconnected during handshake")
        if char == b"\n":
            return line.decode("ascii")
        line.extend(char)
    raise AssertionError("oversized child handshake line")


def closed_without_state(peer):
    try:
        require(peer.recv(4096) == b"", "failed peer received data before proof or remained open")
    except ConnectionResetError:
        pass


def sign(key, role, session, port, client_nonce, server_nonce):
    return hmac.new(key, f"{MAGIC} {role} {session} {port} {client_nonce} {server_nonce}\n".encode("ascii"),
                    hashlib.sha256).hexdigest()


def challenge(child, peer, client_nonce):
    wire(peer, MAGIC, "HELLO", child.session, client_nonce)
    fields = read_line(peer).split(" ")
    require(len(fields) == 6 and fields[:4] == [MAGIC, "CHALLENGE", child.session, client_nonce],
            "wrong mode/session/nonce in child challenge")
    server_nonce, server_proof = fields[4:]
    require(HEX64.fullmatch(server_nonce) and HEX64.fullmatch(server_proof), "malformed challenge")
    real_proof = sign(child.secret, "server-challenge", child.session, child.port, client_nonce, server_nonce)
    require(hmac.compare_digest(server_proof, real_proof), "child did not prove it owns this launch")
    wrong_port = 1 if child.port == 65535 else child.port + 1
    require(not hmac.compare_digest(server_proof, sign(child.secret, "server-challenge", child.session, wrong_port,
                                                       client_nonce, server_nonce)), "challenge not bound to selected endpoint")
    return server_nonce, server_proof


def authenticate(child, peer):
    nonce = secrets.token_hex(32)
    server_nonce, _ = challenge(child, peer, nonce)
    prove = sign(child.secret, "client-proof", child.session, child.port, nonce, server_nonce)
    wire(peer, MAGIC, "PROVE", child.session, prove)
    final = read_line(peer).split(" ")
    require(len(final) == 4 and final[:3] == [MAGIC, "ACCEPT", child.session] and HEX64.fullmatch(final[3]),
            "expected authenticated accept before any game data")
    expected = sign(child.secret, "server-accept", child.session, child.port, nonce, server_nonce)
    require(hmac.compare_digest(final[3], expected), "child did not prove admission for this exact session")


def reject_peers(child):
    with child.connect() as peer:
        wire(peer, "MTGFABRIC-COMMANDER/1", "HELLO", child.session, secrets.token_hex(32))
        closed_without_state(peer)
    with child.connect() as peer:
        wire(peer, MAGIC, "HELLO", secrets.token_hex(16), secrets.token_hex(32))
        closed_without_state(peer)
    with child.connect() as peer:
        peer.sendall(b"X" * 350 + b"\n")
        closed_without_state(peer)
    with child.connect() as peer:
        peer.sendall(b'{"type":"join","name":"before-auth"}\n')
        closed_without_state(peer)
    nonce = secrets.token_hex(32)
    with child.connect() as peer:
        server_nonce, _ = challenge(child, peer, nonce)
        stale = sign(child.secret, "client-proof", child.session, child.port, nonce, server_nonce)
        # Challenge is not admission. The initial unauthenticated peer must eventually be closed.
        closed_without_state(peer)
    with child.connect() as peer:
        fresh, _ = challenge(child, peer, nonce)
        require(fresh != server_nonce, "child reused a challenge nonce")
        wire(peer, MAGIC, "PROVE", child.session, stale)
        closed_without_state(peer)
    with child.connect() as peer:
        nonce = secrets.token_hex(32)
        _, reflected = challenge(child, peer, nonce)
        wire(peer, MAGIC, "PROVE", child.session, reflected)
        closed_without_state(peer)
    with child.connect() as peer:
        nonce = secrets.token_hex(32)
        server_nonce, _ = challenge(child, peer, nonce)
        wrong = sign(secrets.token_bytes(32), "client-proof", child.session, child.port, nonce, server_nonce)
        wire(peer, MAGIC, "PROVE", child.session, wrong)
        closed_without_state(peer)
    with child.connect() as peer:
        nonce = secrets.token_hex(32)
        server_nonce, _ = challenge(child, peer, nonce)
        correct = sign(child.secret, "client-proof", child.session, child.port, nonce, server_nonce)
        wire(peer, MAGIC, "PROVE", secrets.token_hex(16), correct)
        closed_without_state(peer)
    print("PASS wrong wire mode, stale/mismatched session, oversize/plain JSON, missing/wrong/reflected/replayed proof; no seat or game state")


def assert_closed_port(port):
    try:
        other = socket.create_connection(("127.0.0.1", port), timeout=2)
    except (ConnectionRefusedError, TimeoutError):
        return
    other.close()
    raise AssertionError("child still accepts additional connections")


def play_authenticated(peer, log_path):
    updates = queue.Queue()
    peer.settimeout(None)

    def pump():
        try:
            with peer.makefile("r", encoding="utf-8") as stream:
                for line in stream:
                    updates.put(json.loads(line))
        finally:
            updates.put(None)

    threading.Thread(target=pump, daemon=True).start()
    mine = None
    state, buttons, selection, prompt = {}, {}, {}, {}
    generation, acted, last_change = 0, -1, 0
    opener = mountain = creature = conceded = False
    played_ids = set()
    until = time.monotonic() + 85
    with log_path.open("w", encoding="utf-8") as transcript:
        def send(**message):
            transcript.write(">> " + json.dumps(message) + "\n")
            transcript.flush()
            peer.sendall((json.dumps(message) + "\n").encode("utf-8"))

        def action(name, **fields):
            send(type="action", action=name, **fields)

        while time.monotonic() < until:
            try:
                message = updates.get(timeout=.06)
            except queue.Empty:
                message = {}
            require(message is not None, "Forge disconnected without gameOver")
            kind = message.get("type")
            if kind:
                transcript.write("<< " + json.dumps(message) + "\n")
                transcript.flush()
            if kind == "hello":
                require(message.get("gameType") == "Standard" and message.get("seat") == 1
                        and "token" not in message and "gameId" not in message, "wrong game or rejoin state")
            elif kind == "openView":
                require(len(message["myPlayerIds"]) == 1, "unexpected controlled seats")
                mine = message["myPlayerIds"][0]
            elif kind == "state":
                state = message
                require(all(not p.get("command") and not p.get("commanderIds") for p in state["players"]),
                        "Standard inherited a command zone")
                require(all(not p.get("hand") for p in state["players"] if p["id"] != mine), "opponent hand leaked")
            elif kind == "buttons":
                buttons = message
            elif kind == "prompt":
                prompt = message
                generation += 1
            elif kind == "selection":
                selection = message
            elif kind == "request":
                defaults = {"confirm": {"index": message.get("default", 0)},
                            "option": {"index": message.get("default", 0)},
                            "number": {"value": message.get("initial", "0")},
                            "order": {"indices": list(range(len(message.get("options", []))))}}
                minimum = max(message.get("min", 0), int(message.get("kind") == "chooseAbility"))
                send(type="reply", requestId=message["requestId"],
                     **defaults.get(message.get("kind"), {"indices": list(range(minimum))}))
            elif kind in ("error", "lobby", "presence"):
                raise AssertionError("ordinary lobby/rejoin path entered the local duel")
            elif kind == "gameOver":
                require(opener and mountain and creature and conceded and not message["draw"]
                        and message["winner"] == "Local opponent" and len(message["seats"]) == 2,
                        "missing verified Standard opening, native effects or result")
                return
            if kind in ("prompt", "buttons", "selection"):
                last_change = time.monotonic()
            player = next((p for p in state.get("players", []) if p["id"] == mine), None)
            if player is None:
                continue
            mountain |= any(c["name"] == "Mountain" for c in player["battlefield"])
            creature |= any(c["id"] in played_ids and c["name"] in CREATURES for c in player["battlefield"])
            if mountain and creature and not conceded:
                action("concede")
                conceded = True
            if conceded or not generation or acted == generation or time.monotonic() - last_change < .10:
                continue
            ok = buttons.get("ok", {})
            cancel = buttons.get("cancel", {})
            if not (ok.get("enabled") or cancel.get("enabled")):
                continue
            acted = generation
            label = ok.get("label", "").lower()
            if label == "keep":
                require(len(state["players"]) == 2 and all(p["life"] == 20 for p in state["players"])
                        and len(player["hand"]) == 7 and player["libraryCount"] == 53, "wrong native opener")
                opener = True
            if state.get("activePlayerId") == mine and state.get("phase") in ("MAIN1", "MAIN2") \
                    and not state.get("stack") and label not in ("keep", "auto") \
                    and not prompt.get("message", "").lower().startswith("pay "):
                available = set(selection.get("actionableCardIds", []))
                playable = [c for c in player["hand"] if c["id"] in available and c["id"] not in played_ids]
                names = CREATURES if mountain else {"Mountain"}
                selected = next((c for c in playable if c["name"] in names), None)
                if selected:
                    played_ids.add(selected["id"])
                    action("selectCard", cardId=selected["id"])
                    continue
            action("ok" if ok.get("enabled") else "cancel")
    raise AssertionError(f"Local Standard did not finish; see {log_path}")


def run():
    p = argparse.ArgumentParser(description=__doc__)
    p.add_argument("bridge_jar", type=Path)
    p.add_argument("bundled_forge", type=Path)
    p.add_argument("scratch_parent", type=Path)
    args = p.parse_args()
    jar, source = args.bridge_jar.resolve(strict=True), args.bundled_forge.resolve(strict=True)
    root = Path(tempfile.mkdtemp(prefix="local-standard-child-", dir=args.scratch_parent.resolve(strict=True)))
    assets = root / "forge-gui"
    if os.name == "nt":
        copied = subprocess.run(["robocopy", str(source / "res"), str(assets / "res"),
                                 "/E", "/R:0", "/W:0", "/MT:8", "/NFL", "/NDL", "/NJH", "/NJS", "/NP"])
        require(copied.returncode <= 7, "Could not copy the isolated Forge bundle")
    else:
        shutil.copytree(source / "res", assets / "res")

    def denied(label, expected, **options):
        with Child(jar, assets, root, label, **options) as child:
            output = child.end(2, timeout=50)
            require("READY LOCAL-STANDARD" not in output and expected in output,
                    f"Wrong rejection for {label}; see {child.log}")
            require("private-human-list" not in output and "private-ai-list" not in output,
                    f"Private deck paths leaked in {label}; see {child.log}")
            if options.get("too_many_cards"):
                require("Lazy card database" not in output and " loaded: " not in output,
                        "A resource-budget denial initialized Forge or materialized deck data")
        print(f"PASS {label}: denied before READY")

    denied("wildcard", "Expected --local-standard-v1", args=lambda a: ["0.0.0.0" if s == "127.0.0.1" else s for s in a])
    denied("fixed-port", "Expected --local-standard-v1", args=lambda a: ["7777" if s == "0" else s for s in a])
    denied("unbounded-stdin-not-allowed", "expired private launch record", silence=True)
    denied("bad-private-record", "expired private launch record", record="not the child protocol\n")
    denied("zero-owner-key", "expired private launch record",
           record=f"{MAGIC} START {secrets.token_hex(16)} {'0' * 64}\n")
    denied("wrong-profile", "paths inside scratch", wrong_profile=True)
    denied("reused-profile", "single-use scratch profile", reused_profile=True)
    denied("combined-card-budget", "at most 256 cards per deck, including its sideboard", too_many_cards=True)
    denied("rotated-ai-deck", "not legal under the pinned Standard catalog", rotated=True)

    with Child(jar, assets, root, "owner-eof-mid-handshake") as child:
        port = child.ready()
        with child.connect() as peer:
            challenge(child, peer, secrets.token_hex(32))
            child.close_owner()
            closed_without_state(peer)
        child.end(2, timeout=5)
        assert_closed_port(port)
    print("PASS owner pipe EOF cancels pending proof and closes listener")

    with Child(jar, assets, root, "authenticated-human") as child:
        port = child.ready()
        reject_peers(child)
        with child.connect() as peer:
            authenticate(child, peer)
            assert_closed_port(port)
            play_authenticated(peer, child.root / "game.jsonl")
        output = child.end(0)
        ready = next(line for line in output.splitlines() if line.startswith("READY LOCAL-STANDARD"))
        require(child.session not in ready and "private-human" not in ready and "private-ai" not in ready,
                "ready leaked private launch metadata")
    print("PASS exact mutual-auth admission followed by one genuine Forge Standard duel at 20 life")

    # Only modify this disposable copy. A same-name file with extra sets must not stand in for the trusted pin.
    catalog = assets / "res/formats/Sanctioned/Standard.txt"
    original = catalog.read_text(encoding="utf-8")
    modified = re.sub(r"^Sets:(.*)$", r"Sets:\1, C21", original, count=1, flags=re.M)
    require(modified != original, "tampered catalog control did not change the card pool")
    catalog.write_text(modified, encoding="utf-8")
    denied("tampered-same-name-catalog", "pinned Standard catalog")

    print("Evidence:", root)


if __name__ == "__main__":
    run()
