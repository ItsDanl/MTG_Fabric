"""Copies Campaign content from Forge's Adventure mode into content/campaign/ (run from the repo root):

    python tools/import-campaign-content.py

- enemies.json: name, deck, life, colours, boss / miniboss, rewards hint, from adventure/common/world/enemies.json
  (only enemies whose deck is a Forge .dck file).
- decks/: those enemies' decks.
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

if __name__ == "__main__":
    main()
