"""
Lobby test: pretend players against the real engine (HumanGameServer with a join code).

Starts the server itself. Checks chat, profiles, deck checks, the host's seat changes, leaving, late joins, and that the
game starts with the right seats, computer player included.

Usage (repo root, after the bridge is built):  python tools/lobby_test.py [port]
"""
import json
import os
import pathlib
import socket
import subprocess
import sys
import tempfile
import threading
import time

root = pathlib.Path(__file__).resolve().parent.parent
port = int(sys.argv[1]) if len(sys.argv) > 1 else 7791
GOOD = (root / "bridge/test-decks/green-omnath.txt").read_text(encoding="utf-8")
CODE = "ABC234"
failed = []


def check(name, ok, detail=""):
    print(("PASS " if ok else "FAIL ") + name + (" - " + str(detail)[:300] if detail and not ok else ""), flush=True)
    if not ok:
        failed.append(name)


class Player:
    def __init__(self, name, code=CODE, **join):
        self.messages, self.closed, self.lock = [], False, threading.Lock()
        self.sock = socket.create_connection(("127.0.0.1", port))
        self.send(**dict(dict(type="join", name=name, code=code), **join))
        threading.Thread(target=self.loop, daemon=True).start()

    def send(self, **m):
        self.sock.sendall((json.dumps(m) + "\n").encode("utf-8"))

    def deck(self, text=GOOD, name="Green Omnath"):
        self.send(type="lobbyDeck", deckText=text, deckName=name, commander="Omnath, Locus of Mana", bracket=2)

    def loop(self):
        try:
            for line in self.sock.makefile("r", encoding="utf-8"):
                with self.lock:
                    self.messages.append(json.loads(line))
        except OSError:
            pass
        self.closed = True

    def all(self, kind):
        with self.lock:
            return [m for m in self.messages if m.get("type") == kind]

    def lobby(self):
        found = self.all("lobby")
        return found[-1] if found else {"seats": [{}] * 4}

    def seat(self, n):
        return self.lobby()["seats"][n - 1]


def wait(test, seconds=20):
    end = time.time() + seconds
    while time.time() < end:
        if test():
            return True
        time.sleep(0.05)
    return bool(test())


config = pathlib.Path(tempfile.mkdtemp()) / "game.json"
config.write_text(json.dumps(dict(mode="Commander", seats=[dict(human=True) for _ in range(4)])), encoding="utf-8")
log = open(config.with_name("server.log"), "w+", encoding="utf-8")
cp = os.pathsep.join(["bridge/target/mtg-bridge.jar", "bridge/target/lib/*"])
server = subprocess.Popen(["java", "-Xmx3g", "-cp", cp, "mtgbridge.human.HumanGameServer", "vendor/forge/forge-gui",
                           "--port", str(port), "--config", str(config), "--code", CODE],
                          cwd=root, stdout=log, stderr=subprocess.STDOUT)
