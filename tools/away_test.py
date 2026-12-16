"""
Away / rejoin / concede-for test for HumanGameServer (two human seats, played by this script).

  1. Seat 2 doesn't answer its first decision (keep or mulligan), then drops its connection (a crash).
  2. Seat 1 must get a "presence" message saying seat 2 is away, and the game must WAIT for seat 2
     (no default answers, no auto-pass): no turn begins, and the decision is sent again when it comes back.
  3. Seat 2 rejoins with its token (after a long pause, longer than the old 3-minute limit when --long is given)
     and gets hello (same gameId), openView, state, and presence saying everyone is here.
  4. Seat 2 drops again; a stranger with a wrong token is turned away; seat 1 (the host) concedes for seat 2,
     and the game ends (two players: seat 1 wins).

Usage: python tools/away_test.py <port> [--long]
Start the server first, e.g. (Git Bash, repo root):
  java -cp "bridge/target/mtg-bridge.jar;bridge/target/lib/*" mtgbridge.human.HumanGameServer vendor/forge/forge-gui \
       --port 7777 --humans 2 bridge/test-decks/green-omnath.txt bridge/test-decks/eldrazi-kozilek.txt
"""
import json
import socket
import sys
import threading
import time

port = int(sys.argv[1])
pause = 200 if "--long" in sys.argv else 8
results = {}


def check(name, ok, detail=""):
    results[name] = ok
    print(("PASS " if ok else "FAIL ") + name + ((" - " + detail) if detail else ""), flush=True)


class Seat:
    """A passive player: OK when possible, default answers to questions. Can be told to stop answering."""

    def __init__(self, label, greeting=None):
        self.label = label
        self.sock = socket.create_connection(("127.0.0.1", port))
        self.reader = self.sock.makefile("r", encoding="utf-8")
        self.lock = threading.Lock()
        self.messages = []
        self.answering = True
        self.open_requests = {}
        self.ok_enabled = False
        self.closed = False
        if greeting:
            self.send(greeting)
        self.thread = threading.Thread(target=self.loop, daemon=True)
        self.thread.start()

    def send(self, obj):
        try:
            self.sock.sendall((json.dumps(obj) + "\n").encode("utf-8"))
        except OSError:
            pass

    def loop(self):
        try:
            for line in self.reader:
                m = json.loads(line)
                with self.lock:
                    self.messages.append(m)
                t = m["type"]
                if t == "hello" and not hasattr(self, "hello"):
                    self.hello = m
                elif t == "request":
                    self.open_requests[m["requestId"]] = m
                    if self.answering:
                        self.answer(m)
                elif t == "buttons":
                    self.ok_enabled = m["ok"]["enabled"]
                    if self.ok_enabled and self.answering:
                        self.send({"type": "action", "action": "ok"})
                elif t == "prompt" and self.ok_enabled and self.answering:
                    self.send({"type": "action", "action": "ok"})
        except (OSError, ValueError):
            pass
        self.closed = True

    def answer(self, m):
        reply = {"type": "reply", "requestId": m["requestId"]}
        if m["kind"] in ("confirm", "option"):
            reply["index"] = m.get("default", 0)
        elif m["kind"] in ("choose", "chooseEntity", "chooseAbility", "order"):
            n = len(m.get("options", [])) if m["kind"] == "order" else max(m.get("min", 0), 0)
            reply["indices"] = list(range(n))
        self.open_requests.pop(m["requestId"], None)
        self.send(reply)

    def of_type(self, t):
        with self.lock:
            return [m for m in self.messages if m["type"] == t]

    def wait_for(self, predicate, seconds):
        end = time.time() + seconds
        while time.time() < end:
            with self.lock:
                for m in self.messages:
                    if predicate(m):
                        return m
            time.sleep(0.1)
        return None

    def drop(self):
        self.answering = False
        try:
            self.sock.shutdown(socket.SHUT_RDWR)
        except OSError:
            pass
        self.sock.close()


# Both seats join; the game starts when both are connected. Seat 2 never answers its first decision (keep or
# mulligan its opening hand), then drops: the game can't reach turn 1 without it.
one = Seat("seat1")
time.sleep(0.5)
two = Seat("seat2")
two.answering = False
hello2 = two.wait_for(lambda m: m["type"] == "hello", 120)
check("hello has gameId and enginePid", hello2 is not None and "gameId" in hello2 and "enginePid" in hello2,
      json.dumps({k: hello2.get(k) for k in ("seat", "gameId", "enginePid")}) if hello2 else "")
token, game_id = hello2["token"], hello2["gameId"]
first = two.wait_for(lambda m: m["type"] == "request" or (m["type"] == "buttons" and m["ok"]["enabled"]), 120)
check("seat 2 was asked its first decision", first is not None)
time.sleep(2)
two.drop()
away = one.wait_for(lambda m: m["type"] == "presence" and any(s["seat"] == 2 and not s["connected"] for s in m["seats"]), 10)
check("seat 1 told seat 2 is away", away is not None, json.dumps(away) if away else "")
check("host may concede for away players", away is not None and away["canConcedeAway"])


def turn():
    states = one.of_type("state")
    return states[-1]["turn"] if states else 0


# The game waits: no default answer for seat 2, so no turn begins while it's away.
time.sleep(pause)
check(f"the game waited {pause}s for seat 2 (no turn began)", turn() < 1, f"turn {turn()}")

# Seat 2 comes back and answers again.
two = Seat("seat2-back", {"type": "rejoin", "seat": hello2["seat"], "token": token})
back_hello = two.wait_for(lambda m: m["type"] == "hello", 10)
check("rejoin accepted after the pause", back_hello is not None and back_hello.get("gameId") == game_id)
check("rejoin re-sends openView and state",
      two.wait_for(lambda m: m["type"] == "openView", 5) is not None and two.wait_for(lambda m: m["type"] == "state", 5) is not None)
here = one.wait_for(lambda m: m["type"] == "presence" and all(s["connected"] for s in m["seats"]), 10)
check("seat 1 told seat 2 is back", here is not None)
again = two.wait_for(lambda m: m["type"] == "request" or (m["type"] == "buttons" and m["ok"]["enabled"]), 10)
check("seat 2's open decision is sent again", again is not None, json.dumps(again)[:160] if again else "")
started = one.wait_for(lambda m: m["type"] == "state" and m.get("turn", 0) >= 1, 60)
check("the game goes on once seat 2 answers", started is not None)
time.sleep(3)

# Seat 2 leaves again; seat 1 (the host) concedes for it.
two.drop()
one.wait_for(lambda m: m["type"] == "presence" and any(s["seat"] == 2 and not s["connected"] for s in m["seats"][-1:]), 10)
stranger = Seat("stranger", {"type": "rejoin", "seat": 2, "token": "wrong"})
err = stranger.wait_for(lambda m: m["type"] == "error", 10)
check("a wrong token is turned away", err is not None and err.get("title") == "Game in progress")
one.send({"type": "concedeFor", "seat": 2})
over = one.wait_for(lambda m: m["type"] == "gameOver", 60)
check("host conceded for seat 2: game over", over is not None, json.dumps(over)[:200] if over else "")

passed = bool(results) and all(results.values())
print("AWAY TEST", "PASSED" if passed else "FAILED", flush=True)
sys.exit(0 if passed else 1)
