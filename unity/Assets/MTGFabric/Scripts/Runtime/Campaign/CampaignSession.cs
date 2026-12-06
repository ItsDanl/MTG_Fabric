using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;

namespace MTGFabric.Campaign
{
    /// <summary>
    /// What the campaign screens use, the same for the host and for a friend: the run as everyone sees it, which hero
    /// is "me", and the choices I can make. The host applies them; a friend sends them to the host.
    /// </summary>
    public interface ICampaignSession : IDisposable
    {
        RunState Run { get; }
        string MyHeroId { get; }
        bool IsHost { get; }
        /// <summary>Connection trouble for a friend ("Reconnecting..."), else null.</summary>
        string Problem { get; }
        event Action Changed;
        void Pump();
        void ChooseStarter(string starter);
        void Vote(int nodeId);
        /// <summary>Lobby: a new name for my hero (the host may also rename AI allies).</summary>
        void Rename(string heroId, string name);
        /// <summary>After a won fight: take one offered card into the team inventory (null = skip).</summary>
        void PickReward(string card);
    }

    /// <summary>
    /// The host's side: owns the run (the authority between fights), listens for friends on the lobby port, applies
    /// every choice through <see cref="CampaignRules"/>, saves, and sends the whole run to everyone after each change.
    ///
    /// Lobby messages (JSON lines):
    ///   friend → host: hello {name, code, heroId?} · starter {deck} · name {name} · vote {node} · pick {card?}
    ///   host → friend: welcome {heroId} · run {run} · fight {port, code} · error {message}
    /// </summary>
    public sealed class CampaignHost : ICampaignSession
    {
        public RunState Run { get; private set; }
        public string MyHeroId { get; }
        public bool IsHost => true;
        public string Problem => null;
        public event Action Changed;

        readonly string joinCode, savePath, contentRoot;
        readonly LobbyListener listener;
        readonly List<LineLink> pending = new List<LineLink>();        // connected, no hello yet
        readonly Dictionary<string, LineLink> links = new Dictionary<string, LineLink>(); // hero id → link

        public CampaignHost(int port, string joinCode, string hostName, string contentRoot, string savePath, RunState resume = null)
        {
            this.joinCode = joinCode;
            this.savePath = savePath;
            this.contentRoot = contentRoot;
            Run = resume ?? new RunState { seed = Environment.TickCount };
            MyHeroId = Run.heroes.FirstOrDefault(h => !h.ai)?.id ?? NewHero(hostName).id;
            listener = new LobbyListener(port);
        }

        Hero NewHero(string name, bool ai = false)
        {
            var h = new Hero { id = Guid.NewGuid().ToString("N").Substring(0, 10), name = name, ai = ai };
            Run.heroes.Add(h);
            return h;
        }

        public void Pump()
        {
            bool changed = false;
            while (listener.NewLinks.TryDequeue(out var link)) pending.Add(link);
            foreach (var link in pending.ToList())
            {
                if (!link.Open) { pending.Remove(link); continue; }
                while (link.Incoming.TryDequeue(out string line))
                {
                    var m = Parse(line);
                    if ((string)m?["type"] != "hello") continue;
                    pending.Remove(link);
                    changed |= Hello(link, m);
                    break;
                }
            }
            foreach (var kv in links.ToList())
            {
                while (kv.Value.Incoming.TryDequeue(out string line))
                {
                    var m = Parse(line);
                    if (m == null) continue;
                    switch ((string)m["type"])
                    {
                        case "starter": changed |= SetStarter(kv.Key, (string)m["deck"]); break;
                        case "name": changed |= SetName(kv.Key, (string)m["name"]); break;
                        case "pick": changed |= CampaignRules.PickReward(Run, kv.Key, (string)m["card"]); break;
                        case "vote": changed |= CastVote(kv.Key, (int)m["node"]); break;
                    }
                }
            }
            if (changed) Publish();
        }

