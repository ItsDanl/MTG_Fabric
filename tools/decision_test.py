"""Bridge regression test. Run python tools/decision_test.py from the repo after building the bridge."""
import json
from pathlib import Path
import socket
import subprocess
import tempfile
import time


def play(test, remember=False, exert=()):
    with tempfile.TemporaryDirectory() as tmp:
        config = Path(tmp) / "match.json"
        config.write_text(json.dumps(dict(dev=True, board=str(next(Path("content/devtests").glob(f"{test}-*.txt"))),
            seats=[dict(deck="bridge/test-decks/green-omnath.txt", human=(i == 0)) for i in range(2)])))
        with socket.socket() as listener:
            listener.bind(("127.0.0.1", 0))
            port = listener.getsockname()[1]
        with open(Path(tmp) / "server.log", "w") as logs:
            server = subprocess.Popen(["java", "-Xmx2g", "-cp", "bridge/target/mtg-bridge.jar",
                "mtgbridge.human.HumanGameServer", "build/forge-gui", "--config", str(config),
                "--port", str(port)], stdout=logs, stderr=subprocess.STDOUT)
            try:
                until = time.monotonic() + 60
                while time.monotonic() < until and server.poll() is None:
                    try:
                        sock = socket.create_connection(("127.0.0.1", port), timeout=12)
                        break
                    except ConnectionRefusedError:
                        time.sleep(.2)
                else:
                    raise AssertionError("Server not ready")
                with sock:
                    exercise(sock, test, remember, exert)
            except Exception:
                logs.flush()
                print((Path(tmp) / "server.log").read_text(errors="replace")[-1400:])
                raise
            finally:
                if server.poll() is None:
                    server.terminate()
                server.wait(timeout=10)


def exercise(sock, test, remember, exert):
    def send(**payload):
        sock.sendall((json.dumps(payload)+"\n").encode())

    state = {}
    prompt = ""
    selection = {}
    mulligans = orders = 0
    paid = played = activated = False
    previous_order = None
    sources = {}
    resolved = []
    exert_offered = False
    attack_sent = False
    until = time.monotonic() + 60
    for raw in sock.makefile("r", encoding="utf-8"):
        assert time.monotonic() < until, "Test timed out"
        msg = json.loads(raw)
        kind = msg["type"]
        if kind == "state":
            state = msg
            for item in state["stack"]:
                sources[item["id"]] = item["sourceCardId"]
            me = state["players"][0]
            board = {c["name"]: c for c in me["battlefield"]}
            if test == 23 and state["phase"] == "MAIN2":
                assert exert_offered
                assert state["players"][1]["life"] == 35 - len(exert), state["players"][1]["life"]
                assert me["life"] == (44 if "Glory-Bound Initiate" in exert else 40), me["life"]
                print("PASS exert", exert)
                return
            if test == 21 and "Forest" in board and "Walking Atlas" in board:
                if len(resolved) == 5 and all(board[n]["power"] == 4 for n in ("Steppe Lynx","Akoum Hellhound")):
                    first = previous_order if remember else previous_order[::-1]
                    assert resolved == first + [board["Walking Atlas"]["id"]] + previous_order, resolved
                    assert me["landsPlayed"] == 1 and orders == (1 if remember else 2) and paid and activated
                    print("PASS mulligans, both landfalls and Atlas, remember =", remember)
                    return
        elif test == 21 and kind == "fx" and msg.get("fx") == "stack":
            assert msg["outcome"] == "resolved", msg
            resolved.append(sources[msg["stackId"]])
        elif kind == "selection":
            selection = msg
        elif kind == "prompt":
            prompt = msg.get("message", "")
        elif kind == "buttons":
            if msg["ok"]["label"] in ("Play", "Yes"):
                send(type="action", action="ok")
            elif msg["ok"]["label"] == "Keep":
                if test == 21 and mulligans < 2:
                    mulligans += 1
                    send(type="action", action="cancel")
                else:
                    send(type="action", action="ok")
        elif kind == "request":
            response = dict(type="reply", requestId=msg["requestId"])
            if test == 23 and "exert" in msg["title"].lower():
                assert not exert_offered and msg["kind"] == "choose" and (msg["min"], msg["max"]) == (0, 2), msg
                exert_offered = True
                indices = {o["cardId"]: o["index"] for o in msg["options"]}
                assert set(indices) == {c["id"] for c in board.values()}
                response["indices"] = [indices[board[name]["id"]] for name in exert]
            elif msg["kind"] == "order":
                assert msg.get("canRemember") and not (remember and orders), msg
                ids = [o["cardId"] for o in msg["options"]]
                assert len(set(ids)) == len(ids) == 2
                if previous_order is not None:
                    assert ids == previous_order, "Reorder did not use the player's previous order"
                previous_order = ids[::-1]
                orders += 1
                response["indices"] = [1, 0]
                if remember:
                    response["remember"] = True
            elif msg["kind"] in ("confirm", "option"):
                response["index"] = msg.get("default", 0)
            else:
                response["indices"] = [0]
            send(**response)
        elif kind in ("message", "error"):
            if test == 22 and "Linvala" in str(msg) and "Walking Atlas" in str(msg):
                print("PASS opponent activation prevention")
                return
            if kind == "error":
                raise AssertionError(msg)
        if kind != "prompt":
            continue
        me = state.get("players", [{}])[0]
        hand = {c["name"]: c for c in me.get("hand", [])}
        board = {c["name"]: c for c in me.get("battlefield", [])}
        if test == 23:
            if prompt.startswith("Select creatures to attack"):
                if not attack_sent:
                    attack_sent = True
                    send(type="action", action="cancel")  # Forge's Alpha Strike button
                else:
                    send(type="action", action="ok")
            elif prompt.startswith("Priority:"):
                send(type="action", action="ok")
            continue
        if "Walking Atlas" in prompt and "Select" in prompt:
            send(type="action", action="selectCard", cardId=hand["Forest"]["id"])
            continue
        if "to the bottom of your library" in prompt:
            assert mulligans == 2
            if "Return 1 " in prompt:
                paid = True
                send(type="action", action="selectCard", cardId=me["hand"][0]["id"])
            elif "Return 0 " in prompt and paid:
                send(type="action", action="ok")
            continue
        if not prompt.startswith("Priority:") or "Walking Atlas" not in board:
            continue
        assert state["phase"] == "MAIN2"
        if not played:
            played = True
            send(type="action", action="selectCard", cardId=hand["Plains"]["id"])
        elif state["stack"]:
            send(type="action", action="ok")
        elif not activated:
            if test == 21:
                assert resolved == previous_order, resolved
            assert me["landsPlayed"] == 1 and "Plains" in board and "Forest" in hand
            activated = True
            assert (board["Walking Atlas"]["id"] in selection["actionableCardIds"]) == (test == 21)
            send(type="action", action="selectCard", cardId=board["Walking Atlas"]["id"])
        else:
            raise AssertionError("Atlas did not resolve")
    raise AssertionError("Unexpected disconnect")


if __name__ == "__main__":
    play(21)
    play(21, remember=True)
    play(22)
    play(23)
    play(23, exert=("Glory-Bound Initiate",))
    play(23, exert=("Gust Walker", "Glory-Bound Initiate"))
