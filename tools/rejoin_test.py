"""Rejoin regression test (real Forge). Run python tools/rejoin_test.py from the repo after building the bridge.

A screen drops while Forge waits on its decision; another connection is refused; the same seat rejoins with its
token, gets the same open question back (state, prompt, buttons) without the opponent's hidden cards, answers it,
and the game goes on.
"""
import json
from pathlib import Path
import socket
import subprocess
import tempfile
import time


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
    with tempfile.TemporaryDirectory() as tmp:
        config = Path(tmp) / "match.json"
        config.write_text(json.dumps(dict(seats=[dict(deck="bridge/test-decks/green-omnath.txt", human=True),
                                                 dict(deck="bridge/test-decks/eldrazi-kozilek.txt")])))
        with socket.socket() as listener:
            listener.bind(("127.0.0.1", 0))
            port = listener.getsockname()[1]
        with open(Path(tmp) / "server.log", "w") as logs:
            server = subprocess.Popen(["java", "-Xmx2g", "-cp", "bridge/target/mtg-bridge.jar",
                "mtgbridge.human.HumanGameServer", "build/forge-gui", "--config", str(config),
                "--port", str(port)], stdout=logs, stderr=subprocess.STDOUT)
            try:
                exercise(port, server)
            except Exception:
                logs.flush()
                print((Path(tmp) / "server.log").read_text(errors="replace")[-1400:])
                raise
            finally:
                if server.poll() is None:
                    server.terminate()
                server.wait(timeout=10)


def connect(port, server):
    until = time.monotonic() + 60
    while time.monotonic() < until and server.poll() is None:
        try:
            return socket.create_connection(("127.0.0.1", port), timeout=30)
        except ConnectionRefusedError:
            time.sleep(.2)
    raise AssertionError("Server not ready")


def exercise(port, server):
    # 1) Play until Forge asks this seat something, then drop the connection.
    # The opening-hand question, so hands are dealt and hidden information is real.
    first = connect(port, server)
    stream = lines(first)
    seen = read_until(stream, open_question, 90)
    while [m for m in seen if m["type"] == "buttons"][-1]["ok"]["label"] != "Keep":
        first.sendall((json.dumps(dict(type="action", action="ok")) + "\n").encode())  # Play first
        seen += read_until(stream, lambda m, s: m["type"] == "buttons" and m["ok"]["label"] == "Keep" and m["ok"]["enabled"], 60)
        seen += read_until(stream, lambda m, s: m["type"] == "prompt" and "keep" in m["message"].lower(), 30)
    hello = next(m for m in seen if m["type"] == "hello")
    me_id = next(m for m in seen if m["type"] == "openView")["myPlayerIds"][0]
    question = [m for m in seen if m["type"] == "prompt"][-1]["message"]
    label = [m for m in seen if m["type"] == "buttons"][-1]["ok"]["label"]
    first.close()
    print("dropped while asked:", question.splitlines()[0], "/", label)

    # 2) Someone else can't take the seat.
    with connect(port, server) as other:
        other.sendall((json.dumps(dict(type="join", name="Intruder")) + "\n").encode())
        reply = read_until(lines(other), lambda m, s: m["type"] == "error", 20)[-1]
        assert reply.get("title") == "Game in progress", reply

    # 3) The same seat rejoins with its token: the same open question comes back.
    with connect(port, server) as again:
        again.sendall((json.dumps(dict(type="rejoin", seat=hello["seat"], token=hello["token"])) + "\n").encode())
        stream = lines(again)
        seen = read_until(stream, open_question, 30)
        kinds = [m["type"] for m in seen]
        for k in ("hello", "openView", "state", "prompt", "buttons"):
            assert k in kinds, (k, kinds)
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
