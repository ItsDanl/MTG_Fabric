using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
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
        /// <summary>At a campfire, shop or event: pick one of my options (see <see cref="Rooms"/>).</summary>
        void Choose(string option);
        /// <summary>At the shop: buy a card off the shelf (into the team inventory).</summary>
        void Buy(string card);
        /// <summary>At the shop: buy a piece of equipment for my hero.</summary>
        void BuyItem(string item);
        /// <summary>Deck building: move a card between my deck and my own cards (or straight from the shared cards).</summary>
        void MoveCard(string card, bool toDeck);
        /// <summary>Put a card, unopened pack (by id) or worn item of mine into the shared inventory (see <see cref="CampaignRules.Kinds"/>).</summary>
        void Share(string kind, string what);
        /// <summary>Take a card, pack or item from the shared inventory.</summary>
        void Grab(string kind, string what);
        /// <summary>Open one of my booster packs (its cards go to my own cards).</summary>
        void OpenPack(string packId);
        /// <summary>Put on a piece of my gear (what I wore in that slot goes back to my gear).</summary>
        void Equip(string item);
        /// <summary>Take off an item I wear (into my gear).</summary>
        void Unequip(string item);
    }

    public sealed class CampaignSlotInUseException : IOException
    {
        internal CampaignSlotInUseException(Exception error) : base("The adventure writer lock could not be obtained.", error) { }
    }

    /// <summary>
    /// The host's side: owns the run (the authority between fights), listens for friends on the lobby port, applies
    /// every choice through <see cref="CampaignRules"/>, saves, and sends the whole run to everyone after each change.
    ///
    /// Lobby messages (JSON lines):
    ///   friend → host: hello {name, code, heroId?} · starter {deck} · name {name} · vote {node} · pick {card?}
    ///                  choose {option} · buy {card} · buyitem {item} · card {card, toDeck}
    ///                  share {kind, what} · grab {kind, what} · open {pack}
    ///   host → friend: welcome {heroId} · run {run} · fight {port, code} · error {message}
    /// </summary>
    public sealed class CampaignHost : ICampaignSession
    {
        public RunState Run { get; private set; }
        public string MyHeroId { get; }
        public bool IsHost => true;
        public string Problem { get; private set; }
        bool CanAdvance => !disposed && Problem == null;
        public event Action Changed;

        readonly string joinCode, savePath, contentRoot, catalogRoot;
        readonly LobbyListener listener;
        FileStream saveLease;
        byte[] lastGeneration;
        bool disposed;
        readonly Dictionary<string, LineLink> pendingWelcomes = new Dictionary<string, LineLink>();
        readonly List<LineLink> pending = new List<LineLink>();        // connected, no hello yet
        readonly Dictionary<string, LineLink> links = new Dictionary<string, LineLink>(); // hero id → link

        CampaignHost(int port, string joinCode, string hostName, string contentRoot, string savePath, string catalogRoot,
            RunState resume, string difficulty, IPAddress bindAddress)
        {
            this.joinCode = joinCode;
            this.savePath = savePath;
            this.contentRoot = contentRoot;
            this.catalogRoot = catalogRoot;
            Run = resume ?? new RunState { seed = Environment.TickCount, difficulty = difficulty };
            MyHeroId = Run.heroes.FirstOrDefault(h => !h.ai)?.id ?? NewHero(hostName).id;
            listener = new LobbyListener(port, bindAddress);
        }

        /// <summary>
        /// Open exactly the selected checkpoint, or publish a separate new lobby. Own the slot before either
        /// operation, so no other cooperating app instance can host it at the same time.
        /// </summary>
        public static CampaignHost OpenSlot(int port, string campaignDirectory, RunCheckpoint selected,
            string newJoinCode, string hostName, string contentRoot, string difficulty = "Medium", IPAddress bindAddress = null)
        {
            string root = Path.GetFullPath(campaignDirectory);
            string path;
            if (selected == null)
            {
                EnsurePlainDirectory(root);
                string folder = Path.Combine(root, RunCatalog.SlotsFolder);
                EnsurePlainDirectory(folder);
                path = Path.Combine(folder, Guid.NewGuid().ToString("N") + ".json");
            }
            else if (!RunCatalog.TryResolveResumablePath(root, selected, out path))
                throw ResumeChanged();

            FileStream lease = AcquireSlotLease(path);
            CampaignHost host = null;
            try
            {
                RunState saved = null;
                if (selected != null && (!RunCatalog.TryReadResumable(root, selected, out saved, out string confirmedPath)
                    || !string.Equals(confirmedPath, path, StringComparison.Ordinal))) throw ResumeChanged();

                string code = string.IsNullOrEmpty(saved?.joinCode) ? newJoinCode : saved.joinCode;
                host = new CampaignHost(port, code, hostName, contentRoot, path, root, saved, difficulty, bindAddress);
                host.saveLease = lease;
                lease = null; // ownership moved to the host
                host.Run.joinCode = code;
                host.lastGeneration = selected == null
                    ? RunStore.CreateCheckpoint(host.Run, path)
                    : (byte[])selected.Fingerprint.Clone();
                return host;
            }
            catch
            {
                host?.Dispose();
                throw;
            }
            finally { lease?.Dispose(); }
        }

        static InvalidDataException ResumeChanged() =>
            new InvalidDataException("That adventure changed or can no longer be resumed. Refresh the library and choose a save.");

        static FileStream AcquireSlotLease(string path)
        {
            // Retain the empty marker after releasing the OS handle. Removing it can create a second independent
            // lock inode while another process has just opened the first. It is not a checkpoint or player data.
            string marker = path + ".host.lock";
            CheckPlainDirectory(Path.GetDirectoryName(path));
            try
            {
                try
                {
                    if ((File.GetAttributes(marker) & (FileAttributes.ReparsePoint | FileAttributes.Directory)) != 0)
                        throw new IOException("The adventure writer lock is not a regular file.");
                }
                catch (FileNotFoundException) { } // first host creates the marker
                return new FileStream(marker, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
            }
            catch (Exception error) when (error is IOException || error is UnauthorizedAccessException)
            {
                throw new CampaignSlotInUseException(error);
            }
        }

        static void EnsurePlainDirectory(string path)
        {
            try { CheckPlainDirectory(path); return; }
            catch (FileNotFoundException) { }
            catch (DirectoryNotFoundException) { }
            Directory.CreateDirectory(path);
            CheckPlainDirectory(path);
        }

        static void CheckPlainDirectory(string path)
        {
            var attrs = File.GetAttributes(path);
            if ((attrs & FileAttributes.Directory) == 0 || (attrs & FileAttributes.ReparsePoint) != 0)
                throw new IOException("The adventure save directory is unavailable.");
        }

        static void CheckExistingCheckpoint(string path)
        {
            CheckPlainDirectory(Path.GetDirectoryName(path));
            var attrs = File.GetAttributes(path);
            if ((attrs & (FileAttributes.ReparsePoint | FileAttributes.Directory)) != 0)
                throw new IOException("The active adventure checkpoint is no longer a regular save file.");
        }

        Hero NewHero(string name, bool ai = false)
        {
            int hp = CampaignRules.StartingHp(Run.difficulty);
            var h = new Hero { id = Guid.NewGuid().ToString("N").Substring(0, 10), name = name, ai = ai, hp = hp, maxHp = hp };
            Run.heroes.Add(h);
            return h;
        }

        public void Pump()
        {
            if (!CanAdvance) return;
            PrepPacks();
            if (!CanAdvance) return;
            // A new floor, or a run saved before encounter cards: deal (Publish does).
            bool changed = Run.status == RunState.Status.Map && Run.hand.Count == 0 && Run.heroes.Count > 0;
            RefillOffers();
            if (!CanAdvance) return;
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
                if (pendingWelcomes.ContainsKey(kv.Key)) continue; // a durable checkpoint will switch this connection
                // An earlier command may have published synchronously and replaced a link in this snapshot.
                while (CanAdvance && links.TryGetValue(kv.Key, out var active) && ReferenceEquals(active, kv.Value)
                    && kv.Value.Incoming.TryDequeue(out string line))
                {
                    var m = Parse(line);
                    if (m == null) continue;
                    switch ((string)m["type"])
                    {
                        case "starter": changed |= SetStarter(kv.Key, (string)m["deck"]); break;
                        case "name": changed |= SetName(kv.Key, (string)m["name"]); break;
                        case "pick": changed |= CampaignRules.PickReward(Run, kv.Key, (string)m["card"]); break;
                        case "vote": changed |= CastVote(kv.Key, (int)m["node"]); break;
                        case "choose": changed |= Choose(kv.Key, (string)m["option"]); break;
                        case "buy": changed |= Rooms.Buy(Run, kv.Key, (string)m["card"]); break;
                        case "card": changed |= MoveCard(kv.Key, (string)m["card"], (bool?)m["toDeck"] ?? false); break;
                        case "buyitem": changed |= Rooms.BuyItem(Run, kv.Key, Items.Find(contentRoot, (string)m["item"]), contentRoot); break;
                        case "share": changed |= CampaignRules.Share(Run, kv.Key, (string)m["kind"], (string)m["what"], contentRoot); break;
                        case "grab": changed |= CampaignRules.Grab(Run, kv.Key, (string)m["kind"], (string)m["what"], contentRoot); break;
                        case "open": changed |= CampaignRules.OpenPack(Run, kv.Key, (string)m["pack"]); break;
                        case "equip": changed |= CampaignRules.Equip(Run, kv.Key, (string)m["item"], contentRoot); break;
                        case "unequip": changed |= CampaignRules.Unequip(Run, kv.Key, (string)m["item"], contentRoot); break;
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
                link.CloseAfterSending(ErrorLine("Wrong invite code."));
                return false;
            }
            string id = (string)m["heroId"];
            var hero = id != null ? Run.Hero(id) : null;
            if (hero == null)
            {
                if (Run.status != RunState.Status.Lobby) { link.CloseAfterSending(ErrorLine("This run has already started.")); return false; }
                if (Run.heroes.Count(h => !h.ai) >= 4) { link.CloseAfterSending(ErrorLine("The team is full (4 heroes).")); return false; }
                string name = ((string)m["name"] ?? "").Trim();
                hero = NewHero(name.Length > 0 ? name : "Hero " + (Run.heroes.Count + 1));
            }
            // A new identity is not safe for the client to remember until it exists in the checkpoint. Do not
            // accept commands from this connection or displace a previous one before that write succeeds.
            if (pendingWelcomes.TryGetValue(hero.id, out var pendingRejoin)) pendingRejoin.Dispose();
            pendingWelcomes[hero.id] = link;
            return true;
        }

        void WelcomeSavedGuests()
        {
            foreach (var pair in pendingWelcomes)
            {
                if (!pair.Value.Open) continue;
                if (links.TryGetValue(pair.Key, out var old)) old.Dispose();
                links[pair.Key] = pair.Value;
                pair.Value.Send(new JObject { ["type"] = "welcome", ["heroId"] = pair.Key }.ToString(Newtonsoft.Json.Formatting.None));
            }
            pendingWelcomes.Clear();
        }

        static string ErrorLine(string message) =>
            new JObject { ["type"] = "error", ["message"] = message }.ToString(Newtonsoft.Json.Formatting.None);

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

        bool CastVote(string heroId, int card)
        {
            if (!CampaignRules.Vote(Run, heroId, card)) return false;
            int? pick = CampaignRules.VoteResult(Run);
            if (pick.HasValue)
            {
                CampaignRules.MoveTo(Run, pick.Value);
                if (Run.Current?.kind == Encounter.Kinds.Mystery)
                {
                    EncounterDeck.Reveal(Run, Run.Current, Enemies.Load(contentRoot), contentRoot);
                    if (Run.Current.IsFight) Run.status = RunState.Status.Fight; // an ambush
                }
                EnterNode();
            }
            return true;
        }

        /// <summary>The team is choosing and has no cards yet (a new floor, a new run, an old save): deal them.</summary>
        void EnsureHand()
        {
            if (Run.status != RunState.Status.Map || Run.hand.Count > 0 || Run.heroes.Count == 0) return;
            EncounterDeck.Deal(Run, Enemies.Load(contentRoot), contentRoot);
        }

        readonly Random rng = new Random();

        /// <summary>
        /// The team took a card that isn't a fight. Treasure: gold (each hero gets it all) and a rare card each (the reward screen).
        /// Campfire, shop, event: every hero's choices (<see cref="Rooms"/>); the shop also gets cards for sale.
        /// </summary>
        void EnterNode()
        {
            var node = Run.Current;
            if (node == null || node.IsFight) return;
            if (node.kind == Encounter.Kinds.Treasure)
            {
                Run.status = RunState.Status.Reward;
                var (lo, hi) = Balance.TreasureGold(CampaignRules.IsSolo(Run));
                CampaignRules.PayEveryone(Run, lo + rng.Next(hi - lo + 1)); // each hero gets it all
                Run.rewards.Clear();
                OfferCards();
                return;
            }
            Rooms.Enter(Run, rng);
            if (Rooms.IsShop(Run)) StockShop();
        }

        bool Choose(string heroId, string option)
        {
            if (!Rooms.Choose(Run, heroId, option, rng, Items.Load(contentRoot), contentRoot)) return false;
            if (option == "reroll") StockShop();
            return true;
        }

        /// <summary>
        /// Fills the shop's empty shelves: equipment at once, and <see cref="ShopRules.cardsPerStall"/> Standard cards in any
        /// colour from a Scryfall search (more rares after elites). Cards arrive a moment later.
        /// </summary>
        void StockShop()
        {
            if (!Rooms.IsShop(Run)) return;
            if (Run.shopItems.Count == 0) Rooms.StockItems(Run, Items.Load(contentRoot), rng);
            Run.shopCards.Clear(); // an old save's single shelf: the stalls replace it
            if (FindCards == null) return;
            bool elite = Run.Current?.kind == Encounter.Kinds.Elite;
            int position = Run.position, rerolls = Run.rerolls;
            foreach (var (key, filter) in Rooms.Stalls)
            {
                string ask = key + "|" + position + "|" + rerolls; // one search per stall per visit (and per reroll)
                if (Run.shelves.ContainsKey(key) || !stocking.Add(ask)) continue;
                string query = "f:standard -t:basic " + filter + (elite ? " (r:uncommon or r:rare or r:mythic)" : "");
                FindCards(query, found =>
                {
                    // Too late (the team moved on, or rerolled again): ignore.
                    if (!CanAdvance || !Rooms.IsShop(Run) || Run.position != position || Run.rerolls != rerolls || Run.shelves.ContainsKey(key)) return;
                    Rooms.Stock(Run, key, found, rng);
                    Publish();
                });
            }
        }

        /// <summary>Stall searches already asked for (stall | position | reroll).</summary>
        readonly HashSet<string> stocking = new HashSet<string>();

        // ---- The host's own choices ----

        public void ChooseStarter(string starter) { if (CanAdvance && SetStarter(MyHeroId, starter)) Publish(); }
        public void Vote(int nodeId) { if (CanAdvance && CastVote(MyHeroId, nodeId)) Publish(); }

        /// <summary>The host renames their own hero or an AI ally (friends rename themselves).</summary>
        public void Rename(string heroId, string name)
        {
            if (!CanAdvance) return;
            var h = Run.Hero(heroId);
            if (h == null || (heroId != MyHeroId && !h.ai)) return;
            if (SetName(heroId, name)) Publish();
        }

        /// <summary>Lobby: add or remove an AI ally (they fill empty hero seats; default none).</summary>
        public void SetAllies(int count)
        {
            if (!CanAdvance || Run.status != RunState.Status.Lobby) return;
            var starters = DeckFile.Starters(contentRoot).Keys.OrderBy(k => k).ToList();
            var rng = new Random(Run.seed);
            while (Run.heroes.Count(h => h.ai) < count && Run.heroes.Count < 4)
                NewHero("Ally " + (Run.heroes.Count(h => h.ai) + 1), true).starterDeck = starters.Count > 0 ? starters[rng.Next(starters.Count)] : null;
            while (Run.heroes.Count(h => h.ai) > count) Run.heroes.Remove(Run.heroes.Last(h => h.ai));
            Publish();
        }

        /// <summary>Who still has to pick a starter deck (the run can't start until everyone has one).</summary>
        public IEnumerable<Hero> Unready => Run.heroes.Where(h => string.IsNullOrEmpty(h.starterDeck));

        /// <summary>Lobby → the first vote: every hero's deck is their starter deck, and the first hand is dealt.</summary>
        public bool StartRun()
        {
            if (!CanAdvance || Run.status != RunState.Status.Lobby || Unready.Any()) return false;
            var starters = DeckFile.Starters(contentRoot);
            foreach (var h in Run.heroes) h.deck = DeckFile.ReadMain(starters[h.starterDeck]);
            CampaignRules.OweStarterPacks(Run); // made by Forge in the background, handed out as they arrive
            Run.floor = 0;
            Run.status = RunState.Status.Map;
            EnsureHand();
            Publish();
            return CanAdvance;
        }

        /// <summary>Only a durable checkpoint is broadcast to guests or reported as an accepted change.</summary>
        void Publish()
        {
            if (!CanAdvance) return;
            EnsureHand();
            try
            {
                CheckPlainDirectory(catalogRoot);
                CheckExistingCheckpoint(savePath);
                lastGeneration = RunStore.AdvanceCheckpoint(Run, savePath, lastGeneration);
            }
            catch (Exception error) when (error is RunStore.CheckpointChangedException
                || error is FileNotFoundException || error is DirectoryNotFoundException)
            {
                PauseAfterSaveFailure("The adventure save changed or disappeared. Latest changes were not saved. Return to the save library and reopen the checkpoint.");
                return;
            }
            catch (Exception error) when (error is IOException || error is UnauthorizedAccessException)
            {
                PauseAfterSaveFailure("Could not confirm the adventure checkpoint. The host is paused. Return to the save library to check the last saved state.");
                return;
            }
            string msg = new JObject { ["type"] = "run", ["run"] = JObject.Parse(RunStore.ToJson(Run)) }.ToString(Newtonsoft.Json.Formatting.None);
            WelcomeSavedGuests(); // the per-link queue delivers welcome before this committed state
            foreach (var link in links.Values) link.Send(msg);
            Changed?.Invoke();
        }

        void PauseAfterSaveFailure(string problem)
        {
            Problem = problem;
            try
            {
                listener.Dispose(); // do not accept more writes to this host
                while (listener.NewLinks.TryDequeue(out var next)) next.Dispose();
                foreach (var link in pending) link.Dispose();
                pending.Clear();
            }
            finally { ReleaseLease(); }
            string error = ErrorLine("The host paused the adventure because its checkpoint could not be saved. No new state was shared.");
            foreach (var link in pendingWelcomes.Values) link.CloseAfterSending(error);
            pendingWelcomes.Clear();
            foreach (var link in links.Values) link.Send(error);
            Changed?.Invoke();
        }

        void ReleaseLease()
        {
            saveLease?.Dispose();
            saveLease = null;
        }

        /// <summary>Tells every friend's game to join the fight the host just started.</summary>
        public void AnnounceFight(int port, string code)
        {
            if (!CanAdvance) return;
            string msg = new JObject { ["type"] = "fight", ["port"] = port, ["code"] = code, ["node"] = Run.position }
                .ToString(Newtonsoft.Json.Formatting.None);
            foreach (var link in links.Values) link.Send(msg);
        }

        /// <summary>The fight ended: HP carried over (or the run is lost), then everyone sees the result.</summary>
        public void FightOver(bool won, IDictionary<string, int> finalLife)
        {
            if (!CanAdvance || Run.status != RunState.Status.Fight) return;
            var node = Run.Current;
            CampaignRules.ApplyFightResult(Run, won, finalLife);
            if (won) GivePacks();
            else Run.lastGold = 0; // a lost fight pays nothing
            if (!CanAdvance) return;
            if (Rooms.IsShop(Run))
            {
                CampaignRules.PayEveryone(Run, CampaignRules.GoldFor(node?.kind, Run, rng)); // each hero gets it all
                StockShop();
                if (!CanAdvance) return;
                ShopForAllies();
                // Deal the next floor now, so heroes can look ahead from the shop (the vote starts once all have left).
                if (Run.hand.Count == 0) EncounterDeck.Deal(Run, Enemies.Load(contentRoot), contentRoot);
            }
            Publish();
        }

        /// <summary>
        /// Finds card choices (set by the app: a Scryfall search). Gets a query and calls back with the cards found:
        /// name and Scryfall rarity (common, uncommon, rare, mythic), which prices them in the shop.
        /// </summary>
        public Action<string, Action<List<(string name, string rarity)>>> FindCards;


        bool refilled;

        /// <summary>A resumed run saved while cards were still being found: find them again (once the app can search).</summary>
        void RefillOffers()
        {
            if (refilled || FindCards == null) return;
            refilled = true;
            if (Run.status == RunState.Status.Reward && Run.rewards.Values.Any(l => l.Count == 0)) OfferCards();
            if (Rooms.IsShop(Run)) StockShop();
        }

        /// <summary>
        /// Three Standard cards in each human hero's colours (a Scryfall search, rarity by the node). Reward screen: a hero with nothing found has nothing to pick, and with nobody left to pick the
        /// team goes back to the map. Shop: the hero just has nothing for sale.
        /// </summary>
        void OfferCards()
        {
            bool reward = Run.status == RunState.Status.Reward;
            string rarity = " (r:rare or r:mythic)", status = Run.status;
            int position = Run.position;
            bool fresh = Run.rewards.Count == 0; // else a resumed run: only the heroes still waiting
            foreach (var h in Run.heroes.Where(x => !x.ai))
            {
                string heroId = h.id;
                if (!fresh && !Run.rewards.ContainsKey(heroId)) continue;   // already picked
                if (!reward && !Run.choices.ContainsKey(heroId)) continue; // shop: already left
                if (Run.rewards.TryGetValue(heroId, out var have) && have.Count > 0) continue; // already offered
                Run.rewards[heroId] = new List<string>(); // being found
                string colours = StarterColours(h.starterDeck);
                string query = "f:standard -t:basic id<=" + (colours.Length > 0 ? colours.ToLowerInvariant() : "c") + rarity;
                if (FindCards == null) { if (reward) Run.rewards.Remove(heroId); continue; }
                FindCards(query, found =>
                {
                    // Too late (the team moved on) or already filled: ignore.
                    if (!CanAdvance || Run.status != status || Run.position != position) return;
                    if (!Run.rewards.TryGetValue(heroId, out var list) || list.Count > 0) return;
                    list.AddRange(found.Select(f => f.name).Distinct().OrderBy(_ => rng.Next()).Take(3));
                    if (reward && list.Count == 0) Run.rewards.Remove(heroId); // nothing found: nothing to pick
                    if (reward && Run.rewards.Count == 0) Run.status = RunState.Status.Map;
                    Publish();
                });
            }
            if (reward && Run.rewards.Count == 0) Run.status = RunState.Status.Map;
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

        public void PickReward(string card) { if (CanAdvance && CampaignRules.PickReward(Run, MyHeroId, card)) Publish(); }
        public void Choose(string option) { if (CanAdvance && Choose(MyHeroId, option)) Publish(); }
        public void Buy(string card) { if (CanAdvance && Rooms.Buy(Run, MyHeroId, card)) Publish(); }
        public void MoveCard(string card, bool toDeck) { if (CanAdvance && MoveCard(MyHeroId, card, toDeck)) Publish(); }

        static bool MoveCardRule(RunState run, string heroId, string card, bool toDeck) =>
            toDeck ? CampaignRules.TakeCard(run, heroId, card) : CampaignRules.ReturnCard(run, heroId, card);

        bool MoveCard(string heroId, string card, bool toDeck) => MoveCardRule(Run, heroId, card, toDeck);

        public void BuyItem(string item) { if (CanAdvance && Rooms.BuyItem(Run, MyHeroId, Items.Find(contentRoot, item), contentRoot)) Publish(); }
        public void Share(string kind, string what) { if (CanAdvance && CampaignRules.Share(Run, MyHeroId, kind, what, contentRoot)) Publish(); }
        public void Grab(string kind, string what) { if (CanAdvance && CampaignRules.Grab(Run, MyHeroId, kind, what, contentRoot)) Publish(); }
        public void OpenPack(string packId) { if (CanAdvance && CampaignRules.OpenPack(Run, MyHeroId, packId)) Publish(); }
        public void Equip(string item) { if (CanAdvance && CampaignRules.Equip(Run, MyHeroId, item, contentRoot)) Publish(); }
        public void Unequip(string item) { if (CanAdvance && CampaignRules.Unequip(Run, MyHeroId, item, contentRoot)) Publish(); }

        /// <summary>
        /// Makes booster packs (set by the app: Forge's booster generator, mtgbridge.BoosterPacks). Gets how many and
        /// calls back with the packs (fewer, or none, if Forge failed).
        /// </summary>
        public Action<int, Action<List<Pack>>> MakePacks;

        /// <summary>
        /// A won fight: one pack per human hero, made by Forge in the background (a few seconds). They are saved the
        /// moment they arrive, before anyone opens them, so a crash can't reroll a pack.
        /// </summary>
        /// <summary>Packs made ahead, waiting for the next win (Forge takes several seconds to make them).</summary>
        readonly List<Pack> readyPacks = new List<Pack>();
        bool makingPacks, packsOwed;

        /// <summary>
        /// Keeps one pack ready for every hero (AI allies too), made in the background (called every frame from
        /// <see cref="Pump"/>), so a won fight hands them out the moment it ends instead of after Forge's start-up.
        /// Packs heroes are still owed (the starter packs) are made too, and handed out the moment they are ready.
        /// </summary>
        void PrepPacks()
        {
            int heroes = Run.heroes.Count; // every hero gets a pack, AI allies too (AllyBrain opens theirs)
            int owed = Run.status == RunState.Status.Lobby ? 0 : CampaignRules.PacksOwed(Run);
            // Starter packs first, but never the packs a won fight is waiting for.
            if (owed > 0 && !packsOwed && readyPacks.Count > 0)
            {
                if (CampaignRules.DeliverOwedPacks(Run, readyPacks) > 0) { UpgradeAllies(); Publish(); }
                return;
            }
            // Amortize Forge startup across starter packs and two fights. Reserve room for
            // late lobby joins so starting a run doesn't cause another cold launch.
            int reserve = Run.status == RunState.Status.Lobby
                ? System.Math.Max(4, heroes) * (CampaignRules.StarterPacks + 2)
                : owed + 2 * heroes;
            if (MakePacks == null || makingPacks || heroes == 0 || readyPacks.Count >= reserve) return;
            makingPacks = true;
            MakePacks(reserve - readyPacks.Count, packs =>
            {
                if (!CanAdvance) return;
                makingPacks = false;
                if (packs != null)
                    foreach (var p in packs)
                    {
                        p.id = p.id ?? Guid.NewGuid().ToString("N").Substring(0, 10);
                        readyPacks.Add(p);
                    }
                // A win came before the packs were ready: hand them out now.
                if (packsOwed && readyPacks.Count >= heroes) { GivePacks(); Publish(); }
            });
        }

        /// <summary>A won fight: one ready pack per hero, AI allies too (made now if none are ready: then they arrive in a moment).</summary>
        void GivePacks()
        {
            int heroes = Run.heroes.Count; // every hero, AI allies included
            if (heroes == 0) return;
            if (readyPacks.Count < heroes) { packsOwed = true; PrepPacks(); return; }
            packsOwed = false;
            var give = readyPacks.Take(heroes).ToList();
            readyPacks.RemoveRange(0, heroes);
            CampaignRules.GivePacks(Run, give);
            UpgradeAllies();
        }

        // ---- AI allies (AllyBrain) ----

        /// <summary>
        /// Asks Forge which deck swaps an ally should make (set by the app: mtgbridge.AllyUpgrade). Gets the request
        /// (JSON, see <see cref="AllyBrain.UpgradeRequest"/>) and calls back with Forge's answer line (null if it failed).
        /// </summary>
        public Action<string, Action<string>> UpgradeAlly;

        /// <summary>Allies Forge is thinking about right now (one question per ally at a time).</summary>
        readonly HashSet<string> upgrading = new HashSet<string>();

        /// <summary>
        /// After packs arrive: every AI ally opens its packs, wears its best gear, and asks Forge for up to
        /// <see cref="AllyBrain.MaxSwapsPerFight"/> deck swaps (a few seconds in the background; made when the answer
        /// comes, unless a fight has started by then: then they wait for the next packs).
        /// </summary>
        void UpgradeAllies()
        {
            foreach (var ally in Run.heroes.Where(h => h.ai).ToList())
            {
                AllyBrain.OpenAllPacks(Run, ally);
                AllyBrain.EquipBestGear(ally, contentRoot);
                if (UpgradeAlly == null || ally.cards.Count == 0 || !upgrading.Add(ally.id)) continue;
                string allyId = ally.id;
                UpgradeAlly(AllyBrain.UpgradeRequest(ally).ToString(Newtonsoft.Json.Formatting.None), answer =>
                {
                    if (!CanAdvance) return;
                    upgrading.Remove(allyId);
                    var a = Run.Hero(allyId);
                    if (a == null || Run.status == RunState.Status.Fight || Run.status == RunState.Status.Lobby) return;
                    int made = AllyBrain.ApplySwaps(a, AllyBrain.ParseSwaps(answer));
                    UnityEngine.Debug.Log($"[MTG Fabric] {a.name} upgraded its deck: {made} swap(s). Forge said: {answer}");
                    if (made > 0) Publish();
                });
            }
        }

        /// <summary>The shop just opened: every AI ally heals and buys gear from its own gold (see <see cref="AllyBrain.Shop"/>).</summary>
        void ShopForAllies()
        {
            var all = Items.Load(contentRoot);
            foreach (var ally in Run.heroes.Where(h => h.ai))
            {
                string did = AllyBrain.Shop(Run, ally, all, contentRoot);
                if (did.Length > 0) UnityEngine.Debug.Log($"[MTG Fabric] {ally.name} at the shop: {did}.");
            }
        }

        /// <summary>Which friends are connected right now (for the lobby screen).</summary>
        public bool IsConnected(string heroId) => heroId == MyHeroId || (links.TryGetValue(heroId, out var l) && l.Open);

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            try
            {
                listener.Dispose();
                foreach (var l in links.Values) l.Dispose();
                foreach (var l in pendingWelcomes.Values) l.Dispose();
                foreach (var l in pending) l.Dispose();
                while (listener.NewLinks.TryDequeue(out var link)) link.Dispose();
            }
            finally { ReleaseLease(); }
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
        public void Choose(string option) => Send(new JObject { ["type"] = "choose", ["option"] = option });
        public void Buy(string card) => Send(new JObject { ["type"] = "buy", ["card"] = card });
        public void MoveCard(string card, bool toDeck) => Send(new JObject { ["type"] = "card", ["card"] = card, ["toDeck"] = toDeck });
        public void BuyItem(string item) => Send(new JObject { ["type"] = "buyitem", ["item"] = item });
        public void Share(string kind, string what) => Send(new JObject { ["type"] = "share", ["kind"] = kind, ["what"] = what });
        public void Grab(string kind, string what) => Send(new JObject { ["type"] = "grab", ["kind"] = kind, ["what"] = what });
        public void OpenPack(string packId) => Send(new JObject { ["type"] = "open", ["pack"] = packId });
        public void Equip(string item) => Send(new JObject { ["type"] = "equip", ["item"] = item });
        public void Unequip(string item) => Send(new JObject { ["type"] = "unequip", ["item"] = item });

        public void Dispose() => link?.Dispose();
    }
}