try:
    up = wait(lambda: "READY" in config.with_name("server.log").read_text(encoding="utf-8", errors="replace"), 120)
    check("the engine starts", up)

    host = Player("Dan", hostId="dansGame0123456789abcd", profile=dict(picture=dict(card="Omnath, Locus of Mana", set="WWK", number="109"),
                                      border="laurel", title="keeper", path="C:\\secret"))
    check("the host gets seat 1", wait(lambda: host.lobby().get("you") == 1) and host.lobby()["host"] == 1)
    check("the engine offers the new lobby", host.all("hello")[0].get("lobbyV2") is True)
    host.send(type="lobbyChat", text="anyone\u202e here?\n")
    check("the profile is passed on, and nothing extra",
          host.seat(1).get("profile") == dict(picture=dict(card="Omnath, Locus of Mana", set="WWK", number="109"),
                                              border="laurel", title="keeper"), host.seat(1))

    check("the table says whose it is", host.lobby().get("hostId") == "dansGame0123456789abcd")

    # On one PC every pretend friend comes from the loopback address; the host's seat is taken, so they get the others.
    ana = Player("Ana")
    check("a friend gets seat 2", wait(lambda: ana.lobby().get("you") == 2))
    check("a friend sees what was said before, cleaned up",
          wait(lambda: [m["text"] for m in ana.all("lobbyChat")] == ["anyone here?"]), ana.all("lobbyChat"))
    check("the host hears who joined", wait(lambda: dict(type="lobbyNote", note="joined", name="Ana") in host.all("lobbyNote")))
    ana.send(type="lobbyProfile", profile=dict(border="<b>", title="x" * 99, banner=dict(card="Forest", set="../..")))
    check("odd profile values are dropped", wait(lambda: host.seat(2).get("profile") == dict(banner=dict(card="Forest"))), host.seat(2))

    ana.send(type="lobbyProfile", name=" An\u202ena ", profile={})
    check("a player can change their name", wait(lambda: host.seat(2)["name"] == "An na"), host.seat(2))
    ana.send(type="lobbyProfile", name="Ana")
    check("leaving out the looks clears them", wait(lambda: host.seat(2)["name"] == "Ana" and "profile" not in host.seat(2)), host.seat(2))

    wrong = Player("Eve", code="ZZZZZZ")
    check("a wrong code is turned away", wait(lambda: any("Wrong join code" in m["message"] for m in wrong.all("error"))))

    # Friends: a look without sitting down, and the host inviting someone by the secret they agreed on.
    KEY, OTHER = "anasSecret0123456789abc", "nobodysSecret0123456789"
    look = Player("", type="look")
    check("the code shows who invites you", wait(lambda: look.all("table")) and look.all("table")[0]["name"] == "Dan"
          and look.all("table")[0]["profile"]["border"] == "laurel" and look.all("table")[0]["open"] == 2, look.messages[2:])
    check("looking takes no seat", host.seat(3)["state"] == "open")
    ana.send(type="lobbyFriend", key=KEY)
    check("the host hears a friend's secret", wait(lambda: host.all("lobbyFriend") == [dict(type="lobbyFriend", seat=2, key=KEY)]))
    check("the others don't", KEY not in json.dumps(ana.messages))
    stranger = Player("", code="", type="look", friend=KEY)
    check("a secret the host didn't confirm finds nothing", wait(lambda: stranger.all("error")) and not stranger.all("table"))
    ana.send(type="lobbyFriends", known=[OTHER], invited=[OTHER])
    host.send(type="lobbyFriends", known=[KEY], invited=[])
    time.sleep(0.3)
    friend = Player("", code="", type="look", friend=KEY)
    check("a friend who isn't invited gets no code", wait(lambda: friend.all("table")) and not friend.all("table")[0]["invited"]
          and "code" not in friend.all("table")[0], friend.all("table"))
    check("the host sees them in the menu", wait(lambda: host.all("lobbyFriendSeen") == [dict(type="lobbyFriendSeen", key=KEY)]))
    host.send(type="lobbyFriends", known=[KEY], invited=[KEY])
    time.sleep(0.3)
    friend = Player("", code="", type="look", friend=KEY)
    check("an invited friend gets the code", wait(lambda: friend.all("table")) and friend.all("table")[0].get("code") == CODE)
    check("only the host names friends", Player("", code="", type="look", friend=OTHER) and not host.all("lobbyFriendSeen")[2:])

    # Decks.
    ana.send(type="ready", ready=True)
    time.sleep(0.5)
    check("no deck, no ready", not host.seat(2)["ready"] and host.seat(2)["deckState"] == "none")
    ana.deck("Commander\n1 Omnath, Locus of Mana\n\nDeck\n5 Lightning Bolt\n", "Too small")
    ana.send(type="ready", ready=True)
    check("a bad deck is refused", wait(lambda: host.seat(2)["deckState"] == "problem") and not host.seat(2)["ready"], host.seat(2))
    check("its owner is told why", len(ana.all("lobbyDeckCheck")) == 1 and ana.all("lobbyDeckCheck")[0]["problems"])
    check("nobody else is told why", not host.all("lobbyDeckCheck") and "Bolt" not in json.dumps(host.messages))
    ana.deck()
    ana.send(type="ready", ready=True)  # before the check is done: it counts once the deck passes
    check("a good deck can be ready", wait(lambda: host.seat(2)["deckState"] == "ok" and host.seat(2)["ready"]), host.seat(2))

    # The host's seat changes.
    ana.send(type="lobbySeat", seat=3, to="closed")
    time.sleep(0.5)
    check("only the host changes seats", host.seat(3)["state"] == "open")
    host.send(type="lobbySeat", seat=3, to="ai", deckText=GOOD, deckName="Robot deck")
    check("the computer takes seat 3", wait(lambda: host.seat(3)["state"] == "ai" and host.seat(3)["deckState"] == "ok"), host.seat(3))
    check("a changed table asks everyone again",
          not host.seat(2)["ready"] and dict(type="lobbyNote", note="tableChanged") in ana.all("lobbyNote"))
    theo = Player("Theo")
    check("the next friend gets seat 4", wait(lambda: theo.lobby().get("you") == 4))
    host.send(type="lobbySeat", seat=4, to="open")
    check("a removed player is told and disconnected", wait(lambda: theo.closed) and theo.all("error"))
    late = Player("Theo")
    check("the seat is free again", wait(lambda: late.lobby().get("you") == 4))
    late.sock.shutdown(socket.SHUT_RDWR)
    check("leaving frees the seat", wait(lambda: host.seat(4)["state"] == "open"))
    host.send(type="lobbySeat", seat=1, to="ai", deckText=GOOD)
    time.sleep(0.3)
    check("the host can't give their own seat away", host.seat(1)["state"] == "player")

    for i in range(12):
        ana.send(type="lobbyChat", text="spam %d" % i)
    time.sleep(0.7)
    check("chat can't be flooded", len(host.all("lobbyChat")) == 1 + 8, len(host.all("lobbyChat")))

    # Start.
    host.deck()
    host.send(type="ready", ready=True)
    ana.send(type="ready", ready=True)
    check("the host may start with a seat open", wait(lambda: host.lobby()["canStart"]) and not host.all("lobbyStart"))
    ana.send(type="lobbyStart")
    time.sleep(0.5)
    check("only the host starts", not host.all("lobbyStart"))
    host.send(type="lobbyStart")
    check("the game starts", wait(lambda: ana.all("lobbyStart")))
    check("three players sit down", wait(lambda: host.all("state"), 60) and
          sorted(p["name"] for p in host.all("state")[-1]["players"]) == ["Ana", "Computer 3", "Dan"],
          [p["name"] for p in (host.all("state") or [{"players": []}])[-1]["players"]])
    stranger = Player("Late")
    check("nobody joins a running game", wait(lambda: stranger.all("error")))
finally:
    server.kill()
    if failed:
        log.flush()
        print(config.with_name("server.log").read_text(encoding="utf-8", errors="replace")[-3000:])
print("%d failed" % len(failed) if failed else "All lobby checks passed.")
sys.exit(1 if failed else 0)
