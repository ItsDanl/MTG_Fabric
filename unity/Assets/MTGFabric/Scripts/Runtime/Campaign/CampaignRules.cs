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
        public const int StartingMaxHp = 10;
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
        /// After a fight. Lost: the run is over. Won: a fallen hero revives at 1 HP; the others keep their life,
        /// capped at max HP (lifegain may go above max during the fight), then the shop opens (the boss: the run is
        /// won). Heroes missing from <paramref name="finalLife"/> keep their HP.
        /// </summary>
        public static void ApplyFightResult(RunState run, bool teamWon, IDictionary<string, int> finalLife)
        {
            if (!teamWon)
            {
                run.status = RunState.Status.Lost;
                return;
            }
            foreach (var h in run.heroes)
            {
                if (!finalLife.TryGetValue(h.id, out int life)) continue;
                h.hp = life <= 0 ? 1 : Math.Min(life, h.maxHp);
            }
            if (run.Current != null) run.Current.visited = true;
            if (run.Current?.kind == MapNode.Kinds.Boss) run.status = RunState.Status.Won;
            else Rooms.OpenShop(run); // every won fight ends in the shop
        }

        /// <summary>Gold for winning a fight of this kind.</summary>
        public static int GoldFor(string kind, Random rng) =>
            kind == MapNode.Kinds.Boss ? 100 : kind == MapNode.Kinds.Elite ? 55 + rng.Next(16) : 30 + rng.Next(11);

        /// <summary>Treasure: a hero takes one of their offered cards into the team inventory (null = skip).
        /// When no human hero has a choice left, the team goes back to the map.</summary>
        public static bool PickReward(RunState run, string heroId, string card)
        {
            if (run.status != RunState.Status.Reward || !run.rewards.TryGetValue(heroId, out var options)) return false;
            if (card != null && !options.Contains(card)) return false;
            if (card != null) run.inventory.Add(card);
            run.rewards.Remove(heroId);
            if (run.rewards.Count == 0) run.status = RunState.Status.Map;
            return true;
        }

        /// <summary>Heals a hero (never above max HP).</summary>
        public static void Heal(Hero h, int amount) => h.hp = Math.Min(h.maxHp, h.hp + Math.Max(0, amount));

        /// <summary>Raises max HP; current HP goes up by the same amount.</summary>
        public static void RaiseMaxHp(Hero h, int amount)
        {
            h.maxHp += amount;
            h.hp += amount;
        }

        /// <summary>Records a hero's vote for a next node (only nodes the team can move to count).</summary>
        public static bool Vote(RunState run, string heroId, int nodeId)
        {
            var hero = run.Hero(heroId);
            if (run.status != RunState.Status.Map || hero == null) return false;
            if (!run.NextNodes.Any(n => n.id == nodeId)) return false;
            if (hero.deck.Count > 0 && DeckProblems(hero).Count > 0) return false; // fix the deck first (the map says so)
            run.votes[heroId] = nodeId;
            return true;
        }

        /// <summary>
        /// The node the votes pick: most votes wins; a tie goes to the Pathfinder's choice when it is one of the tied
        /// nodes, else the leftmost tied node. AI allies don't vote. Null until every human hero has voted.
        /// </summary>
        public static int? VoteResult(RunState run)
        {
            var humans = run.heroes.Where(h => !h.ai).ToList();
            if (humans.Count == 0 || humans.Any(h => !run.votes.ContainsKey(h.id))) return null;
            var counts = humans.GroupBy(h => run.votes[h.id]).Select(g => (node: g.Key, n: g.Count())).ToList();
            int best = counts.Max(c => c.n);
            var tied = counts.Where(c => c.n == best).Select(c => c.node).ToList();
            if (tied.Count == 1) return tied[0];
            var pathfinder = humans[run.pathfinder % humans.Count];
            int pick = run.votes[pathfinder.id];
            if (tied.Contains(pick)) return pick;
            return tied.OrderBy(id => run.map.Node(id)?.col ?? id).First();
        }

        /// <summary>Moves the team to the node (after the vote): clears the votes and passes the Pathfinder role on.</summary>
        public static void MoveTo(RunState run, int nodeId)
        {
            run.position = nodeId;
            run.votes.Clear();
            int humans = run.heroes.Count(h => !h.ai);
            if (humans > 0) run.pathfinder = (run.pathfinder + 1) % humans;
            var node = run.Current;
            run.status = node != null && node.IsFight ? RunState.Status.Fight : RunState.Status.Map;
        }

        /// <summary>Deck building is open between fights (not in the lobby, a fight, or after the run).</summary>
        public static bool CanBuildDecks(RunState run) =>
            run.status == RunState.Status.Map || run.status == RunState.Status.Room || run.status == RunState.Status.Reward;

        /// <summary>A card from the team's cards into the hero's deck (only up to the hero's deck size limit).</summary>
        public static bool TakeCard(RunState run, string heroId, string card)
        {
            var h = run.Hero(heroId);
            if (!CanBuildDecks(run) || h == null || !run.inventory.Contains(card) || h.deck.Count >= DeckLimit(h)) return false;
            run.inventory.Remove(card);
            h.deck.Add(card);
            return true;
        }

        /// <summary>A card from the hero's deck back to the team's cards (anyone can take it from there).</summary>
        public static bool ReturnCard(RunState run, string heroId, string card)
        {
            var h = run.Hero(heroId);
            if (!CanBuildDecks(run) || h == null || !h.deck.Contains(card)) return false;
            h.deck.Remove(card);
            run.inventory.Add(card);
            return true;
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
