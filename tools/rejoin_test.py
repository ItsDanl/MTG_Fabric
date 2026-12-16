"""Rejoin regression test (real Forge). Run python tools/rejoin_test.py from the repo after building the bridge.

A screen disconnects while Forge waits on its decision. The server marks the seat away, refuses a fresh join
or a wrong rejoin token, and restores the real player's pending decision without revealing hidden cards.
"""
import json
import os
from pathlib import Path
import socket
import subprocess
import tempfile
import time


LOOPBACK = "127.0.0.1"


def lines(sock):
    return sock.makefile("r", encoding="utf-8")


def read_until(stream, stop, seconds=60):
    seen = []
    until = time.monotonic() + seconds
    for raw in stream:
        assert time.monotonic() < until, "timed out; saw " + str([m["type"] for m in seen][-20:])
        msg = json.loads(raw)
        seen.append(msg)
        if stop(msg, seen):
            return seen
    raise AssertionError("disconnected; saw " + str([m["type"] for m in seen][-20:]))


def wait_server_log(server, log_path, predicate, description, seconds):
    until = time.monotonic() + seconds
    while time.monotonic() < until:
        if any(predicate(line) for line in log_path.read_text(encoding="utf-8", errors="replace").splitlines()):
            return
        if server.poll() is not None:
            raise AssertionError(f"Forge exited with {server.returncode} before {description}")
        time.sleep(.05)
    raise AssertionError(f"Timed out waiting for {description}")


def open_question(msg, seen):
    """Forge asks: enabled buttons and its prompt (they arrive in either order)."""
    buttons = [m for m in seen if m["type"] == "buttons"]
    return msg["type"] in ("buttons", "prompt") and bool(buttons) and buttons[-1]["ok"]["enabled"] \
        and any(m["type"] == "prompt" and m["message"] for m in seen)


def assert_hidden(state, me_id):
    for p in state["players"]:
        if p["id"] == me_id:
            continue
        assert not p.get("hand"), "opponent hand sent: " + str(p.get("hand"))[:200]
        assert not p.get("library"), "opponent library sent"
        assert p["handCount"] > 0


def main():
    assets = Path("build/forge-gui")
    if (assets / "forge.profile.properties").exists():
        raise AssertionError("Use copied Forge assets without a profile override for this test.")
    with tempfile.TemporaryDirectory(prefix="mtg-fabric-rejoin-") as tmp:
        work = Path(tmp)
        config = work / "match.json"
        config.write_text(json.dumps(dict(seats=[dict(deck="bridge/test-decks/green-omnath.txt", human=True),
                                                 dict(deck="bridge/test-decks/eldrazi-kozilek.txt")])), encoding="utf-8")
        env = dict(os.environ, APPDATA=str(work / "appdata"), LOCALAPPDATA=str(work / "localappdata"))
        with socket.socket() as listener:
            listener.bind((LOOPBACK, 0))
            port = listener.getsockname()[1]
        log_path = work / "server.log"
        with log_path.open("w", encoding="utf-8") as logs:
            server = subprocess.Popen(["java", "-Xmx2g", f"-Duser.home={work}", f"-Djava.io.tmpdir={work}",
                "-cp", "bridge/target/mtg-bridge.jar", "mtgbridge.human.HumanGameServer", str(assets),
                "--config", str(config), "--bind", LOOPBACK, "--port", str(port)],
                stdout=logs, stderr=subprocess.STDOUT, env=env)
            try:
                # Don't connect to a different process if it takes the ephemeral port before Forge binds.
                wait_server_log(server, log_path,
                    lambda line: line.startswith("READY - ") and f" on {LOOPBACK}:{port} ..." in line,
                    "this Forge process to listen on the requested loopback port", 60)
                exercise(port, server, log_path)
            except Exception:
                print(log_path.read_text(encoding="utf-8", errors="replace")[-1400:])
                raise
            finally:
                if server.poll() is None:
                    server.terminate()
                try:
                    server.wait(timeout=10)
                except subprocess.TimeoutExpired:
                    server.kill()
                    server.wait(timeout=10)


def connect(port):
    return socket.create_connection((LOOPBACK, port), timeout=30)


def exercise(port, server, log_path):
    # 1) Stop at the opening keep/mulligan decision, when the opponent really has hidden cards.
    with connect(port) as first, lines(first) as stream:
        seen = read_until(stream, open_question, 90)
        while [m for m in seen if m["type"] == "buttons"][-1]["ok"]["label"] != "Keep":
            first.sendall((json.dumps(dict(type="action", action="ok")) + "\n").encode())  # Play first
            seen += read_until(stream, lambda m, s: m["type"] == "buttons" and m["ok"]["label"] == "Keep" and m["ok"]["enabled"], 60)
            seen += read_until(stream, lambda m, s: m["type"] == "prompt" and "keep" in m["message"].lower(), 30)
        hello = next(m for m in seen if m["type"] == "hello")
        me_id = next(m for m in seen if m["type"] == "openView")["myPlayerIds"][0]
        question = [m for m in seen if m["type"] == "prompt"][-1]["message"]
        label = [m for m in seen if m["type"] == "buttons"][-1]["ok"]["label"]
        # makefile() retains a socket handle. Shut down the transport, then close both objects.
        first.shutdown(socket.SHUT_RDWR)

    # This fixture has only one human, so no other screen can receive its away presence update.
    seat = hello["seat"]
    wait_server_log(server, log_path,
        lambda line: line.startswith(f"[seat{seat}] ") and "; the seat waits for it to come back" in line,
        f"Forge to observe seat {seat}'s disconnect", 10)
    print("dropped while asked:", question.splitlines()[0], "/", label)
    print("PASS server observed the disconnect before rejoin")

    # 2) Neither a new join nor a wrong-token reconnect can take the away seat.
    for greeting in (dict(type="join", name="Intruder"), dict(type="rejoin", seat=seat, token="wrong-token")):
        with connect(port) as other, lines(other) as stream:
            other.sendall((json.dumps(greeting) + "\n").encode())
            reply = read_until(stream, lambda m, s: m["type"] == "error", 20)[-1]
            assert reply.get("title") == "Game in progress", reply

    # 3) The same seat rejoins with its token: the same open question comes back.
    with connect(port) as again, lines(again) as stream:
        again.sendall((json.dumps(dict(type="rejoin", seat=seat, token=hello["token"])) + "\n").encode())
        seen = read_until(stream, open_question, 30)
        kinds = [m["type"] for m in seen]
        for k in ("hello", "openView", "state", "prompt", "buttons"):
            assert k in kinds, (k, kinds)
        resumed = next(m for m in seen if m["type"] == "hello")
        assert (resumed["gameId"], resumed["seat"]) == (hello["gameId"], seat)
        back = [m for m in seen if m["type"] == "prompt"][-1]["message"]
        assert back == question, (back, question)
        assert [m for m in seen if m["type"] == "buttons"][-1]["ok"]["label"] == label
        state = [m for m in seen if m["type"] == "state"][-1]
        assert_hidden(state, me_id)
        # 4) Answering it moves the game on.
        again.sendall((json.dumps(dict(type="action", action="ok")) + "\n").encode())
        read_until(stream, lambda m, s: m["type"] == "prompt" and m["message"] != question, 60)
    print("PASS rejoin: same question back, intruder refused, hidden cards stay hidden, game goes on")


if __name__ == "__main__":
    main()
