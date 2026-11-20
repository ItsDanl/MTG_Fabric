"""
Stand-in for Unity: connects to the bridge's GameServer, reads the JSON Lines
stream, checks each message, and prints a short board summary every turn.

Usage:  python tools/watch_game.py [port] [--save-sample file.jsonl]
"""
import json
import socket
import sys
from collections import Counter

port = 7777
sample_path = None
args = sys.argv[1:]
i = 0
while i < len(args):
    if args[i] == "--save-sample":
        sample_path = args[i + 1]
        i += 2
    else:
        port = int(args[i])
        i += 1

problems = []
type_counts = Counter()
event_counts = Counter()
last_turn = None
sample = []
nameless_now, nameless_pending, transient_ids = set(), set(), set()

def check_state(msg):
    """Sanity checks a Unity client would rely on."""
    seen_ids = set()
    for p in msg["players"]:
        for zone in ("hand", "battlefield", "graveyard", "exile", "command"):
            for card in p[zone]:
                if card["id"] in seen_ids:
                    problems.append(f"turn {msg['turn']}: card id {card['id']} appears twice")
                seen_ids.add(card["id"])
                if not card.get("name"):
                    nameless_now.add(card["id"])
    # A card that was nameless in an EARLIER snapshot and is still nameless now = stuck (real bug).
    # A card that was nameless once and then got its name = transient (timing).
    for cid in list(nameless_pending):
        if cid not in nameless_now:
            nameless_pending.discard(cid)
            transient_ids.add(cid)
    for cid in nameless_now:
        nameless_pending.add(cid)
    nameless_now.clear()

def summary(msg):
    lines = [f"--- Turn {msg['turn']} ({msg['phase']}) ---"]
    for p in msg["players"]:
        bf = [c["name"] + (" (T)" if c["tapped"] else "") for c in p["battlefield"]
              if "Land" not in c.get("typeLine", "")]
        lands = sum(1 for c in p["battlefield"] if "Land" in c.get("typeLine", ""))
        lines.append(f"  {p['name']}: life {p['life']}, hand {len(p['hand'])}, "
                     f"lands {lands}, library {p['libraryCount']}")
        if bf:
            lines.append(f"     board: {', '.join(bf[:8])}{' ...' if len(bf) > 8 else ''}")
    return "\n".join(lines)

with socket.create_connection(("127.0.0.1", port)) as sock:
    reader = sock.makefile("r", encoding="utf-8")
    for line in reader:
        try:
            msg = json.loads(line)
        except json.JSONDecodeError as e:
            problems.append(f"bad JSON: {e}: {line[:80]}")
            continue
        type_counts[msg["type"]] += 1
        if sample_path and len(sample) < 400:
            sample.append(line)

        if msg["type"] == "hello":
            print(f"Connected. Protocol version {msg['protocolVersion']}, game type {msg['gameType']}")
        elif msg["type"] == "event":
            event_counts[msg["event"]] += 1
        elif msg["type"] == "state":
            check_state(msg)
            if msg["turn"] != last_turn and msg["turn"] > 0:
                last_turn = msg["turn"]
                print(summary(msg))
        elif msg["type"] == "gameOver":
            print(f"\nGAME OVER - winner: {msg['winner'] or 'draw'} after {msg['turns']} turns")

if sample_path:
    with open(sample_path, "w", encoding="utf-8") as f:
        f.writelines(sample)

print(f"\nMessages received: {dict(type_counts)}")
print(f"Most common events: {event_counts.most_common(8)}")
print(f"Cards briefly nameless, then fixed in a later snapshot: {len(transient_ids)}")
if nameless_pending:
    problems.append(f"cards STILL nameless at the end of the game: {sorted(nameless_pending)}")
print("Problems found:", len(problems))
for p in problems[:10]:
    print("  ", p)
