using System;
using System.Collections.Generic;
using System.Linq;

namespace MTGFabric.Campaign
{
    /// <summary>
    /// The campaign's rules (from the design doc), in one place so they can be tested without Unity or Forge.
    /// </summary>
    public static class CampaignRules
    {
        /// <summary>A hero's starting health on Medium (also what old saves' heroes default to).</summary>
        public const int StartingMaxHp = 20;

        /// <summary>The run's difficulty, chosen at New run: Easy, Medium, Hard.</summary>
        public static readonly string[] Difficulties = { "Easy", "Medium", "Hard" };

        /// <summary>Starting health by difficulty: Easy 30, Medium 20, Hard 10 (the user's numbers). No difficulty (a run
        /// saved before it existed) = the old 10.</summary>
        public static int StartingHp(string difficulty)
        {
            if (difficulty == null) return 10;
            switch (difficulty.ToLowerInvariant())
            {
                case "easy": return 30;
                case "hard": return 10;
                default: return StartingMaxHp;
            }
        }

        /// <summary>Fights the team can lose before the run ends: Easy 3, Medium 2, Hard 1 (a run saved before lives
        /// existed: 1, as it was).</summary>
        public static int Lives(string difficulty)
        {
            if (difficulty == null) return 1;
            switch (difficulty.ToLowerInvariant())
            {
                case "easy": return 3;
                case "hard": return 1;
                default: return 2;
            }
        }

        public static int LivesLeft(RunState run) => Math.Max(0, Lives(run.difficulty) - run.livesLost);

        public const int BaseDeckLimit = 40;

        /// <summary>Items that raise a hero's deck size limit.</summary>
        public static readonly Dictionary<string, int> DeckSizeItems = new Dictionary<string, int>
        {
            ["Bigger Pockets"] = 1,
            ["Satchel"] = 5,
            ["Backpack"] = 10,
        };

        public static int DeckLimit(Hero h) =>
            BaseDeckLimit + h.items.Sum(i => DeckSizeItems.TryGetValue(i, out int n) ? n : 0);

        /// <summary>Life a hero starts a fight with: their current HP; a hero who fell last fight comes back at 1.</summary>
        public static int StartingLife(Hero h) => Math.Max(1, h.hp);

        /// <summary>
        /// After a fight. Lost: the team loses a life and goes back to the map with no reward (no gold, packs or
        /// shop); with no lives left the run is over. Otherwise a fallen hero revives at 1 HP and the others keep their
        /// life, capped at max HP (lifegain may go above max during the fight). Won: the shop opens (the boss: the run
        /// is won). Heroes missing from <paramref name="finalLife"/> keep their HP.
        /// </summary>
        public static void ApplyFightResult(RunState run, bool teamWon, IDictionary<string, int> finalLife)
        {
            run.curse = 0; // the Cursed Hoard's extra life lasted one fight
            var record = new FightRecord
            {
                floor = run.path.Count, encounterId = run.Current?.id ?? -1, enemy = run.Current?.enemy, kind = run.Current?.kind, won = teamWon,
            };
            foreach (var h in run.heroes)
            {
                record.lifeBefore[h.id] = StartingLife(h);
                int after = finalLife.TryGetValue(h.id, out int l) ? l : (teamWon ? h.hp : 0);
                record.lifeAfter[h.id] = after;
                var st = run.stats.Of(h.id);
                st.damageTaken += Math.Max(0, StartingLife(h) - Math.Max(0, after));
                if (after <= 0) st.fallen++;
                st.lowestHp = Math.Min(st.lowestHp, Math.Max(0, after));
            }
            run.stats.fights.Add(record);
            if (!teamWon)
            {
                run.livesLost++;
                if (LivesLeft(run) <= 0)
                {
                    foreach (var h in run.heroes)
                        if (finalLife.TryGetValue(h.id, out int l)) h.hp = Math.Max(0, Math.Min(l, h.maxHp)); // as the run ended
                    run.status = RunState.Status.Lost;
                    return;
                }
                run.defeatedBy = run.Current?.enemy ?? "the enemy";
            }
            foreach (var h in run.heroes)
            {
                if (!finalLife.TryGetValue(h.id, out int life)) continue;
                h.hp = life <= 0 ? 1 : Math.Min(life, h.maxHp);
            }
            if (!teamWon) { run.status = RunState.Status.Map; return; } // a lost boss is dealt again: try once more
            if (run.Current?.enemy != null && !run.met.Contains(run.Current.enemy)) run.met.Add(run.Current.enemy);
            if (run.Current?.kind == Encounter.Kinds.Boss) run.status = RunState.Status.Won;
            else Rooms.OpenShop(run); // every won fight ends in the shop
        }

