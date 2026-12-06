"""Copies Campaign content from Forge's Adventure mode into content/campaign/ (run from the repo root):

    python tools/import-campaign-content.py

- enemies.json: name, deck, life, colours, boss / miniboss, rewards hint, from adventure/common/world/enemies.json
  (only enemies whose deck is a Forge .dck file).
- decks/: those enemies' decks.
- items.json: equipment the shop sells (adventure/common/world/items.json): slot, price, max HP change, cards in
  play / in the command zone at the start of each fight. Only items whose effects work in a campaign fight
  (no map-only effects, no hand-size or enemy effects, no mana-shard costs, nothing priced like the Power Nine),
  plus our deck-size bags.
Forge's data is GPL-3.0 like the rest of Forge; re-run after updating vendor/forge.
"""
import json, os, shutil

ADV = os.path.join("vendor", "forge", "forge-gui", "res", "adventure", "common")
OUT = os.path.join("content", "campaign")

def main():
    enemies = json.load(open(os.path.join(ADV, "world", "enemies.json"), encoding="utf-8"))
    os.makedirs(os.path.join(OUT, "decks"), exist_ok=True)
    kept = []
    for e in enemies:
        decks = [d for d in e.get("deck", []) if d.lower().endswith(".dck") and os.path.exists(os.path.join(ADV, d))]
        if not decks or not e.get("life"):
            continue
        copied = []
        for d in decks:
            name = d.replace("\\", "/").split("/")
            target = "_".join(name[1:]) if len(name) > 1 else name[0]   # decks/boss/x.dck -> boss_x.dck
            shutil.copyfile(os.path.join(ADV, d), os.path.join(OUT, "decks", target))
            copied.append("decks/" + target)
        kept.append({
            "name": e["name"],
            "decks": copied,
            "life": e["life"],
            "colors": e.get("colors", ""),
            "boss": bool(e.get("boss")),
            "miniboss": any("miniboss" in d for d in decks),
            "difficulty": e.get("difficulty", 0),
        })
    with open(os.path.join(OUT, "enemies.json"), "w", encoding="utf-8") as f:
        json.dump(kept, f, indent=1)
    print(f"{len(kept)} enemies, {len(os.listdir(os.path.join(OUT, 'decks')))} decks -> {OUT}")

SLOTS = {"Neck", "Left", "Right", "Body", "Boots"}
SKIP_KEYS = {"opponent", "changeStartCards", "moveSpeed", "colorView", "goldModifier", "cardRewardBonus", "name"}
SKIP_NAMES = {"Cheat"}

def card_label(name):
    """'Concordant Crossroads|LEG' -> 'Concordant Crossroads'; token scripts 'r_1_1_goblin' -> '1/1 Goblin token'."""
    name = name.split("|")[0]
    parts = name.split("_")
    if len(parts) >= 4 and parts[1].isdigit() and parts[2].isdigit():
        return f"{parts[1]}/{parts[2]} {' '.join(p for p in parts[3:] if p not in ('a', 'noblock', 'ping')).title()} token"
    if name.startswith("c_a_") or name.startswith("c_e_"):
        return {"c_a_blood_draw": "a Blood token", "c_a_clue_draw": "a Clue", "c_a_food_sac": "a Food",
                "c_a_gold_draw": "a Gold token", "c_a_treasure_sac": "a Treasure", "c_e_shard_draw": "a Shard token"}.get(name, "a token")
    return name

def shard_cards():
    """Adventure custom cards paid with mana shards ({M}): our heroes have no shards, so those items are left out."""
    names = set()
    folder = os.path.join(ADV, "custom_cards")
    for f in os.listdir(folder):
        text = open(os.path.join(folder, f), encoding="utf-8").read()
        if "{M}" in text:
            for line in text.splitlines():
                if line.startswith("Name:"):
                    names.add(line[5:].strip())
    return names

def items():
    shards = shard_cards()
    data = json.load(open(os.path.join(ADV, "world", "items.json"), encoding="utf-8"))
    out, seen = [], set()
    for i in data:
        e = i.get("effect") or {}
        slot, cost = i.get("equipmentSlot"), i.get("cost") or 0
        if slot not in SLOTS or i["name"] in SKIP_NAMES or cost > 15000:
            continue
        if any(k in e for k in ("opponent", "changeStartCards")):
            continue
        hp = e.get("lifeModifier", 0)
        play = e.get("startBattleWithCard") or []
        command = e.get("startBattleWithCardInCommandZone") or []
        if not (hp or play or command) or any(c in shards for c in command):
            continue
        bits = []
        if hp: bits.append(f"{hp:+d} max HP")
        if play:
            labels = [card_label(c) for c in play]
            counted = [(f"{labels.count(l)}× " if labels.count(l) > 1 else "") + l for l in dict.fromkeys(labels)]
            bits.append("Start each fight with " + ", ".join(counted) + " in play")
        if command: bits.append("Start each fight with " + ", ".join(command) + " in the command zone")
        about = ". ".join(bits) + "."
        if i.get("description"): about += " " + i["description"].rstrip(".") + "."
        price = max(20, min(150, int(round(cost / 100 / 5.0)) * 5))
        key = (tuple(play), tuple(command), hp)
        if key in seen:
            continue  # the same item under another name (e.g. "Phoenix" and "Phoenix Charm")
        seen.add(key)
        out.append({"name": i["name"], "slot": slot, "price": price, "maxHp": hp,
                    "battlefield": play, "command": command, "about": about})
    # Ours: bags that raise the deck size limit (see CampaignRules.DeckSizeItems)
    for name, n, price in (("Bigger Pockets", 1, 25), ("Satchel", 5, 60), ("Backpack", 10, 110)):
        out.append({"name": name, "slot": "Bag", "price": price, "maxHp": 0, "battlefield": [], "command": [],
                    "about": f"+{n} to your deck size limit."})
    with open(os.path.join(OUT, "items.json"), "w", encoding="utf-8") as f:
        json.dump(out, f, indent=1)
    print(f"{len(out)} items -> {OUT}/items.json")

if __name__ == "__main__":
    main()
    items()
