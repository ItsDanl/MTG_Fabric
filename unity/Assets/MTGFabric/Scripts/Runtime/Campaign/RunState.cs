using System.Collections.Generic;
using System.Linq;

namespace MTGFabric.Campaign
{
    /// <summary>
    /// One campaign run, kept by the host's game (the authority between fights) and sent to every hero's game.
    /// Plain data: saved as JSON (<see cref="RunStore"/>), changed only through <see cref="CampaignRules"/>.
    /// Forge is the authority inside a fight; this is everything around it.
    /// </summary>
    public sealed class RunState
    {
        /// <summary>Save format. 3: every hero has their own gold (<see cref="Hero.gold"/>); older runs had one team purse.</summary>
        public int version = 3;
        public int seed;
        /// <summary>The run's join code: kept so a resumed run takes the same invite code, and friends their seats.</summary>
        public string joinCode;
        public int act = 1;
        /// <summary>Floors cleared this act (0 = the first choice). At <see cref="Balance.Floors"/> the boss is dealt.</summary>
        public int floor;
        /// <summary>What each floor deals (planned at the start, shown on the journey track): "fight" = choose your foe
        /// (only fights), "road" = choose your road (mixed). See <see cref="EncounterDeck.Plan"/>.</summary>
        public List<string> schedule = new List<string>();
        /// <summary>The encounter cards the team is voting on (empty while the host deals).</summary>
        public List<Encounter> hand = new List<Encounter>();
        /// <summary>The encounter being played (or last played); null before the first vote.</summary>
        public Encounter current;
        /// <summary>Every encounter the team chose, in order (the journey track at the bottom of the vote screen).</summary>
        public List<Encounter> path = new List<Encounter>();
        /// <summary>An elite the team passed on: it comes back in the next hand ("hunting you").</summary>
        public Encounter hunter;
        /// <summary>Next id for a dealt encounter card (ids never repeat in a run).</summary>
        public int nextId = 1;
        /// <summary>Enemies already fought this run (never dealt again).</summary>
        public List<string> met = new List<string>();
        /// <summary>The Seer's reading: the next hand has one card more.</summary>
        public int foresight;
        /// <summary>The Cursed Hoard: the next enemy starts with this much more life.</summary>
        public int curse;
        /// <summary>What happened this run (the end screen's numbers).</summary>
        public RunStats stats = new RunStats();
        /// <summary>The id of <see cref="current"/>, or -1 (the fight in progress is told apart by it).</summary>
        [Newtonsoft.Json.JsonIgnore] public int position => current?.id ?? -1;
        public List<Hero> heroes = new List<Hero>();
        /// <summary>Easy / Medium / Hard (chosen at New run): sets the heroes' starting health. Null in runs saved before
        /// difficulty existed: their heroes started at 10, and a friend joining later does too.</summary>
        public string difficulty;
        /// <summary>Fights the team has lost. The run ends when they reach <see cref="CampaignRules.Lives"/>.</summary>
        public int livesLost;
        /// <summary>The enemy that just beat the team (they lost a life and moved on, unrewarded); cleared on the next move.</summary>
        public string defeatedBy;
        /// <summary>The old shared team purse: only set in runs saved before version 3. <see cref="CampaignRules.Upgrade"/>
        /// gives every hero a copy of it and sets it to 0. Gold now lives on each hero (<see cref="Hero.gold"/>).</summary>
        public int gold;
        /// <summary>Shared cards: one entry per copy. Anyone can grab them into their own cards.</summary>
        public List<string> inventory = new List<string>();
        /// <summary>Shared equipment (anyone can grab and wear it).</summary>
        public List<string> teamItems = new List<string>();
        /// <summary>Shared unopened booster packs (anyone can grab one).</summary>
        public List<Pack> sharedPacks = new List<Pack>();
        /// <summary>lobby (heroes joining, picking decks) · map · fight · reward · room (campfire, shop, event) · won · lost</summary>
        public string status = Status.Lobby;
        /// <summary>Which hero breaks tied votes; moves to the next hero after every vote.</summary>
        public int pathfinder;
        /// <summary>Votes on the hand: hero id → encounter id. Cleared when the team moves on.</summary>
        public Dictionary<string, int> votes = new Dictionary<string, int>();
        /// <summary>After a won fight: each human hero's card choices (pick one into the inventory, or skip).
        /// A hero who has chosen is no longer listed; an empty list = choices still being found.</summary>
        public Dictionary<string, List<string>> rewards = new Dictionary<string, List<string>>();
        /// <summary>Gold the last fight or treasure gave each hero (shown with the rewards).</summary>
        public int lastGold;
        /// <summary>In a room: what each human hero can still choose (hero id → option ids).
        /// A hero who is done is no longer listed; the team moves on when nobody is.</summary>
        public Dictionary<string, List<string>> choices = new Dictionary<string, List<string>>();
        /// <summary>At an event: which one (see <see cref="Rooms.Events"/>).</summary>
        public string eventId;
        /// <summary>The room the team is in (status room): campfire · shop · event.</summary>
        public string room;
        /// <summary>The shop's stalls: one shelf of card names per card type (see <see cref="Rooms.Stalls"/>), bought ones
        /// start with <see cref="Rooms.SoldPrefix"/>. A stall missing here is still being stocked.</summary>
        public Dictionary<string, List<string>> shelves = new Dictionary<string, List<string>>();
        /// <summary>Before stalls: one mixed shelf. Only read from old saves (moved into <see cref="shelves"/>).</summary>
        public List<string> shopCards = new List<string>();
        /// <summary>The shop's equipment (item names, bought ones marked like cards).</summary>
        public List<string> shopItems = new List<string>();
        /// <summary>Each card on the stalls: its price in gold (set when stocked, so every hero sees the same).</summary>
        public Dictionary<string, int> prices = new Dictionary<string, int>();
        /// <summary>How the shop is sized and priced for this run (roguelike effects change it). Read <see cref="Shop"/>.</summary>
        public ShopRules shop = new ShopRules();
        [Newtonsoft.Json.JsonIgnore] public ShopRules Shop => shop ?? (shop = new ShopRules());
        /// <summary>Rerolls in this shop (each costs more).</summary>
        public int rerolls;

