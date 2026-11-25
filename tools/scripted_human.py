"""
A scripted "human" player for testing HumanGameServer (protocol v2) without Unity.
It plays ONLY through the JSON protocol, exactly like Unity will:
  - reads state / prompt / buttons / selection / request messages
  - sends actions (ok, cancel, selectCard, selectPlayer, alphaStrike) and replies to requests

Strategy (simple on purpose): keep the opening hand, play a land each turn, try to cast
cards Forge marks as "actionable" (auto-paying mana), pick the first legal target,
attack with everything sometimes, never block, answer questions with the default.

Usage: python tools/scripted_human.py [port] [--log transcript.jsonl]
"""
import json
import random
import socket
import sys
import threading
import time
from collections import Counter

port = 7777
transcript_path = None
manual_mana = False
join = {}                        # --code / --deck / --name: send a "join" after hello (online games)
rejoin = None                    # --rejoin <seat> <token>: take back a seat after a dropped connection              # --manual-mana: pay by clicking lands instead of pressing "Auto"
args = sys.argv[1:]
i = 0
while i < len(args):
    if args[i] == "--log":
        transcript_path = args[i + 1]; i += 2
    elif args[i] == "--rejoin":
        rejoin = {"type": "rejoin", "seat": int(args[i + 1]), "token": args[i + 2]}; i += 3
    elif args[i] in ("--code", "--deck", "--name"):
        join[args[i][2:]] = args[i + 1]; i += 2
    elif args[i] == "--manual-mana":
        manual_mana = True; i += 1
    else:
        port = int(args[i]); i += 1

random.seed(7)
sock = socket.create_connection(("127.0.0.1", port))
reader = sock.makefile("r", encoding="utf-8")
if rejoin:
    sock.sendall((json.dumps(rejoin) + "\n").encode("utf-8"))
send_lock = threading.Lock()
must_attack = False             # Forge said a creature must attack: attack with everything
nudges_this_input = 0
transcript = open(transcript_path, "w", encoding="utf-8") if transcript_path else None

stats = Counter()
my_ids = set()
state = {}
prompt = {"message": ""}
buttons = {"ok": {"enabled": False, "label": ""}, "cancel": {"enabled": False, "label": ""}}
selection = {"selectableCardIds": [], "actionableCardIds": [], "chosenIds": [], "selectablePlayerIds": [], "min": 0, "max": 0}
tried_this_turn = set()          # (turn, cardId) we already tried to cast/play
lands_played_turn = None
last_input_msg_time = 0.0
input_generation = 0             # +1 on every prompt
decided_generation = -1
lock = threading.Lock()


def send(obj):
    line = json.dumps(obj)
    with send_lock:
        sock.sendall((line + "\n").encode("utf-8"))
    if transcript:
        transcript.write(">> " + line + "\n")
    if obj.get("type") == "action":
        stats["action:" + obj["action"]] += 1


def card_by_id(cid):
    for p in state.get("players", []):
        for zone in ("hand", "battlefield", "graveyard", "exile", "command"):
            for c in p[zone]:
                if c["id"] == cid:
                    return c, zone, p
    return None, None, None


def my_turn():
    return state.get("activePlayerId") in my_ids


def decide():
    """Called once per new prompt, after its buttons/selection have arrived."""
    global lands_played_turn
    text = prompt.get("message", "").lower()
    ok_label = buttons["ok"].get("label", "").lower()
    turn = state.get("turn", 0)
    sel_cards = [c for c in selection.get("selectableCardIds", []) if c not in selection.get("chosenIds", [])]
    sel_players = selection.get("selectablePlayerIds", [])
    chosen = len(selection.get("chosenIds", []))

    if "mulligan" in text or "keep" in ok_label:
        stats["decision:keep"] += 1
        return send({"type": "action", "action": "ok"})
    if "declare attackers" in text or "to attack" in text:
        global must_attack
        my_creatures = [c for p in state.get("players", []) if p["id"] in my_ids
                        for c in p["battlefield"] if c.get("power") is not None and not c["tapped"]]
        if my_creatures and (must_attack or random.random() < 0.6):
            must_attack = False
            stats["decision:alphaStrike"] += 1
            send({"type": "action", "action": "alphaStrike"})
            time.sleep(0.1)
        return send({"type": "action", "action": "ok"})
    if "declare blockers" in text:
        return send({"type": "action", "action": "ok"})  # no blocks
    if ok_label == "auto" or text.startswith("pay ") or "pay the mana" in text:
        mana_sources = selection.get("actionableCardIds", [])
        if manual_mana and mana_sources:
            # Manual tapping: click a land/mana source, like a player would. Forge taps it and asks again.
            stats["decision:tapManually"] += 1
            return send({"type": "action", "action": "selectCard", "cardId": mana_sources[0]})
        stats["decision:autoPay"] += 1
        return send({"type": "action", "action": "ok"})
    # Choosing targets / cards for an effect
    if selection.get("min", 0) > 0 or (sel_cards or sel_players) and not my_main_phase_priority():
        if chosen >= selection.get("min", 0) and buttons["ok"]["enabled"] and (chosen > 0 or selection.get("min", 0) == 0):
            return send({"type": "action", "action": "ok"})
        if sel_players:
            # target an opponent if possible
            opp = [p for p in sel_players if p not in my_ids] or sel_players
            stats["decision:targetPlayer"] += 1
            return send({"type": "action", "action": "selectPlayer", "playerId": opp[0]})
        if sel_cards:
            stats["decision:targetCard"] += 1
            return send({"type": "action", "action": "selectCard", "cardId": sel_cards[0]})
    # Normal priority: on my main phase, play a land, else try a castable card
    if my_main_phase_priority():
        actionable = selection.get("actionableCardIds", [])
        hand_ids = {c["id"] for p in state.get("players", []) if p["id"] in my_ids for c in p["hand"]}
        candidates = [cid for cid in actionable if cid in hand_ids and (turn, cid) not in tried_this_turn]
        lands = [cid for cid in candidates if "Land" in (card_by_id(cid)[0] or {}).get("typeLine", "")]
        spells = [cid for cid in candidates if cid not in lands]
        pick = None
        if lands and lands_played_turn != turn:
            pick = lands[0]; lands_played_turn = turn
        elif spells:
            pick = spells[0]
        if pick is not None:
            tried_this_turn.add((turn, pick))
            c = card_by_id(pick)[0] or {}
            stats["decision:play " + ("land" if pick in lands else "spell")] += 1
            return send({"type": "action", "action": "selectCard", "cardId": pick})
    if buttons["ok"]["enabled"]:
        return send({"type": "action", "action": "ok"})
    if buttons["cancel"]["enabled"]:
        return send({"type": "action", "action": "cancel"})