        /// <summary>What each hero gets for winning a fight of this kind (see <see cref="Balance"/>).</summary>
        public static int GoldFor(string kind, RunState run, Random rng) => Balance.Gold(kind, IsSolo(run), rng);

        /// <summary>One human player (AI allies don't count: they don't shop yet), so gold gets the solo bonus.</summary>
        public static bool IsSolo(RunState run) => run.heroes.Count(h => !h.ai) <= 1;

        /// <summary>
        /// A team reward: every hero gets the WHOLE amount in their own purse (a 55-gold fight gives 55 to each hero,
        /// not 55 split between them). <see cref="RunState.lastGold"/> remembers it for the reward and shop screens.
        /// </summary>
        public static void PayEveryone(RunState run, int amount)
        {
            run.lastGold = amount;
            foreach (var h in run.heroes) h.gold += amount;
            run.stats.goldEarned += amount; // per hero: the end screen shows what each of you earned
        }

        /// <summary>A hero pays from their own purse. False (nothing paid) if they can't afford it.</summary>
        public static bool Spend(RunState run, Hero hero, int price)
        {
            if (hero == null || hero.gold < price) return false;
            hero.gold -= price;
            run.stats.goldSpent += price;
            return true;
        }

        /// <summary>
        /// Brings a run saved by an older game up to date. Before version 3 the team shared one purse: every hero now
        /// gets a copy of it, so nobody loses gold they could spend before.
        /// </summary>
        public static void Upgrade(RunState run)
        {
            if (run.version >= 3) return;
            if (run.gold > 0) foreach (var h in run.heroes) h.gold = run.gold;
            run.gold = 0;
            run.version = 3;
        }

        /// <summary>Treasure: a hero takes one of their offered cards into their own cards (null = skip).
        /// When no human hero has a choice left, the team goes back to the map.</summary>
        public static bool PickReward(RunState run, string heroId, string card)
        {
            if (run.status != RunState.Status.Reward || !run.rewards.TryGetValue(heroId, out var options)) return false;
            if (card != null && !options.Contains(card)) return false;
            if (card != null) { (run.Hero(heroId)?.cards ?? run.inventory).Add(card); run.stats.Of(heroId).cardsPicked++; }
            run.rewards.Remove(heroId);
            if (run.rewards.Count == 0) run.status = RunState.Status.Map;
            return true;
        }

        /// <summary>Heals a hero (never above max HP).</summary>
        public static void Heal(Hero h, int amount) => h.hp = Math.Min(h.maxHp, h.hp + Math.Max(0, amount));

        /// <summary>Heals and counts it for the end screen.</summary>
        public static void Heal(RunState run, Hero h, int amount)
        {
            int before = h.hp;
            Heal(h, amount);
            run.stats.Of(h.id).healed += h.hp - before;
        }

        /// <summary>Raises max HP; current HP goes up by the same amount.</summary>
        public static void RaiseMaxHp(Hero h, int amount)
        {
            h.maxHp += amount;
            h.hp += amount;
        }

        /// <summary>Records a hero's vote for one of the encounter cards in the hand (a hero can change it until everyone
        /// has voted). A hero whose deck isn't legal can't vote (the vote screen says so).</summary>
        public static bool Vote(RunState run, string heroId, int cardId)
        {
            var hero = run.Hero(heroId);
            if (run.status != RunState.Status.Map || hero == null || hero.ai) return false;
            if (run.Card(cardId) == null) return false;
            if (hero.deck.Count > 0 && DeckProblems(hero).Count > 0) return false;
            run.votes[heroId] = cardId;
            return true;
        }

        /// <summary>
        /// The card the votes pick: most votes wins; a tie goes to the Pathfinder's choice when it is one of the tied
        /// cards, else the leftmost tied card. AI allies don't vote. Null until every human hero has voted.
        /// </summary>
        public static int? VoteResult(RunState run)
        {
            var humans = run.heroes.Where(h => !h.ai).ToList();
            if (humans.Count == 0 || humans.Any(h => !run.votes.ContainsKey(h.id))) return null;
            var counts = humans.GroupBy(h => run.votes[h.id]).Select(g => (card: g.Key, n: g.Count())).ToList();
            int best = counts.Max(c => c.n);
            var tied = counts.Where(c => c.n == best).Select(c => c.card).ToList();
            if (tied.Count == 1) return tied[0];
            var pathfinder = Pathfinder(run);
            if (pathfinder != null && run.votes.TryGetValue(pathfinder.id, out int pick) && tied.Contains(pick)) return pick;
            return tied.OrderBy(id => run.hand.FindIndex(e => e.id == id)).First();
        }