        /// <summary>A friend says hello: a new hero in the lobby, or a returning one (same hero id) at any time.</summary>
        bool Hello(LineLink link, JObject m)
        {
            if (!string.Equals((string)m["code"], joinCode, StringComparison.OrdinalIgnoreCase))
            {
                Error(link, "Wrong invite code.");
                link.Dispose();
                return false;
            }
            string id = (string)m["heroId"];
            var hero = id != null ? Run.Hero(id) : null;
            if (hero == null)
            {
                if (Run.status != RunState.Status.Lobby) { Error(link, "This run has already started."); link.Dispose(); return false; }
                if (Run.heroes.Count(h => !h.ai) >= 4) { Error(link, "The team is full (4 heroes)."); link.Dispose(); return false; }
                string name = ((string)m["name"] ?? "").Trim();
                hero = NewHero(name.Length > 0 ? name : "Hero " + (Run.heroes.Count + 1));
            }
            if (links.TryGetValue(hero.id, out var old)) old.Dispose(); // a rejoin replaces the old connection
            links[hero.id] = link;
            link.Send(new JObject { ["type"] = "welcome", ["heroId"] = hero.id }.ToString(Newtonsoft.Json.Formatting.None));
            return true;
        }

        static void Error(LineLink link, string message) =>
            link.Send(new JObject { ["type"] = "error", ["message"] = message }.ToString(Newtonsoft.Json.Formatting.None));

        static JObject Parse(string line)
        {
            try { return JObject.Parse(line); } catch { return null; }
        }

        bool SetStarter(string heroId, string starter)
        {
            var h = Run.Hero(heroId);
            if (Run.status != RunState.Status.Lobby || h == null || !DeckFile.Starters(contentRoot).ContainsKey(starter)) return false;
            h.starterDeck = starter;
            return true;
        }

        public const int MaxNameLength = 20;

        bool SetName(string heroId, string name)
        {
            var h = Run.Hero(heroId);
            name = (name ?? "").Trim();
            if (name.Length > MaxNameLength) name = name.Substring(0, MaxNameLength);
            if (h == null || name.Length == 0 || name == h.name) return false;
            h.name = name;
            return true;
        }

        bool CastVote(string heroId, int node)
        {
            if (!CampaignRules.Vote(Run, heroId, node)) return false;
            int? pick = CampaignRules.VoteResult(Run);
            if (pick.HasValue) CampaignRules.MoveTo(Run, pick.Value);
            return true;
        }

        // ---- The host's own choices ----

        public void ChooseStarter(string starter) { if (SetStarter(MyHeroId, starter)) Publish(); }
        public void Vote(int nodeId) { if (CastVote(MyHeroId, nodeId)) Publish(); }

        /// <summary>The host renames their own hero or an AI ally (friends rename themselves).</summary>
        public void Rename(string heroId, string name)
        {
            var h = Run.Hero(heroId);
            if (h == null || (heroId != MyHeroId && !h.ai)) return;
            if (SetName(heroId, name)) Publish();
        }

        /// <summary>Lobby: add or remove an AI ally (they fill empty hero seats; default none).</summary>
        public void SetAllies(int count)
        {
            if (Run.status != RunState.Status.Lobby) return;
            var starters = DeckFile.Starters(contentRoot).Keys.OrderBy(k => k).ToList();
            var rng = new Random(Run.seed);
            while (Run.heroes.Count(h => h.ai) < count && Run.heroes.Count < 4)
                NewHero("Ally " + (Run.heroes.Count(h => h.ai) + 1), true).starterDeck = starters.Count > 0 ? starters[rng.Next(starters.Count)] : null;
            while (Run.heroes.Count(h => h.ai) > count) Run.heroes.Remove(Run.heroes.Last(h => h.ai));
            Publish();
        }

        /// <summary>Who still has to pick a starter deck (the run can't start until everyone has one).</summary>
        public IEnumerable<Hero> Unready => Run.heroes.Where(h => string.IsNullOrEmpty(h.starterDeck));

        /// <summary>Lobby → map: the act's map is made and every hero's deck is their starter deck.</summary>
        public bool StartRun()
        {
            if (Run.status != RunState.Status.Lobby || Unready.Any()) return false;
            var starters = DeckFile.Starters(contentRoot);
            foreach (var h in Run.heroes) h.deck = DeckFile.ReadMain(starters[h.starterDeck]);
            Run.map = MapGenerator.Generate(Run.seed);
            Enemies.Assign(Run.map, Enemies.Load(contentRoot), Run.seed);
            Run.status = RunState.Status.Map;
            Publish();
            return true;
        }

