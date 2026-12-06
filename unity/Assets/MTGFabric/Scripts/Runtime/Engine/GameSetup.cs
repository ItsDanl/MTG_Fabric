using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;

namespace MTGFabric.Engine
{
    /// <summary>
    /// The game to start, written to a JSON file for the server (<c>--config</c>; same shape as GameSetup.java).
    /// Factory methods build the supported modes.
    /// </summary>
    public sealed class GameSetup
    {
        public string mode = "Commander";
        public string turns = "normal";     // normal | shared (Two-Headed Giant) | coop (shared turns, individual life)
        public List<Seat> seats = new List<Seat>();
        /// <summary>Test table: developer tools on in the server (never for online games).</summary>
        public bool dev;
        /// <summary>Test table: a board file (Forge game-state text) put in place once the hands are kept.</summary>
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)] public string board;

        public sealed class Seat
        {
            public string deck;
            public bool human;
            public int team;
            [JsonProperty(NullValueHandling = NullValueHandling.Ignore)] public int? life;
            [JsonProperty(NullValueHandling = NullValueHandling.Ignore)] public string name;
            public List<string> emblems = new List<string>();
            /// <summary>Campaign equipment: cards or tokens in play at the start of the game.</summary>
            public List<string> battlefield = new List<string>();
            /// <summary>Campaign: the hero id whose game takes this seat.</summary>
            [JsonProperty(NullValueHandling = NullValueHandling.Ignore)] public string claim;
        }

        /// <summary>Hosting on a given port (Campaign fights: the lobby port + 1). 0 = the usual way.</summary>
        [JsonIgnore] public int HostPort;
        /// <summary>Campaign: the host's own hero id (its game claims that seat).</summary>
        [JsonIgnore] public string HostClaim;
        /// <summary>Campaign: the join code friends use for this fight.</summary>
        [JsonIgnore] public string JoinCode;

        /// <summary>Overlord difficulty → boss emblems (content/custom_cards). Proposal; the final sets are a design choice.</summary>
        public static readonly Dictionary<string, string[]> OverlordDifficulties = new Dictionary<string, string[]>
        {
            ["Normal"] = new string[0],
            ["Hard"] = new[] { "Boss Emblem - War Drums", "Boss Emblem - Spirit Ward" },
            ["Brutal"] = new[] { "Boss Emblem - War Drums", "Boss Emblem - Spirit Ward", "Boss Emblem - Blood Harvest", "Boss Emblem - Unbreakable" },
        };

        /// <summary>Free-for-all Commander: your deck first, then the AI opponents.</summary>
        public static GameSetup Commander(string myDeck, IEnumerable<string> aiDecks, int friends = 0)
        {
            var s = new GameSetup();
            s.seats.Add(new Seat { deck = myDeck, human = true });
            for (int i = 0; i < friends; i++) s.seats.Add(new Seat { human = true }); // deck comes with their join
            s.seats.AddRange(aiDecks.Select(d => new Seat { deck = d }));
            return s;
        }

        public int Friends => seats.Count(x => x.human && x.deck == null);

        /// <summary>
        /// Eldrazi Overlord: you and AI allies (one team, shared turns, individual life) against one AI boss
        /// with about 30 life per hero and difficulty emblems.
        /// </summary>
        public static GameSetup Overlord(string myDeck, IEnumerable<string> allyDecks, string bossDeck, string difficulty, int friends = 0)
        {
            var s = new GameSetup { mode = "Overlord", turns = "coop" };
            s.seats.Add(new Seat { deck = myDeck, human = true, team = 1 });
            for (int i = 0; i < friends; i++) s.seats.Add(new Seat { human = true, team = 1 });
            s.seats.AddRange(allyDecks.Select((d, i) => new Seat { deck = d, team = 1, name = "Ally " + (i + 1) }));
            int heroes = s.seats.Count;
            s.seats.Add(new Seat
            {
                deck = bossDeck, team = 2, life = 30 * heroes, name = "Eldrazi Overlord",
                emblems = OverlordDifficulties.TryGetValue(difficulty, out var e) ? e.ToList() : new List<string>(),
            });
            return s;
        }

        /// <summary>
        /// Test table: you and one AI, developer tools on, optionally starting from a saved board
        /// (<c>content/devtests/*.txt</c>). The AI's deck only matters when the board doesn't replace its cards.
        /// </summary>
        public static GameSetup TestTable(string myDeck, string aiDeck, string boardFile)
        {
            var s = Commander(myDeck, new[] { aiDeck });
            s.dev = true;
            s.board = boardFile;
            s.seats[1].name = "Test opponent";
            return s;
        }

        public IEnumerable<string> DeckFiles => seats.Where(x => x.deck != null).Select(x => x.deck);

        public string Save(string folder)
        {
            Directory.CreateDirectory(folder);
            string path = Path.Combine(folder, "game.json");
            File.WriteAllText(path, JsonConvert.SerializeObject(this, Formatting.Indented));
            return path;
        }
    }
}
