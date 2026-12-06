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
        public int version = 1;
        public int seed;
        /// <summary>The run's join code: kept so a resumed run takes the same invite code, and friends their seats.</summary>
        public string joinCode;
        public int act = 1;
        public RunMap map = new RunMap();
        /// <summary>The node the team stands on; -1 = before the first row.</summary>
        public int position = -1;
        public List<Hero> heroes = new List<Hero>();
        public int gold;
        /// <summary>Team card pool: one entry per copy. Heroes build their decks from it (plus their starter deck).</summary>
        public List<string> inventory = new List<string>();
        /// <summary>Items found but not given to a hero yet.</summary>
        public List<string> teamItems = new List<string>();
        /// <summary>lobby (heroes joining, picking decks) · map · fight · reward · room (campfire, shop, event) · won · lost</summary>
        public string status = Status.Lobby;
        /// <summary>Which hero breaks tied votes; moves to the next hero after every vote.</summary>
        public int pathfinder;
        /// <summary>Votes for the next node: hero id → node id. Cleared when the team moves.</summary>
        public Dictionary<string, int> votes = new Dictionary<string, int>();
        /// <summary>After a won fight: each human hero's card choices (pick one into the inventory, or skip).
        /// A hero who has chosen is no longer listed; an empty list = choices still being found.</summary>
        public Dictionary<string, List<string>> rewards = new Dictionary<string, List<string>>();
        /// <summary>Gold the last fight gave (shown with the rewards).</summary>
        public int lastGold;
        /// <summary>In a room: what each human hero can still choose (hero id → option ids).
        /// A hero who is done is no longer listed; the team moves on when nobody is.</summary>
        public Dictionary<string, List<string>> choices = new Dictionary<string, List<string>>();
        /// <summary>At an event: which one (see <see cref="Rooms.Events"/>).</summary>
        public string eventId;
        /// <summary>The room the team is in (status room): campfire · shop · event.</summary>
        public string room;
        /// <summary>The shop's shelf: card names (bought ones start with <see cref="Rooms.SoldPrefix"/>); empty = being stocked.</summary>
        public List<string> shopCards = new List<string>();
        /// <summary>The shop's equipment (item names, bought ones marked like cards).</summary>
        public List<string> shopItems = new List<string>();
        /// <summary>Rerolls in this shop (each costs more).</summary>
        public int rerolls;

        public static class Status
        {
            public const string Lobby = "lobby", Map = "map", Fight = "fight", Reward = "reward", Room = "room", Won = "won", Lost = "lost";
        }

        public Hero Hero(string id) => heroes.FirstOrDefault(h => h.id == id);
        public MapNode Current => map.Node(position);

        /// <summary>The nodes the team can move to next: the first row at the start, else the current node's links.</summary>
        public IEnumerable<MapNode> NextNodes =>
            position < 0 ? map.nodes.Where(n => n.row == 0) : map.nodes.Where(n => Current != null && Current.next.Contains(n.id));
    }

    /// <summary>One player in the run (a friend, the host, or an AI ally).</summary>
    public sealed class Hero
    {
        /// <summary>Stable id for this player across the run (survives reconnects).</summary>
        public string id;
        public string name;
        public bool ai;
        public int hp = CampaignRules.StartingMaxHp, maxHp = CampaignRules.StartingMaxHp;
        /// <summary>Forge starter deck the run began with ("Adventure - Low Green", ...).</summary>
        public string starterDeck;
        /// <summary>Current deck: one entry per copy (card names).</summary>
        public List<string> deck = new List<string>();
        public List<string> items = new List<string>();

        public bool Dead => hp <= 0;
    }

    /// <summary>The branching path of one act. Rows go from 0 (start) up to the boss.</summary>
    public sealed class RunMap
    {
        public List<MapNode> nodes = new List<MapNode>();
        public int rows;

        public MapNode Node(int id) => id < 0 ? null : nodes.FirstOrDefault(n => n.id == id);
    }

    public sealed class MapNode
    {
        public int id, row, col;
        /// <summary>battle · elite · boss · treasure · campfire · shop · event</summary>
        public string kind;
        /// <summary>Nodes in the next row reachable from here.</summary>
        public List<int> next = new List<int>();
        /// <summary>Fights: the enemy (a name from content/campaign/enemies.json).</summary>
        public string enemy;
        public bool visited;

        public static class Kinds
        {
            public const string Battle = "battle", Elite = "elite", Boss = "boss", Treasure = "treasure",
                Campfire = "campfire", Shop = "shop", Event = "event";
        }

        public bool IsFight => kind == Kinds.Battle || kind == Kinds.Elite || kind == Kinds.Boss;
    }
}