        /// <summary>Saves, sends the run to every friend, and tells this game's screens.</summary>
        void Publish()
        {
            if (savePath != null) RunStore.Save(Run, savePath);
            string msg = new JObject { ["type"] = "run", ["run"] = JObject.Parse(RunStore.ToJson(Run)) }.ToString(Newtonsoft.Json.Formatting.None);
            foreach (var link in links.Values) link.Send(msg);
            Changed?.Invoke();
        }

        /// <summary>Tells every friend's game to join the fight the host just started.</summary>
        public void AnnounceFight(int port, string code)
        {
            string msg = new JObject { ["type"] = "fight", ["port"] = port, ["code"] = code, ["node"] = Run.position }
                .ToString(Newtonsoft.Json.Formatting.None);
            foreach (var link in links.Values) link.Send(msg);
        }

        /// <summary>The fight ended: HP carried over (or the run is lost), then everyone sees the result.</summary>
        public void FightOver(bool won, IDictionary<string, int> finalLife)
        {
            if (Run.status != RunState.Status.Fight) return;
            var node = Run.Current;
            CampaignRules.ApplyFightResult(Run, won, finalLife);
            if (Run.status == RunState.Status.Reward) OfferRewards(node);
            Publish();
        }

        /// <summary>
        /// Finds card choices (set by the app: a Scryfall search). Gets a query and calls back with card names.
        /// </summary>
        public Action<string, Action<List<string>>> FindCards;

        /// <summary>
        /// Rewards for a won fight: gold for the team, and three Standard cards for each human hero in their deck's
        /// colours (rare or mythic from elites and bosses). AI allies don't pick.
        /// </summary>
        void OfferRewards(MapNode node)
        {
            var rng = new Random(Run.seed ^ (node?.id ?? 0) * 7919);
            Run.lastGold = CampaignRules.GoldFor(node?.kind, rng);
            Run.gold += Run.lastGold;
            Run.rewards.Clear();
            bool rare = node != null && (node.kind == MapNode.Kinds.Elite || node.kind == MapNode.Kinds.Boss);
            foreach (var h in Run.heroes.Where(x => !x.ai))
            {
                string heroId = h.id;
                Run.rewards[heroId] = new List<string>(); // being found
                string colours = StarterColours(h.starterDeck);
                string query = "f:standard -t:basic id<=" + (colours.Length > 0 ? colours.ToLowerInvariant() : "c") +
                               (rare ? " (r:rare or r:mythic)" : " (r:common or r:uncommon)");
                if (FindCards == null) { Run.rewards.Remove(heroId); continue; }
                FindCards(query, found =>
                {
                    if (!Run.rewards.TryGetValue(heroId, out var list) || list.Count > 0) return;
                    list.AddRange(found.Distinct().OrderBy(_ => rng.Next()).Take(3));
                    if (list.Count == 0) Run.rewards.Remove(heroId); // nothing found: nothing to pick
                    if (Run.rewards.Count == 0) Run.status = RunState.Status.Map;
                    Publish();
                });
            }
            if (Run.rewards.Count == 0) Run.status = RunState.Status.Map;
        }

        /// <summary>"Adventure - Low Golgari" → "BG" (the starter's colours).</summary>
        public static string StarterColours(string starter)
        {
            switch (DeckFile.ShortName(starter))
            {
                case "White": return "W"; case "Blue": return "U"; case "Black": return "B"; case "Red": return "R"; case "Green": return "G";
                case "Azorius": return "WU"; case "Dimir": return "UB"; case "Rakdos": return "BR"; case "Gruul": return "RG"; case "Selesnya": return "GW";
                case "Orzhov": return "WB"; case "Izzet": return "UR"; case "Golgari": return "BG"; case "Boros": return "RW"; case "Simic": return "GU";
                default: return "";
            }
        }

