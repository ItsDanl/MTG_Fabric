"""Prove the explicit Standard fixture over the existing JSON protocol on one ephemeral IPv4 loopback port."""
import argparse
import json
import os
from pathlib import Path
import queue
import re
import shutil
import socket
import subprocess
import tempfile
import threading
import time

MAIN = ("Deck\n44 Mountain\n4 Clockwork Percussionist (DSK) 130\n"
        "4 Fanatical Firebrand (FDN) 195\n4 Goblin Tomb Raider\n4 Burst Lightning (FDN) 192\n")
CREATURES = {"Clockwork Percussionist", "Fanatical Firebrand", "Goblin Tomb Raider"}
READY = re.compile(r"^READY - isolated Standard fixture on 127\.0\.0\.1:(\d+)$")


def require(condition, observed):
    if not condition:
        raise AssertionError(observed)


def wait_ready(server, stdout_log):
    pending = queue.Queue()

    def drain():
        with stdout_log.open("w", encoding="utf-8") as f:
            for line in server.stdout:
                f.write(line)
                f.flush()
                pending.put(line.strip())
        pending.put(None)

    threading.Thread(target=drain, daemon=True).start()
    until = time.monotonic() + 60
    while time.monotonic() < until:
        line = pending.get(timeout=max(.1, until - time.monotonic()))
        if line is None:
            raise AssertionError("Server exited before READY; see " + str(stdout_log))
        match = READY.fullmatch(line)
        if match:
            return int(match.group(1))
    raise AssertionError("No loopback READY; see " + str(stdout_log))


def play(port, log):
    pending = queue.Queue()
    with socket.create_connection(("127.0.0.1", port), timeout=10) as sock:
        sock.settimeout(None)

        def read():
            try:
                with sock.makefile("r", encoding="utf-8") as f:
                    for line in f:
                        pending.put(json.loads(line))
            except OSError:
                pass  # disconnect is reported through the None sentinel
            finally:
                pending.put(None)

        threading.Thread(target=read, daemon=True).start()
        with log.open("w", encoding="utf-8") as transcript:
            def send(action, **kwargs):
                msg = dict(type="action", action=action, **kwargs)
                wire(msg)

            def wire(msg):
                transcript.write(">> " + json.dumps(msg) + "\n")
                transcript.flush()
                sock.sendall((json.dumps(msg) + "\n").encode())

            state, prompt, buttons, selection = {}, {}, {}, {}
            generation, sent_for, settled = 0, -1, 0
            my_ids = set()
            attempted = set()
            saw_hello = saw_decks = saw_seven = saw_land = saw_creature = conceded = False
            until = time.monotonic() + 75
            while time.monotonic() < until:
                try:
                    msg = pending.get(timeout=.04)
                except queue.Empty:
                    msg = {}
                if msg is None:
                    raise AssertionError("Connection ended without gameOver")
                kind = msg.get("type")
                if msg:
                    transcript.write("<< " + json.dumps(msg) + "\n")
                    transcript.flush()
                if kind == "hello":
                    require(msg["gameType"] == "Standard" and msg["protocolVersion"] == 2 and msg["seat"] == 1
                            and "token" not in msg, msg)
                    # Receiving hello proves the first accept returned and the one-use listener was closed.
                    try:
                        second = socket.create_connection(("127.0.0.1", port), timeout=2)
                    except (ConnectionRefusedError, TimeoutError):
                        pass
                    else:
                        second.close()
                        raise AssertionError("Fixture accepted a second TCP connection")
                    saw_hello = True
                elif kind == "deckReport":
                    require(len(msg["decks"]) == 2 and not any(d["problems"] for d in msg["decks"]), msg)
                    saw_decks = True
                elif kind == "openView":
                    my_ids = set(msg["myPlayerIds"])
                    require(len(my_ids) == 1, msg)
                elif kind == "state":
                    state = msg
                    require(not any(p.get("commanderIds") or p.get("command") for p in msg["players"]), msg)
                    require(not any(p.get("hand") for p in msg["players"] if p["id"] not in my_ids), "Opponent hand was visible")
                elif kind == "prompt":
                    prompt = msg
                    generation += 1
                elif kind == "buttons":
                    buttons = msg
                elif kind == "selection":
                    selection = msg
                elif kind == "request":
                    reply = {"type": "reply", "requestId": msg["requestId"]}
                    k = msg["kind"]
                    if k in ("confirm", "option"):
                        reply["index"] = msg.get("default", 0)
                    elif k == "order":
                        reply["indices"] = list(range(len(msg.get("options", []))))
                    elif k in ("choose", "chooseEntity", "chooseAbility"):
                        count = max(msg.get("min", 0), int(k == "chooseAbility"))
                        reply["indices"] = list(range(min(count, len(msg.get("options", [])))))
                    elif k == "number":
                        reply["value"] = msg.get("initial", "0")
                    wire(reply)
                elif kind in ("error", "lobby", "presence"):
                    raise AssertionError(msg)
                elif kind == "gameOver":
                    require(saw_hello and saw_decks and saw_seven and saw_land and saw_creature and conceded, "Incomplete fixture")
                    require(not msg["draw"] and msg["winner"] == "Offline opponent" and len(msg["seats"]) == 2, msg)
                    return
                if kind in ("prompt", "selection", "buttons"):
                    settled = time.monotonic()

                mine = next((p for p in state.get("players", []) if p["id"] in my_ids), None)
                if mine is None:
                    continue
                battlefield = mine["battlefield"]
                saw_land |= any(c["name"] == "Mountain" for c in battlefield)
                saw_creature |= any(c["id"] in attempted and c["name"] in CREATURES for c in battlefield)
                if saw_creature and not conceded:
                    send("concede")
                    conceded = True
                if conceded or not generation or sent_for == generation or time.monotonic() - settled < .10:
                    continue

                ok, cancel = buttons.get("ok", {}), buttons.get("cancel", {})
                if not (ok.get("enabled") or cancel.get("enabled")):
                    continue
                message = prompt.get("message", "").lower()
                label = ok.get("label", "").lower()
                sent_for = generation
                if label == "keep":
                    require(len(state["players"]) == 2 and all(p["life"] == 20 for p in state["players"]), state)
                    require(len(mine["hand"]) == 7 and mine["libraryCount"] == 53, mine)
                    saw_seven = True
                    send("ok")
                elif label == "auto" or message.startswith("pay "):
                    send("ok")
                elif state.get("activePlayerId") in my_ids and state.get("phase") in ("MAIN1", "MAIN2") and not state.get("stack"):
                    available = set(selection.get("actionableCardIds", []))
                    candidates = [c for c in mine["hand"] if c["id"] in available and c["id"] not in attempted]
                    chosen = next((c for c in candidates if c["name"] == "Mountain"), None) if not saw_land else None
                    if chosen is None:
                        chosen = next((c for c in candidates if c["name"] in CREATURES), None)
                    if chosen is not None:
                        attempted.add(chosen["id"])
                        send("selectCard", cardId=chosen["id"])
                    else:
                        send("ok" if ok.get("enabled") else "cancel")
                else:
                    send("ok" if ok.get("enabled") else "cancel")
    raise AssertionError("No complete fixture result; see " + str(log))