def my_main_phase_priority():
    return my_turn() and state.get("phase") in ("MAIN1", "MAIN2")


def answer(req):
    kind = req.get("kind")
    stats["request:" + kind] += 1
    reply = {"type": "reply", "requestId": req["requestId"]}
    if kind in ("confirm", "option"):
        reply["index"] = req.get("default", 0)
        if "must attack" in (req.get("message") or ""):
            global must_attack
            must_attack = True
    elif kind == "order":
        reply["indices"] = list(range(len(req.get("options", []))))
    elif kind in ("choose", "chooseEntity", "chooseAbility"):
        n = max(req.get("min", 0), 0)
        if kind == "chooseAbility" or (kind == "chooseEntity" and n == 0 and req.get("max", 1) >= 1):
            n = 1  # pick something when it's optional, so effects actually happen
        n = min(n, len(req.get("options", [])))
        reply["indices"] = list(range(n))
    elif kind in ("number", "text"):
        reply["value"] = req.get("initial") or "0"
    # assignCombatDamage / assignAmount: send nothing extra -> server uses its default split
    send(reply)


def watchdog():
    """If we acted and nothing new happened for a while, nudge the game with OK (or Cancel)."""
    global decided_generation
    while True:
        time.sleep(0.5)
        with lock:
            idle = time.time() - last_input_msg_time
            global nudges_this_input
            if idle > 2.0 and decided_generation == input_generation and nudges_this_input < 3 \
                    and (buttons["ok"]["enabled"] or buttons["cancel"]["enabled"]):
                nudges_this_input += 1
                stats["watchdog nudges"] += 1
                if buttons["ok"]["enabled"]:
                    send({"type": "action", "action": "ok"})
                else:
                    send({"type": "action", "action": "cancel"})


def decider():
    global decided_generation
    while True:
        time.sleep(0.05)
        with lock:
            if decided_generation != input_generation and time.time() - last_input_msg_time > 0.12:
                decided_generation = input_generation
                try:
                    decide()
                except Exception as e:
                    stats["decide errors"] += 1
                    print("decide error:", e)


threading.Thread(target=decider, daemon=True).start()
threading.Thread(target=watchdog, daemon=True).start()

game_over = None
opponent_hand_visible = False
in_reveal = False
for line in reader:
    if transcript:
        transcript.write("<< " + line)
    msg = json.loads(line)
    t = msg["type"]
    stats["msg:" + t] += 1
    with lock:
        if t == "hello":
            print(f"Connected: protocol v{msg['protocolVersion']}, seat {msg['seat']}")
            if join:
                j = {"type": "join", "name": join.get("name", "Scripted"), "code": join.get("code")}
                if "deck" in join:
                    j["deckText"] = open(join["deck"], encoding="utf-8").read()
                send(j)
        elif t == "openView":
            my_ids = set(msg["myPlayerIds"])
        elif t == "state":
            # Hidden information: another player's hand may only be visible while Forge reveals it.
            # A reveal is announced by a "Looking at cards in ..." prompt and lasts until the cards are hidden again.
            # Teammates may see each other's hands (CR 810.5), so only opponents count.
            mine = [p for p in msg["players"] if p["id"] in my_ids]
            opponents = set(mine[0].get("opponentIds", [])) if mine else set()
            visible = any(p["id"] in opponents and p["hand"] for p in msg["players"])
            if not visible:
                in_reveal = False
            opponent_hand_visible = visible and not in_reveal
            state = msg
        elif t == "prompt":
            if opponent_hand_visible:
                if msg["message"].startswith("Looking at cards"):
                    stats["opponent hand revealed by Forge"] += 1
                    in_reveal = True
                else:
                    stats["PROBLEM: saw opponent hand"] += 1
                opponent_hand_visible = False
            prompt = msg
            input_generation += 1
            nudges_this_input = 0
            last_input_msg_time = time.time()
        elif t == "buttons":
            buttons = msg
            last_input_msg_time = time.time()
        elif t == "selection":
            selection = msg
            last_input_msg_time = time.time()
        elif t in ("error",):
            stats["server errors"] += 1
            print("SERVER ERROR:", msg)
        elif t == "gameOver":
            game_over = msg
            break
    if t == "request":
        threading.Thread(target=answer, args=(msg,), daemon=True).start()

print("\n=== scripted human summary ===")
if game_over:
    print(f"GAME OVER: winner={game_over['winner'] or 'draw'} turns={game_over['turns']}")
else:
    print("Connection ended without gameOver")
me = [p for p in state.get("players", []) if p["id"] in my_ids]
if me:
    p = me[0]
    print(f"My final state: life {p['life']}, battlefield {len(p['battlefield'])} cards, graveyard {len(p['graveyard'])}")
for k, v in sorted(stats.items()):
    print(f"  {k}: {v}")
