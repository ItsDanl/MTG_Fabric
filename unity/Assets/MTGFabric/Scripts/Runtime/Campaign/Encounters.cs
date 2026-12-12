using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace MTGFabric.Campaign
{
    /// <summary>
    /// One encounter card: what the team can vote to do next (a fight, a campfire, an event...). The host deals a hand
    /// of them every floor (<see cref="EncounterDeck"/>); everything a hero needs to decide is on the card, so the
    /// vote screen never hides what a choice means (except the Uncharted Path, which is the point of it).
    /// </summary>
    public sealed class Encounter
    {
        /// <summary>Unique in the run (the fight in progress is told apart by it).</summary>
        public int id;
        /// <summary>battle · elite · boss · treasure · campfire · event · mystery</summary>
        public string kind;
        /// <summary>The floor it was dealt on (0-based).</summary>
        public int floor;
        /// <summary>Fights: the enemy (content/campaign/enemies.json), its deck (relative to content/campaign) and its
        /// life for this team (already scaled to the number of heroes, see <see cref="Balance.EnemyLife"/>).</summary>
        public string enemy, deck;
        public int life;
        /// <summary>Fights: the enemy's colours ("BG"), shown as mana pips in the card's corner.</summary>
        public string colors;
        /// <summary>Elites (1) and the boss (2): boss emblem card names, in play from the start.</summary>
        public List<string> emblems = new List<string>();
        /// <summary>A few cards from the enemy's deck (the card's hover tells you what you're up against).</summary>
        public List<string> keyCards = new List<string>();
        /// <summary>Events: which one (see <see cref="Rooms.Events"/>).</summary>
        public string eventId;
        /// <summary>The card whose art (Scryfall art crop) is shown on the encounter card; null = the kind's icon only.</summary>
        public string art;
        /// <summary>An elite the team passed on, back again.</summary>
        public bool hunting;
        /// <summary>An Uncharted Path the team took: what it turned out to be is <see cref="kind"/>, this says it was hidden.</summary>
        public bool revealed;

        public static class Kinds
        {
            public const string Battle = "battle", Elite = "elite", Boss = "boss", Treasure = "treasure",
                Campfire = "campfire", Event = "event", Mystery = "mystery",
                Shop = "shop"; // not a card: the room after every won fight
        }

        public bool IsFight => kind == Kinds.Battle || kind == Kinds.Elite || kind == Kinds.Boss;
    }

    /// <summary>
    /// Every balance number of the campaign in one place, so tuning is one file. Party size (1-4 heroes, AI allies
    /// included) scales the enemies and the gold. Heroes take their turns one after another (Hero 1, Hero 2, ...,
    /// then the enemy), so a bigger team gets more turns per enemy turn: the enemy gets more life per hero, and an
    /// extra emblem from 3 heroes on. Gold is not split: every hero gets the whole reward in their own purse, and a
    /// player alone (AI allies don't count: they never shop) gets <see cref="SoloGoldMultiplier"/> times as much.
    /// </summary>
    public static class Balance
    {
        /// <summary>Floors before the boss. The hand on floor <see cref="Floors"/> is the boss alone.</summary>
        public const int Floors = 12;
        public const int HandSize = 4;
        /// <summary>From this floor on, elites can be dealt.</summary>
        public const int EliteFloor = 3;
        /// <summary>A treasure is always in this floor's hand; a campfire in the last hand before the boss.</summary>
        public const int TreasureFloor = 6;

        /// <summary>Enemy life × this: 1 hero ×1, 2 ×1.75, 3 ×2.5, 4 ×3.25 (each hero gets a full turn per enemy turn).</summary>
        public static float EnemyLifeScale(int heroes) => 1f + 0.75f * (Math.Max(1, heroes) - 1);
        /// <summary>Gold × this when one human plays alone (with or without AI allies). Dan's number: x3.</summary>
        public const int SoloGoldMultiplier = 3;
        static int GoldScale(bool solo) => solo ? SoloGoldMultiplier : 1;

        /// <summary>Base life range per tier (Forge Adventure's own numbers are clamped into it, then scaled to the team).</summary>
        public static (int min, int max) LifeTier(string kind, int floor)
        {
            switch (kind)
            {
                case Encounter.Kinds.Boss: return (40, 50);
                case Encounter.Kinds.Elite: return floor < 8 ? (22, 30) : (28, 36);
                default: return floor < 4 ? (8, 14) : floor < 8 ? (14, 20) : (18, 26);
            }
        }

        public static int EnemyLife(int forgeLife, string kind, int floor, int heroes)
        {
            var (min, max) = LifeTier(kind, floor);
            int baseLife = Math.Max(min, Math.Min(max, forgeLife));
            return (int)Math.Round(baseLife * EnemyLifeScale(heroes));
        }

        /// <summary>Gold for winning a fight (before the solo bonus), paid to every hero: a range.</summary>
        static (int min, int max) BaseGold(string kind) =>
            kind == Encounter.Kinds.Boss ? (100, 100) : kind == Encounter.Kinds.Elite ? (55, 70) : (30, 40);

        /// <summary>What each hero gets for winning a fight of this kind (<paramref name="solo"/>: one human player).</summary>
        public static (int min, int max) GoldRange(string kind, bool solo)
        {
            var (a, b) = BaseGold(kind);
            int k = GoldScale(solo);
            return (a * k, b * k);
        }

        public static int Gold(string kind, bool solo, Random rng)
        {
            var (a, b) = GoldRange(kind, solo);
            return a + rng.Next(b - a + 1);
        }

        /// <summary>What each hero finds in a treasure (Hidden Cache).</summary>
        public static (int min, int max) TreasureGold(bool solo)
        {
            int k = GoldScale(solo);
            return (20 * k, 30 * k);
        }

        /// <summary>Boss emblems: an elite gets one, the boss two; one more for both with 3-4 heroes, and battles get
        /// one with 4 heroes (the enemy takes one turn for every 3-4 hero turns).</summary>
        public static int Emblems(string kind, int heroes = 1)
        {
            int n = kind == Encounter.Kinds.Boss ? 2 : kind == Encounter.Kinds.Elite ? 1 : 0;
            if (kind == Encounter.Kinds.Boss || kind == Encounter.Kinds.Elite) return n + (heroes >= 3 ? 1 : 0);
            return n + (heroes >= 4 ? 1 : 0);
        }
    }

    /// <summary>
    /// Deals the encounter cards the team votes on: 4 a floor (5 after the Seer), every card a different encounter.
    /// The act is planned (<see cref="Plan"/>): half the floors are fight floors (choose your foe: battles, maybe an
    /// elite), the others roads (at least one fight and one thing that isn't). The rules of a hand, so it always holds
    /// a real choice:
    /// no elites before <see cref="Balance.EliteFloor"/>; a treasure on <see cref="Balance.TreasureFloor"/>; a campfire
    /// before the boss; an elite the team passed on comes back ("hunting you"); the boss is dealt alone.
    /// The same run and floor always deal the same hand.
    /// </summary>
    public static class EncounterDeck
    {
        /// <summary>Art for the kinds and events without an enemy (real cards' art crops, from Scryfall).</summary>
        public static readonly Dictionary<string, string> Art = new Dictionary<string, string>
        {
            [Encounter.Kinds.Campfire] = "Campfire",
            [Encounter.Kinds.Treasure] = "Revel in Riches",
            [Encounter.Kinds.Mystery] = "Mystic Sanctuary",
            ["glade"] = "Sylvan Safekeeper",
            ["altar"] = "Altar of Dementia",
            ["hermit"] = "Hermit Druid",
            ["gambler"] = "Krark's Thumb",
            ["hoard"] = "Hoarding Dragon",
            ["armory"] = "Forge Armor",
            ["well"] = "Font of Fortunes",
            ["sparring"] = "Sparring Mummy",
            ["seer"] = "Augur of Bolas",
        };

        public const string FightFloor = "fight", RoadFloor = "road";

        /// <summary>
        /// Plans the act: which floors are fight floors (choose your foe) and which are roads (anything). Floor 1 is a
        /// fight; the treasure floor and the floor before the boss are roads; half the floors are fights, never three
        /// of a kind in a row. The plan is on the journey track from the start, so the team can see what's coming.
        /// </summary>
        public static List<string> Plan(int seed)
        {
            var rng = new Random(seed * 31 + 17);
            int fights = Balance.Floors / 2;
            for (int attempt = 0; ; attempt++)
            {
                var plan = new string[Balance.Floors];
                plan[0] = FightFloor;
                plan[Balance.TreasureFloor] = RoadFloor;
                plan[Balance.Floors - 1] = RoadFloor;
                var open = Enumerable.Range(0, Balance.Floors).Where(i => plan[i] == null).OrderBy(_ => rng.Next()).ToList();
                for (int i = 0; i < open.Count; i++) plan[open[i]] = i < fights - 1 ? FightFloor : RoadFloor;
                bool ok = true;
                for (int i = 2; i < plan.Length; i++)
                    if (plan[i] == plan[i - 1] && plan[i] == plan[i - 2]) ok = false;
                if (ok || attempt > 200) return plan.ToList();
            }
        }

        public static bool IsFightFloor(RunState run, int floor) =>
            floor < Balance.Floors && (floor == 0 || (run.schedule.Count > floor && run.schedule[floor] == FightFloor));

        public static Random RngFor(RunState run) => new Random(run.seed * 7919 + run.floor * 104729 + run.act);

        /// <summary>
        /// Deals the hand for the current floor into <see cref="RunState.hand"/> (replacing it). Fights need the enemy
        /// roster; without one (tests, a missing file) fights become events.
        /// </summary>
        public static void Deal(RunState run, List<Enemy> roster, string contentRoot)
        {
            var rng = RngFor(run);
            int f = run.floor, heroes = Math.Max(1, run.heroes.Count);
            var hand = new List<Encounter>();
            var usedEnemies = new HashSet<string>(run.met);
            var usedEvents = new HashSet<string>();
            // The team's first fight is against a rival with a starter deck like their own (a fair, quick start),
            // never one a hero is playing, and a different one on each card.
            bool firstFight = !run.path.Any(p => p.IsFight);
            var usedStarters = new HashSet<string>(run.heroes.Select(h => h.starterDeck).Where(s => s != null));

            Encounter Make(string kind)
            {
                var e = new Encounter { id = run.nextId++, kind = kind, floor = f };
                bool rival = firstFight && kind == Encounter.Kinds.Battle && ArmRival(e, contentRoot, usedStarters, heroes, rng);
                if (e.IsFight && !rival && !Arm(e, roster, contentRoot, usedEnemies, heroes, rng)) e = new Encounter { id = e.id, kind = Encounter.Kinds.Event, floor = f };
                if (e.kind == Encounter.Kinds.Event)
                {
                    var open = Rooms.Events.Keys.Where(k => !usedEvents.Contains(k)).OrderBy(k => k).ToList();
                    if (open.Count == 0) open = Rooms.Events.Keys.OrderBy(k => k).ToList();
                    e.eventId = open[rng.Next(open.Count)];
                    usedEvents.Add(e.eventId);
                }
                if (e.art == null) Art.TryGetValue(e.eventId ?? e.kind, out e.art);
                return e;
            }

            void AddHunter()
            {
                var h = run.hunter;
                h.id = run.nextId++; // a fresh card: votes from the last floor don't carry over
                h.hunting = true;
                h.floor = f;
                if (h.enemy != null) usedEnemies.Add(h.enemy);
                hand.Add(h);
            }

            if (run.schedule.Count == 0) run.schedule = Plan(run.seed);
            if (f >= Balance.Floors)
            {
                hand.Add(Make(Encounter.Kinds.Boss));
            }
            else if (IsFightFloor(run, f))
            {
                // Choose your foe: battles, and (deeper in) an elite that pays more; a hunter takes the elite's place.
                if (run.hunter != null) AddHunter();
                else if (f >= Balance.EliteFloor && rng.NextDouble() < 0.6) hand.Add(Make(Encounter.Kinds.Elite));
                while (hand.Count < Balance.HandSize + Math.Max(0, run.foresight)) hand.Add(Make(Encounter.Kinds.Battle));
                hand = hand.OrderBy(_ => rng.Next()).ToList();
            }
            else
            {
                int size = Balance.HandSize + Math.Max(0, run.foresight);
                if (run.hunter != null) AddHunter();
                if (f == Balance.Floors - 1) hand.Add(Make(Encounter.Kinds.Campfire));
                if (f == Balance.TreasureFloor) hand.Add(Make(Encounter.Kinds.Treasure));
                if (!hand.Any(e => e.IsFight)) hand.Add(Make(f >= Balance.EliteFloor && rng.NextDouble() < 0.25 ? Encounter.Kinds.Elite : Encounter.Kinds.Battle));
                int guard = 0;
                while (hand.Count < size && guard++ < 100)
                {
                    string kind = Draw(f, rng);
                    if (!Allowed(kind, hand, f, run)) continue;
                    hand.Add(Make(kind));
                }
                // A real choice: something that isn't a fight too.
                if (hand.All(e => e.IsFight))
                {
                    int i = hand.FindLastIndex(e => e.kind == Encounter.Kinds.Battle && !e.hunting);
                    if (i >= 0) hand[i] = Make(Encounter.Kinds.Event);
                }
                hand = hand.OrderBy(_ => rng.Next()).ToList();
            }
            run.hand = hand;
            run.foresight = 0;
            run.hunter = null;
        }

        static readonly (string kind, int weight)[] Weights =
        {
            (Encounter.Kinds.Battle, 34), (Encounter.Kinds.Event, 26), (Encounter.Kinds.Elite, 12),
            (Encounter.Kinds.Campfire, 10), (Encounter.Kinds.Treasure, 8), (Encounter.Kinds.Mystery, 10),
        };

        static string Draw(int floor, Random rng)
        {
            // Later floors lean on elites; the first floors on plain battles and events.
            int Weight((string kind, int weight) w) =>
                w.kind == Encounter.Kinds.Elite ? (floor >= Balance.EliteFloor ? w.weight + 2 * (floor - Balance.EliteFloor) : 0) : w.weight;
            int total = Weights.Sum(Weight), x = rng.Next(total);
            foreach (var w in Weights)
            {
                x -= Weight(w);
                if (x < 0) return w.kind;
            }
            return Encounter.Kinds.Battle;
        }

        static bool Allowed(string kind, List<Encounter> hand, int floor, RunState run)
        {
            int n = hand.Count(e => e.kind == kind);
            // No free ride: a treasure isn't offered again right after one was taken (two floors), nor a campfire
            // right after a rest. Elites and battles are always on offer.
            bool Recent(int floors) => run.path.Skip(Math.Max(0, run.path.Count - floors)).Any(e => e.kind == kind);
            if (kind == Encounter.Kinds.Treasure && Recent(2)) return false;
            if (kind == Encounter.Kinds.Campfire && Recent(1)) return false;
            switch (kind)
            {
                case Encounter.Kinds.Battle: return n < 2;
                case Encounter.Kinds.Elite: return n < 1 && floor >= Balance.EliteFloor;
                case Encounter.Kinds.Event: return n < 2;
                case Encounter.Kinds.Treasure: return n < 1 && floor >= 2;
                case Encounter.Kinds.Campfire: return n < 1 && floor >= 3;
                case Encounter.Kinds.Mystery: return n < 1 && floor >= 2;
                default: return false;
            }
        }

        /// <summary>Gives a fight card its enemy, deck, life, emblems and art. False if no enemy fits.</summary>
        /// <summary>
        /// The first fight's enemy: a rival adventurer playing a random starter deck (content/campaign/starters), so the
        /// run opens with a fair fight instead of one of Forge's tuned enemy decks. Battle life, no emblems beyond the
        /// usual. False (a normal enemy instead) if the starters can't be read.
        /// </summary>
        static bool ArmRival(Encounter e, string contentRoot, HashSet<string> used, int heroes, Random rng)
        {
            if (contentRoot == null) return false;
            var starters = DeckFile.Starters(contentRoot);
            var options = starters.Keys.Where(k => !used.Contains(k)).OrderBy(k => k).ToList();
            if (options.Count == 0) options = starters.Keys.OrderBy(k => k).ToList();
            if (options.Count == 0) return false;
            string pick = options[rng.Next(options.Count)];
            used.Add(pick);
            var cards = DeckFile.ReadMain(starters[pick]);
            e.enemy = "Rival " + DeckFile.ShortName(pick) + " Adventurer";
            e.deck = "starters/" + Path.GetFileName(starters[pick]); // relative to content/campaign, like enemy decks
            e.colors = string.Concat(new[] { ("Plains", 'W'), ("Island", 'U'), ("Swamp", 'B'), ("Mountain", 'R'), ("Forest", 'G') }
                .Where(b => cards.Contains(b.Item1)).Select(b => b.Item2));
            e.life = Balance.EnemyLife(RivalLife, e.kind, e.floor, heroes);
            e.emblems = CampaignFight.Emblems.OrderBy(_ => rng.Next()).Take(Balance.Emblems(e.kind, heroes)).ToList();
            e.keyCards = DeckFile.KeyCards(cards, 4);
            e.art = e.keyCards.FirstOrDefault();
            return true;
        }

        /// <summary>A rival's base life before the team scaling (clamped to the first floors' battle range, 8-14).</summary>
        public const int RivalLife = 12;

        static bool Arm(Encounter e, List<Enemy> roster, string contentRoot, HashSet<string> used, int heroes, Random rng)
        {
            if (roster == null || roster.Count == 0) return false;
            Func<Enemy, bool> fits;
            if (e.kind == Encounter.Kinds.Boss) fits = x => x.boss && x.life >= 30 && x.life <= 60;
            else if (e.kind == Encounter.Kinds.Elite) fits = x => !x.boss && (x.miniboss || (x.life > 25 && x.life <= 45));
            else if (e.floor < 4) fits = x => !x.boss && !x.miniboss && x.life <= 15;
            else fits = x => !x.boss && !x.miniboss && x.life > 12 && x.life <= 30;
            var options = roster.Where(x => fits(x) && x.decks.Count > 0 && !used.Contains(x.name)).ToList();
            if (options.Count == 0) options = roster.Where(x => fits(x) && x.decks.Count > 0).ToList();
            if (options.Count == 0) return false;
            var enemy = options[rng.Next(options.Count)];
            used.Add(enemy.name);
            e.enemy = enemy.name;
            e.colors = enemy.colors ?? "";
            e.deck = enemy.decks[rng.Next(enemy.decks.Count)];
            e.life = Balance.EnemyLife(enemy.life, e.kind, e.floor, heroes);
            e.emblems = CampaignFight.Emblems.OrderBy(_ => rng.Next()).Take(Balance.Emblems(e.kind, heroes)).ToList();
            if (contentRoot != null)
            {
                string file = Path.Combine(contentRoot, "campaign", e.deck);
                if (File.Exists(file))
                {
                    var cards = DeckFile.ReadMain(file);
                    e.keyCards = DeckFile.KeyCards(cards, 4);
                    e.art = ArtFor(enemy.name, cards) ?? e.keyCards.FirstOrDefault();
                }
            }
            return true;
        }

        /// <summary>
        /// The card whose art best shows this enemy: one named like it ("Goblin Chief" → a Goblin card, "Jace" → a Jace),
        /// the longest name match first; null when none matches (then the deck's key card).
        /// </summary>
        public static string ArtFor(string enemy, List<string> deck)
        {
            var words = enemy.Split(' ', '-', ',', '_').Where(w => w.Length >= 3 && !char.IsDigit(w[0])).ToList();
            if (words.Count == 0) return null;
            var names = deck.Distinct().Where(c => !c.Contains("//")).ToList();
            string full = names.FirstOrDefault(c => c.StartsWith(enemy + ",") || c == enemy);
            if (full != null) return full;
            return names
                .Select(c => (card: c, score: words.Count(w => c.Split(' ', ',', '-').Any(x => string.Equals(x, w, StringComparison.OrdinalIgnoreCase)))))
                .Where(x => x.score > 0)
                .OrderByDescending(x => x.score).ThenBy(x => deck.Count(c => c == x.card)).ThenBy(x => x.card)
                .Select(x => x.card).FirstOrDefault();
        }

        /// <summary>
        /// The Uncharted Path, once taken: what it really is. Mostly an event or a treasure; sometimes an ambush (a
        /// battle) or, deeper in, an elite. The card keeps its id (the vote already chose it).
        /// </summary>
        public static void Reveal(RunState run, Encounter e, List<Enemy> roster, string contentRoot)
        {
            if (e == null || e.kind != Encounter.Kinds.Mystery) return;
            var rng = new Random(run.seed ^ (e.id * 7349));
            double x = rng.NextDouble();
            string kind = x < 0.45 ? Encounter.Kinds.Event : x < 0.65 ? Encounter.Kinds.Treasure : x < 0.75 ? Encounter.Kinds.Campfire
                : x < 0.92 || e.floor < Balance.EliteFloor ? Encounter.Kinds.Battle : Encounter.Kinds.Elite;
            e.kind = kind;
            e.revealed = true;
            e.art = null;
            if (e.IsFight && !Arm(e, roster, contentRoot, new HashSet<string>(run.met), Math.Max(1, run.heroes.Count), rng))
                e.kind = Encounter.Kinds.Event;
            if (e.kind == Encounter.Kinds.Event)
            {
                var ids = Rooms.Events.Keys.OrderBy(k => k).ToList();
                e.eventId = ids[rng.Next(ids.Count)];
            }
            if (e.art == null) Art.TryGetValue(e.eventId ?? e.kind, out e.art);
        }
    }

    /// <summary>What an encounter card says: everything the card face and its hover preview show. Plain text with
    /// TextMeshPro tags; the same words for every hero.</summary>
    public sealed class EncounterText
    {
        public string title, type, rules, flavor;
        /// <summary>Extra boxes for the hover preview (title, text): emblems, the enemy's deck, what a choice does.</summary>
        public List<(string title, string text)> notes = new List<(string, string)>();
        /// <summary>The corner of the card: the enemy's colours as mana symbols ("{B}{G}"), or empty.</summary>
        public string cost = "";
        /// <summary>Fights: the enemy's life for this team (the card's bottom-right box).</summary>
        public int life;

        public static string KindName(string kind) => kind != null && KindNames.TryGetValue(kind, out var k) ? k : kind ?? "";

        static string Range((int a, int b) r) => r.a == r.b ? r.a.ToString() : r.a + "–" + r.b;

        public static readonly Dictionary<string, string> KindNames = new Dictionary<string, string>
        {
            [Encounter.Kinds.Battle] = "Battle", [Encounter.Kinds.Elite] = "Elite", [Encounter.Kinds.Boss] = "Boss",
            [Encounter.Kinds.Treasure] = "Treasure", [Encounter.Kinds.Campfire] = "Rest", [Encounter.Kinds.Event] = "Event",
            [Encounter.Kinds.Mystery] = "Unknown", [Encounter.Kinds.Shop] = "Shop",
        };

        /// <param name="solo">One human player: gold shown with the solo bonus.</param>
        public static EncounterText For(Encounter e, int heroes, Func<string, string> emblemText = null, int curse = 0, bool solo = false)
        {
            // Card text, not commentary: the facts that differ between cards (gold, emblems, choices), nothing the
            // screen or the type line already says.
            var t = new EncounterText();
            string kindName = KindNames.TryGetValue(e.kind, out var k) ? k : e.kind;
            t.type = "Encounter — " + kindName;
            switch (e.kind)
            {
                case Encounter.Kinds.Battle:
                case Encounter.Kinds.Elite:
                case Encounter.Kinds.Boss:
                    t.title = e.enemy ?? kindName;
                    t.life = e.life + Math.Max(0, curse);
                    t.cost = string.Concat((e.colors ?? "").Select(c => "{" + c + "}"));
                    var lines = new List<string>();
                    if (e.kind != Encounter.Kinds.Boss) lines.Add($"<b>{Range(Balance.GoldRange(e.kind, solo))} gold</b>" + (heroes > 1 && !solo ? " each" : ""));
                    foreach (string em in e.emblems)
                    {
                        string et = emblemText?.Invoke(em);
                        lines.Add("<b>" + em.Replace("Boss Emblem - ", "") + ":</b> " + (string.IsNullOrEmpty(et) ? "boss emblem" : et));
                    }
                    t.rules = string.Join("\n", lines);
                    if (e.emblems.Count == 0 && e.keyCards.Count > 0)
                        t.flavor = string.Join(", ", e.keyCards.Take(3)) + "…";
                    if (curse > 0) t.notes.Add(("Cursed Hoard", $"+{curse} life"));
                    if (e.hunting) t.notes.Add(("Hunting", "Skipped last floor. It comes back until you fight it."));
                    foreach (string em in e.emblems)
                        t.notes.Add((em.Replace("Boss Emblem - ", "") + " <size=80%><color=#8A93A6>boss emblem</color></size>",
                            emblemText?.Invoke(em) ?? ""));
                    if (e.keyCards.Count > 0) t.notes.Add(("Their deck", string.Join(", ", e.keyCards) + "…"));
                    break;
                case Encounter.Kinds.Treasure:
                    t.title = "Hidden Cache";
                    t.rules = $"<b>{Range(Balance.TreasureGold(solo))} gold</b>" + (heroes > 1 && !solo ? " each" : "") + "\nEach hero picks 1 of 3 rares";
                    break;
                case Encounter.Kinds.Campfire:
                    t.title = "Campfire";
                    t.rules = $"<b>Rest:</b> heal {Rooms.RestHeal} HP\n<b>Train:</b> +{Rooms.TrainMaxHp} max HP";
                    break;
                case Encounter.Kinds.Mystery:
                    t.title = "Uncharted Path";
                    t.rules = "Unknown";
                    t.notes.Add(("Odds", "Event 45% · Treasure 20% · Campfire 10% · Battle 17% · Elite 8%"));
                    break;
                case Encounter.Kinds.Event:
                    if (e.eventId != null && Rooms.Events.TryGetValue(e.eventId, out var ev))
                    {
                        t.title = ev.title;
                        t.rules = string.Join("\n", ev.options.Where(o => o != "leave")
                            .Select(o => "<b>" + Rooms.Option(o).title + ":</b> " + Rooms.Option(o).about));
                    }
                    else { t.title = "Event"; t.rules = ""; }
                    break;
                default:
                    t.title = kindName;
                    t.rules = "";
                    break;
            }
            if (e.revealed) t.notes.Insert(0, ("Uncharted Path", "Revealed"));
            return t;
        }
    }
}