        /// <summary>The human hero who breaks tied votes this floor (the role moves on every floor).</summary>
        public static Hero Pathfinder(RunState run)
        {
            var humans = run.heroes.Where(h => !h.ai).ToList();
            return humans.Count == 0 ? null : humans[run.pathfinder % humans.Count];
        }

        /// <summary>
        /// The team takes the chosen card: it becomes the current encounter and joins the path; an elite left in the
        /// hand starts hunting the team (it comes back next floor); the floor counts up; votes clear and the Pathfinder
        /// role passes on. Fights start (status fight); the host opens anything else (rooms, treasure).
        /// </summary>
        public static void MoveTo(RunState run, int cardId)
        {
            var card = run.Card(cardId);
            if (card == null) return;
            foreach (var v in run.votes)
            {
                var st = run.stats.Of(v.Key);
                st.votesCast++;
                if (v.Value == cardId) st.votesWon++;
            }
            run.hunter = run.hand.FirstOrDefault(e => e.kind == Encounter.Kinds.Elite && e.id != cardId);
            if (run.hunter != null) run.hunter.hunting = true;
            run.current = card;
            run.defeatedBy = null;
            run.path.Add(card);
            run.hand = new List<Encounter>();
            run.floor++;
            run.votes.Clear();
            int humans = run.heroes.Count(h => !h.ai);
            if (humans > 0) run.pathfinder = (run.pathfinder + 1) % humans;
            run.status = card.IsFight ? RunState.Status.Fight : RunState.Status.Map;
        }

        /// <summary>Deck building is open between fights (not in the lobby, a fight, or after the run).</summary>
        public static bool CanBuildDecks(RunState run) =>
            run.status == RunState.Status.Map || run.status == RunState.Status.Room || run.status == RunState.Status.Reward;

        /// <summary>
        /// A card into the hero's deck (only up to the hero's deck size limit): from their own cards, or straight from
        /// the shared cards (grabbing it on the way).
        /// </summary>
        public static bool TakeCard(RunState run, string heroId, string card)
        {
            var h = run.Hero(heroId);
            if (!CanBuildDecks(run) || h == null || h.deck.Count >= DeckLimit(h)) return false;
            if (!h.cards.Remove(card) && !run.inventory.Remove(card)) return false;
            h.deck.Add(card);
            return true;
        }

        /// <summary>A card from the hero's deck back to their own cards.</summary>
        public static bool ReturnCard(RunState run, string heroId, string card)
        {
            var h = run.Hero(heroId);
            if (!CanBuildDecks(run) || h == null || !h.deck.Contains(card)) return false;
            h.deck.Remove(card);
            h.cards.Add(card);
            return true;
        }

        /// <summary>What can be passed around between a hero and the shared inventory.</summary>
        public static class Kinds
        {
            public const string Card = "card", Pack = "pack", Item = "item";
        }

        /// <summary>
        /// Puts something of the hero's into the shared inventory for anyone to grab: a card (from their cards or
        /// their deck), an unopened pack (by id) or a piece of equipment they wear (its max HP goes with it).
        /// </summary>
        public static bool Share(RunState run, string heroId, string kind, string what, string contentRoot)
        {
            var h = run.Hero(heroId);
            if (!CanBuildDecks(run) || h == null || what == null) return false;
            switch (kind)
            {
                case Kinds.Card:
                    if (!h.cards.Remove(what) && !h.deck.Remove(what)) return false;
                    run.inventory.Add(what);
                    return true;
                case Kinds.Pack:
                    var pack = h.packs.FirstOrDefault(p => p.id == what);
                    if (pack == null) return false;
                    h.packs.Remove(pack);
                    run.sharedPacks.Add(pack);
                    return true;
                case Kinds.Item:
                    // From the hero's gear, or off their body first (its max HP goes with it).
                    if (!h.gear.Contains(what) && !Items.UnequipToGear(h, what, contentRoot)) return false;
                    h.gear.Remove(what);
                    run.teamItems.Add(what);
                    return true;
            }
            return false;
        }

