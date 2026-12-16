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

        /// <summary>Below this share of max HP an ally pays the shop's healer first.</summary>
        public const float HealBelow = 0.5f;

        /// <summary>
        /// The ally's shopping, from its own purse, once per shop visit (the host calls it when the shop opens):
        /// 1. Below half health: the healer, until above half (or out of gold).
        /// 2. Wear its best owned gear, then buy one piece: the most max HP it can afford for an empty slot or an upgrade.
        ///    Bought "from the back room" (any item it doesn't own that isn't on the shelf), so it never takes an item a
        ///    human wanted. Bags are skipped (an ally's deck stays at 40 cards).
        /// 3. The rest is saved for later shops. Returns what it did, for the log (empty = nothing).
        /// </summary>
        public static string Shop(RunState run, Hero ally, IList<Item> allItems, string contentRoot)
        {
            if (run == null || ally == null || !ally.ai) return "";
            var did = new List<string>();
            int heals = 0;
            while (ally.hp < ally.maxHp * HealBelow && CampaignRules.Spend(run, ally, Rooms.ShopHealPrice))
            {
                CampaignRules.Heal(run, ally, Rooms.ShopHeal);
                heals++;
            }
            if (heals > 0) did.Add("healed " + heals + "×");

            // Compare purchases to what the ally can wear now, not to an older loadout or an empty slot.
            bool equipped = EquipBestGear(ally, contentRoot) > 0;

            var owned = new HashSet<string>(ally.items.Concat(ally.gear));
            var onShelf = new HashSet<string>(run.shopItems.Select(n => n.StartsWith(Rooms.SoldPrefix) ? n.Substring(Rooms.SoldPrefix.Length) : n));
            var worn = Items.Of(ally, contentRoot).ToList();
            var pick = (allItems ?? new List<Item>())
                .Where(i => i != null && !i.Stacks && !owned.Contains(i.name) && !onShelf.Contains(i.name))
                .Where(i => Rooms.ItemPrice(run, i) <= ally.gold)
                .Where(i => { var w = worn.FirstOrDefault(x => x.slot == i.slot); return w == null || i.maxHp > w.maxHp; })
                .OrderByDescending(i => i.maxHp).ThenByDescending(i => i.price)
                .FirstOrDefault();
            if (pick != null && CampaignRules.Spend(run, ally, Rooms.ItemPrice(run, pick)))
            {
                Items.Remember(pick);
                ally.gear.Add(pick.name);
                run.stats.itemsBought++;
                run.stats.Of(ally.id).itemsBought++;
                did.Add("bought " + pick.name);
                if (EquipBestGear(ally, contentRoot) > 0) equipped = true;
            }
            if (equipped) did.Add("equipped gear");
            return string.Join(", ", did);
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