def run():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("bridge_jar", type=Path)
    parser.add_argument("pinned_assets", type=Path)
    parser.add_argument("scratch_parent", type=Path)
    args = parser.parse_args()
    jar = args.bridge_jar.resolve(strict=True)
    source = args.pinned_assets.resolve(strict=True)
    require((source / "res/cardsfolder/cardsfolder.zip").is_file(), "Supply prepared pinned resources")
    root = Path(tempfile.mkdtemp(prefix="standard-loopback-", dir=args.scratch_parent.resolve(strict=True)))
    assets = root / "forge-gui"
    if os.name == "nt":
        copied = subprocess.run(["robocopy", str(source / "res"), str(assets / "res"),
                                 "/E", "/R:0", "/W:0", "/MT:8", "/NFL", "/NDL", "/NJH", "/NJS"])
        require(copied.returncode <= 7, "Could not copy the isolated pinned assets")
    else:
        shutil.copytree(source / "res", assets / "res")
    (human := root / "human.txt").write_text(MAIN, encoding="utf-8")
    (ai := root / "ai.txt").write_text(MAIN, encoding="utf-8")
    (rotated := root / "rotated.txt").write_text("Deck\n59 Mountain\n1 Sol Ring (C21) 263\n", encoding="utf-8")
    (json_config := root / "denied.json").write_text('{"mode":"Standard","seats":[{},{}]}', encoding="utf-8")
    profiles = root / "profiles"
    profiles.mkdir()

    def launch_environment():
        profile = Path(tempfile.mkdtemp(prefix="run-", dir=profiles))
        env = os.environ.copy()
        for key in ("APPDATA", "LOCALAPPDATA", "HOME", "USERPROFILE", "TEMP", "TMP"):
            region = profile / key
            region.mkdir()
            env[key] = str(region)
        prefix = ["java", "-Djava.awt.headless=true", "-Dfile.encoding=UTF-8", "-Duser.home=" + env["HOME"],
                  "-Djava.io.tmpdir=" + env["TEMP"], "-cp", str(jar), "mtgbridge.human.HumanGameServer"]
        return prefix, env

    opt_in = ["--offline-standard", "--bind", "127.0.0.1", "--port", "0", str(root), str(assets), str(human), str(ai)]

    def deny(kind, bad, expected=None, launch=None):
        prefix, env = launch or launch_environment()
        denied = subprocess.run(prefix + bad, cwd=root, env=env, capture_output=True, text=True, encoding="utf-8", timeout=45)
        output = denied.stdout + denied.stderr
        (root / (kind + ".log")).write_text(output, encoding="utf-8")
        require(denied.returncode != 0 and "READY -" not in output, (kind, output))
        if expected:
            require(expected in output, (kind, output))
        print(f"PASS {kind}: rejected before readiness")

    deny("wildcard", [opt_in[0], opt_in[1], "0.0.0.0"] + opt_in[3:])
    deny("fixed-port", opt_in[:4] + ["7777"] + opt_in[5:])
    deny("wrong-mode-json", [str(assets), "--port", "0", "--bind", "127.0.0.1", "--config", str(json_config)],
         "not supported by the match server")
    deny("rotated", opt_in[:-1] + [str(rotated)], "Sol Ring")
    deny("extra-online-argument", opt_in + ["--code", "not-allowed"])
    deny("misplaced-flag", [str(assets)] + opt_in, "exact isolated fixture arguments")
    deny("equals-flag", [opt_in[0] + "=1"] + opt_in[1:], "exact isolated fixture arguments")

    prefix, env = launch_environment()
    wrong_profile = [("-Duser.home=" + env["USERPROFILE"]) if s.startswith("-Duser.home=") else s for s in prefix]
    deny("wrong-profile", opt_in, "scratch profile HOME", (wrong_profile, env))

    prefix, env = launch_environment()
    if os.name == "nt":
        user_forge = Path(env["APPDATA"]) / "Forge"
    elif os.sys.platform == "darwin":
        user_forge = Path(env["HOME"]) / "Library/Application Support/Forge"
    else:
        user_forge = Path(env["HOME"]) / ".forge"
    override = user_forge / "custom/formats/Sanctioned/Standard.txt"
    override.parent.mkdir(parents=True)
    override.write_text("[format]\nName:Standard\nType:Sanctioned\nSubtype:Standard\nSets:C21\n", encoding="utf-8")
    deny("nonempty-custom-standard-profile", opt_in[:-1] + [str(rotated)], "fresh empty scratch profile", (prefix, env))

    prefix, env = launch_environment()
    (Path(env["HOME"]).parent / ".offline-standard-used").touch()
    deny("used-profile", opt_in, "fresh single-use scratch profile", (prefix, env))

    prefix, env = launch_environment()
    legacy = subprocess.run(prefix, cwd=root, env=env, capture_output=True, text=True, encoding="utf-8", timeout=15)
    require(legacy.returncode == 0 and "Usage: HumanGameServer <forge-gui-folder>" in legacy.stdout
            and "READY -" not in legacy.stdout, legacy.stdout + legacy.stderr)
    (root / "unflagged-usage.log").write_text(legacy.stdout + legacy.stderr, encoding="utf-8")
    print("PASS unchanged unflagged Commander CLI usage")

    prefix, env = launch_environment()
    with subprocess.Popen(prefix + opt_in, cwd=root, env=env, text=True, encoding="utf-8",
                          stdout=subprocess.PIPE, stderr=subprocess.STDOUT) as server:
        try:
            port = wait_ready(server, root / "server.log")
            require(1 <= port <= 65535, port)
            play(port, root / "transcript.jsonl")
            require(server.wait(timeout=10) == 0, "Fixture server did not exit successfully")
        finally:
            if server.poll() is None:
                server.terminate()
    print("PASS ephemeral IPv4 loopback, second connection refused, two legal decks, no opponent hand/rejoin, "
          "20 life, seven-card opener, human land and creature resolve, single-game result")
    # Deliberately poison only our copied fixture resources after the clean duel is complete.
    (assets / "forge.profile.properties").write_text("userDir=not-allowed\n", encoding="utf-8")
    deny("assets-profile-override", opt_in, "no profile override")
    print("Evidence:", root)


if __name__ == "__main__":
    run()