        public void PickReward(string card) { if (CampaignRules.PickReward(Run, MyHeroId, card)) Publish(); }

        /// <summary>Which friends are connected right now (for the lobby screen).</summary>
        public bool IsConnected(string heroId) => heroId == MyHeroId || (links.TryGetValue(heroId, out var l) && l.Open);

        public void Dispose()
        {
            listener.Dispose();
            foreach (var l in links.Values) l.Dispose();
            foreach (var l in pending) l.Dispose();
        }
    }

    /// <summary>
    /// A friend's side: connects with the invite code, keeps the hero id (to rejoin the same seat after a drop or a
    /// restart), shows the run the host sends, and sends choices to the host.
    /// </summary>
    public sealed class CampaignClient : ICampaignSession
    {
        public RunState Run { get; private set; } = new RunState();
        public string MyHeroId { get; private set; }
        public bool IsHost => false;
        public string Problem { get; private set; } = "Connecting...";
        public event Action Changed;
        /// <summary>The host started a fight: join it (port, join code).</summary>
        public event Action<int, string> FightCall;
        /// <summary>The host's address that answered (the fight is on the same computer).</summary>
        public string HostAddress => link?.Remote?.Split(':')[0];

        readonly string hosts, code, name;
        readonly int port;
        readonly System.Collections.Concurrent.ConcurrentQueue<LineLink> connected = new System.Collections.Concurrent.ConcurrentQueue<LineLink>();
        LineLink link;
        bool connecting;
        float retryAt;
        bool refused;

        /// <param name="heroId">The hero id from an earlier join of this run, to take the same seat again.</param>
        public CampaignClient(string hosts, int port, string code, string name, string heroId)
        {
            this.hosts = hosts;
            this.port = port;
            this.code = code;
            this.name = name;
            MyHeroId = heroId;
            Connect();
        }

        void Connect()
        {
            connecting = true;
            LineLink.ConnectAsync(hosts, port, l => connected.Enqueue(l)); // null = nobody answered
        }

        public void Pump()
        {
            float now = UnityEngine.Time.unscaledTime;
            while (connected.TryDequeue(out var l))
            {
                connecting = false;
                if (l == null || !l.Open) { Problem = "Can't reach the host. Retrying..."; retryAt = now + 3; Changed?.Invoke(); continue; }
                link = l;
                Problem = null;
                var hello = new JObject { ["type"] = "hello", ["name"] = name, ["code"] = code };
                if (MyHeroId != null) hello["heroId"] = MyHeroId;
                link.Send(hello.ToString(Newtonsoft.Json.Formatting.None));
                Changed?.Invoke();
            }
            if (link != null)
            {
                while (link.Incoming.TryDequeue(out string line))
                {
                    JObject m;
                    try { m = JObject.Parse(line); } catch { continue; }
                    switch ((string)m["type"])
                    {
                        case "welcome": MyHeroId = (string)m["heroId"]; break;
                        case "run": Run = m["run"].ToObject<RunState>(); break;
                        case "error": Problem = (string)m["message"]; refused = true; break;
                        case "fight": FightCall?.Invoke((int)m["port"], (string)m["code"]); break;
                    }
                    Changed?.Invoke();
                }
                if (!link.Open && !refused)
                {
                    link = null;
                    Problem = "Lost the host. Reconnecting...";
                    retryAt = now + 2;
                    Changed?.Invoke();
                }
            }
            if (link == null && !connecting && !refused && now >= retryAt) Connect();
        }

        void Send(JObject m) => link?.Send(m.ToString(Newtonsoft.Json.Formatting.None));

        public void ChooseStarter(string starter) => Send(new JObject { ["type"] = "starter", ["deck"] = starter });
        public void Vote(int nodeId) => Send(new JObject { ["type"] = "vote", ["node"] = nodeId });

        public void Rename(string heroId, string name)
        {
            if (heroId == MyHeroId) Send(new JObject { ["type"] = "name", ["name"] = name });
        }

        public void PickReward(string card) => Send(new JObject { ["type"] = "pick", ["card"] = card });

        public void Dispose() => link?.Dispose();
    }
}
