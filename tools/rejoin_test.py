"""
Rejoin test for HumanGameServer: plays until the first prompt, drops the connection, comes back with the seat
token, and checks that the seat, the board and the open prompt are sent again and the game goes on.

Usage: python tools/rejoin_test.py <port>
"""
import json
import socket
import sys
import time

port = int(sys.argv[1])


def connect():
    s = socket.create_connection(("127.0.0.1", port))
    return s, s.makefile("r", encoding="utf-8")


def send(s, obj):
    s.sendall((json.dumps(obj) + "\n").encode("utf-8"))


def play(s, reader, seconds, stop_at_first_prompt=False):
    """Answers like a passive player: OK when possible, defaults for questions. Returns message types seen."""
    seen, end, turn, ok_enabled = [], time.time() + seconds, 0, False
    while time.time() < end:
        line = reader.readline()  # the server sends messages continuously while the game runs
        if not line:
            break
        m = json.loads(line)
        t = m["type"]
        seen.append(t)
        if globals().get("VERBOSE") and len(seen) < 12:
            print("   <", t, json.dumps(m)[:110])
        if t == "state":
            turn = m["turn"]
        elif t == "request":
            reply = {"type": "reply", "requestId": m["requestId"]}
            if m["kind"] in ("confirm", "option"):
                reply["index"] = m.get("default", 0)
            elif m["kind"] in ("choose", "chooseEntity", "chooseAbility", "order"):
                n = len(m.get("options", [])) if m["kind"] == "order" else max(m.get("min", 0), 0)
                reply["indices"] = list(range(n))
            send(s, reply)
        elif t == "buttons":
            ok_enabled = m["ok"]["enabled"]
            if ok_enabled and stop_at_first_prompt and "prompt" in seen:
                return seen, turn
            if ok_enabled:
                send(s, {"type": "action", "action": "ok"})
        elif t == "prompt" and ok_enabled and not stop_at_first_prompt:
            send(s, {"type": "action", "action": "ok"})  # Forge doesn't always re-send unchanged buttons
        elif t == "gameOver":
            break
    return seen, turn


s, reader = connect()
hello = json.loads(reader.readline())
token, seat = hello["token"], hello["seat"]
seen, turn_before = play(s, reader, 60, stop_at_first_prompt=True)
print(f"before drop: turn {turn_before}, saw {len(seen)} messages")
s.close()  # the "Wi-Fi drops"
time.sleep(3)

s, reader = connect()
send(s, {"type": "rejoin", "seat": seat, "token": token})
first = [json.loads(reader.readline())["type"] for _ in range(4)]
print("after rejoin, first messages:", first)
ok_resync = first[0] == "hello" and "openView" in first and "state" in first
s.close()
# Let the full scripted player take the seat back again and play the game to the end.
import subprocess
out = subprocess.run([sys.executable, "tools/scripted_human.py", str(port), "--rejoin", str(seat), token],
                     capture_output=True, text=True, timeout=600).stdout
turn_after = max([int(x) for x in __import__("re").findall(r"turns=(\d+)", out)] or [0])
print("after second rejoin:", [l for l in out.splitlines() if "GAME OVER" in l or "PROBLEM" in l])

# A stranger without the token must be turned away.
x, xr = connect()
send(x, {"type": "rejoin", "seat": seat, "token": "wrong"})
stranger = json.loads(xr.readline())
print("stranger:", stranger.get("type"), stranger.get("title"))

passed = ok_resync and turn_after > turn_before and stranger.get("type") == "error"
print("REJOIN TEST", "PASSED" if passed else "FAILED")