        /// <summary>
        /// Takes something from the shared inventory: a card into the hero's cards, a pack into their packs, equipment
        /// onto the hero (what they wore in that slot goes to the shared inventory instead of being lost).
        /// </summary>
        public static bool Grab(RunState run, string heroId, string kind, string what, string contentRoot)
        {
            var h = run.Hero(heroId);
            if (!CanBuildDecks(run) || h == null || what == null) return false;
            switch (kind)
            {
                case Kinds.Card:
                    if (!run.inventory.Remove(what)) return false;
                    h.cards.Add(what);
                    return true;
                case Kinds.Pack:
                    var pack = run.sharedPacks.FirstOrDefault(p => p.id == what);
                    if (pack == null) return false;
                    run.sharedPacks.Remove(pack);
                    h.packs.Add(pack);
                    return true;
                case Kinds.Item:
                    // Into the hero's gear: they equip it in the deck builder.
                    if (!run.teamItems.Remove(what)) return false;
                    h.gear.Add(what);
                    return true;
            }
            return false;
        }

        /// <summary>Deck building: put on a piece of the hero's gear (what they wore in that slot goes back to their gear).</summary>
        public static bool Equip(RunState run, string heroId, string item, string contentRoot)
        {
            var h = run.Hero(heroId);
            return CanBuildDecks(run) && h != null && item != null && Items.EquipFromGear(h, item, contentRoot);
        }

        /// <summary>Deck building: take off an item the hero wears, into their gear.</summary>
        public static bool Unequip(RunState run, string heroId, string item, string contentRoot)
        {
            var h = run.Hero(heroId);
            return CanBuildDecks(run) && h != null && item != null && Items.UnequipToGear(h, item, contentRoot);
        }

        /// <summary>Opens one of the hero's packs: its 15 cards go to the hero's own cards. Any time, even mid-fight.</summary>
        public static bool OpenPack(RunState run, string heroId, string packId)
        {
            var h = run.Hero(heroId);
            var pack = h?.packs.FirstOrDefault(p => p.id == packId);
            if (pack == null) return false;
            h.packs.Remove(pack);
            h.cards.AddRange(pack.cards.Select(c => c.name));
            run.stats.Of(heroId).cardsPicked += pack.cards.Count;
            return true;
        }

        /// <summary>Booster packs every hero starts a run with (Dan's number).</summary>
        public const int StarterPacks = 3;

        /// <summary>A new run: every hero is owed <see cref="StarterPacks"/> (AI allies too: AllyBrain opens theirs).</summary>
        public static void OweStarterPacks(RunState run)
        {
            foreach (var h in run.heroes) h.packsOwed = StarterPacks; // AI allies too: they open theirs (AllyBrain)
        }

        /// <summary>How many packs heroes are still owed in total.</summary>
        public static int PacksOwed(RunState run) => run.heroes.Sum(h => h.packsOwed);

        /// <summary>Hands made packs to the heroes still owed some (in hero order) and removes them from
        /// <paramref name="packs"/>. Returns how many were given.</summary>
        public static int DeliverOwedPacks(RunState run, List<Pack> packs)
        {
            int given = 0;
            foreach (var h in run.heroes)
                while (h.packsOwed > 0 && packs.Count > 0)
                {
                    h.packs.Add(packs[0]);
                    packs.RemoveAt(0);
                    h.packsOwed--;
                    given++;
                }
            return given;
        }

        /// <summary>A won fight's reward: one pack for every hero, AI allies included (fallen ones too: they revive at 1 HP).</summary>
        public static void GivePacks(RunState run, IList<Pack> packs)
        {
            int i = 0;
            foreach (var h in run.heroes) // AI allies too: they open theirs and upgrade their deck (AllyBrain)
            {
                if (i >= packs.Count) break;
                h.packs.Add(packs[i++]);
            }
        }

        /// <summary>What is wrong with a hero's deck, or empty. Cards must come from the starter deck or the inventory.</summary>
        public static List<string> DeckProblems(Hero h)
        {
            var problems = new List<string>();
            int limit = DeckLimit(h);
            if (h.deck.Count > limit) problems.Add($"{h.deck.Count} cards: the limit is {limit}.");
            if (h.deck.Count < BaseDeckLimit) problems.Add($"{h.deck.Count} cards: a deck needs {BaseDeckLimit}.");
            return problems;
        }
    }
}
