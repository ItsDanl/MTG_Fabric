using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;

namespace MTGFabric.Campaign
{
    /// <summary>
    /// What an AI ally does with its loot between fights, so it keeps up with the human heroes:
    /// opens its packs, swaps its weakest deck cards for better ones (Forge rates them: mtgbridge.AllyUpgrade) and
    /// wears its best gear. Plain rules with no Unity or Forge in them, so EditMode tests can check them.
    /// The host runs this (it is the authority between fights); the result reaches friends with the next run update.
    /// </summary>
    public static class AllyBrain
    {
        /// <summary>At most this many deck cards change after one fight (small steps keep the starter's character).</summary>
        public const int MaxSwapsPerFight = 3;

        /// <summary>One card out of the deck, one card in (from the ally's own cards).</summary>
        public struct Swap
        {
            public string cardOut, cardIn;
            public Swap(string cardOut, string cardIn) { this.cardOut = cardOut; this.cardIn = cardIn; }
        }

        /// <summary>Opens every pack the ally has: their cards join its own cards (the pool it upgrades from).</summary>
        public static int OpenAllPacks(RunState run, Hero ally)
        {
            if (ally == null || !ally.ai) return 0;
            int opened = 0;
            foreach (var pack in ally.packs.ToList())
                if (CampaignRules.OpenPack(run, ally.id, pack.id)) opened++;
            return opened;
        }

        /// <summary>
        /// The question for Forge (written to a file, then mtgbridge.AllyUpgrade reads it): the ally's colours, its
        /// deck and its own unused cards (each name once).
        /// </summary>
        public static JObject UpgradeRequest(Hero ally, int maxSwaps = MaxSwapsPerFight) => new JObject
        {
            ["colours"] = CampaignHost.StarterColours(ally.starterDeck),
            ["deck"] = new JArray(ally.deck.Distinct()),
            ["pool"] = new JArray(ally.cards.Distinct()),
            ["maxSwaps"] = maxSwaps,
        };

        /// <summary>Forge's answer → the swaps (none if the answer failed or isn't JSON).</summary>
        public static List<Swap> ParseSwaps(string json)
        {
            var swaps = new List<Swap>();
            if (string.IsNullOrEmpty(json)) return swaps;
            JObject result;
            try { result = JObject.Parse(json); }
            catch (Newtonsoft.Json.JsonReaderException) { return swaps; }
            if (result.Value<bool?>("ok") != true || !(result["swaps"] is JArray list)) return swaps;
            foreach (var s in list)
            {
                string o = (string)s["out"], i = (string)s["in"];
                if (!string.IsNullOrEmpty(o) && !string.IsNullOrEmpty(i)) swaps.Add(new Swap(o, i));
            }
            return swaps;
        }

        /// <summary>
        /// Makes the swaps: the new card moves from the ally's cards into its deck, the old one goes back to its cards
        /// (nothing is lost, and a human could still take it later). A swap whose cards aren't there any more (the
        /// run moved on while Forge was thinking) is skipped. Deck size never changes. Returns the swaps made.
        /// </summary>
        public static int ApplySwaps(Hero ally, IEnumerable<Swap> swaps)
        {
            if (ally == null || !ally.ai) return 0;
            int made = 0;
            foreach (var s in swaps.Take(MaxSwapsPerFight))
            {
                if (s.cardOut == s.cardIn || !ally.deck.Contains(s.cardOut) || !ally.cards.Contains(s.cardIn)) continue;
                ally.deck.Remove(s.cardOut);
                ally.cards.Remove(s.cardIn);
                ally.deck.Add(s.cardIn);
                ally.cards.Add(s.cardOut);
                made++;
            }
            return made;
        }

        /// <summary>
        /// Wears the ally's best gear: bags always (they stack), anything for an empty slot, and anything that gives more
        /// max HP than what it wears in that slot (the old item goes back to its gear). Returns the items put on.
        /// </summary>
        public static int EquipBestGear(Hero ally, string contentRoot)
        {
            if (ally == null || !ally.ai) return 0;
            int equipped = 0;
            // Most max HP first, so the best of two items for the same slot wins.
            var gear = ally.gear.Select(n => Items.Find(contentRoot, n)).Where(i => i != null).OrderByDescending(i => i.maxHp).ToList();
            foreach (var item in gear)
            {
                if (!ally.gear.Contains(item.name)) continue;
                var worn = item.Stacks ? null : Items.Of(ally, contentRoot).FirstOrDefault(i => i.slot == item.slot);
                if (worn != null && worn.maxHp >= item.maxHp) continue; // what it wears is as good
                if (Items.EquipFromGear(ally, item.name, contentRoot)) equipped++;
            }
            return equipped;
        }
    }
}