        public static class Status
        {
            public const string Lobby = "lobby", Map = "map", Fight = "fight", Reward = "reward", Room = "room", Won = "won", Lost = "lost";
        }

        public Hero Hero(string id) => heroes.FirstOrDefault(h => h.id == id);
        [Newtonsoft.Json.JsonIgnore] public Encounter Current => current;
        public Encounter Card(int id) => hand.FirstOrDefault(e => e.id == id);
    }

    /// <summary>One player in the run (a friend, the host, or an AI ally).</summary>
    public sealed class Hero
    {
        /// <summary>Stable id for this player across the run (survives reconnects).</summary>
        public string id;
        public string name;
        public bool ai;
        public int hp = CampaignRules.StartingMaxHp, maxHp = CampaignRules.StartingMaxHp;
        /// <summary>This hero's own gold. Every reward pays every hero in full; each hero spends only their own.</summary>
        public int gold;
        /// <summary>Forge starter deck the run began with ("Adventure - Low Green", ...).</summary>
        public string starterDeck;
        /// <summary>Current deck: one entry per copy (card names).</summary>
        public List<string> deck = new List<string>();
        /// <summary>Equipment the hero wears (one per slot; bags stack).</summary>
        public List<string> items = new List<string>();
        /// <summary>Equipment the hero owns but doesn't wear: bought, found or grabbed; equip it from the deck builder.</summary>
        public List<string> gear = new List<string>();
        /// <summary>The hero's own cards (not in the deck): opened packs land here. One entry per copy.</summary>
        public List<string> cards = new List<string>();
        /// <summary>The hero's unopened booster packs.</summary>
        public List<Pack> packs = new List<Pack>();
        /// <summary>Packs this hero is still owed (the starter packs, given as soon as Forge has made them). Saved, so
        /// a crash before they arrive doesn't lose them.</summary>
        public int packsOwed;

        public bool Dead => hp <= 0;
    }

    /// <summary>A booster pack: its set and its 15 cards, decided when it was found (saved, so a crash can't reroll it).</summary>
    public sealed class Pack
    {
        public string id, set, setName;
        public List<PackCard> cards = new List<PackCard>();
    }

    public sealed class PackCard
    {
        public string name, set, number;
        /// <summary>C, U, R, M (S special, L land).</summary>
        public string rarity;
        public bool foil;
    }

    /// <summary>Counters for the end-of-run screen. Kept by the rules as things happen; never used for decisions.</summary>
    public sealed class RunStats
    {
        public int goldEarned, goldSpent, cardsBought, itemsBought, rerolls;
        public List<FightRecord> fights = new List<FightRecord>();
        public Dictionary<string, HeroStats> heroes = new Dictionary<string, HeroStats>();

        public HeroStats Of(string heroId)
        {
            if (heroId == null) return new HeroStats();
            if (!heroes.TryGetValue(heroId, out var h)) heroes[heroId] = h = new HeroStats();
            return h;
        }
    }

    public sealed class HeroStats
    {
        public int damageTaken, healed, fallen, cardsBought, itemsBought, cardsPicked, votesCast, votesWon;
        public int lowestHp = int.MaxValue;
    }

    /// <summary>One fight: who, where, and each hero's life before and after.</summary>
    public sealed class FightRecord
    {
        public int floor, encounterId;
        public string enemy, kind;
        public bool won;
        public Dictionary<string, int> lifeBefore = new Dictionary<string, int>(), lifeAfter = new Dictionary<string, int>();
    }
}
