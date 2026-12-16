using System;

namespace MTGFabric.Campaign
{
    /// <summary>Local presentation of stock the campaign host already sent. Filtering never changes the stock.</summary>
    public sealed class ShopSearch
    {
        readonly string[] terms;

        public ShopSearch(string query) =>
            terms = (query ?? "").Split((char[])null, StringSplitOptions.RemoveEmptyEntries);

        /// <summary>All whitespace-separated terms must match, in any order and across different visible fields.</summary>
        public bool Matches(params string[] fields)
        {
            foreach (string term in terms)
            {
                bool found = false;
                foreach (string field in fields)
                    if (field != null && field.IndexOf(term, StringComparison.OrdinalIgnoreCase) >= 0)
                    { found = true; break; }
                if (!found) return false;
            }
            return true;
        }

        public bool MatchesItem(Item item) => item != null && Matches(item.name, item.slot, item.about);

        /// <summary>A sold entry can still be searched and inspected under its actual name.</summary>
        public static bool TryReadEntry(string entry, out string name, out bool sold)
        {
            sold = entry?.StartsWith(Rooms.SoldPrefix, StringComparison.Ordinal) == true;
            name = sold ? entry.Substring(Rooms.SoldPrefix.Length) : entry;
            return !string.IsNullOrWhiteSpace(name);
        }

        /// <summary>A read-only quote for one shopper. An explicit purchase still goes to the host.</summary>
        public readonly struct EquipmentOffer
        {
            public readonly string Name;
            public readonly int Price, Gold;
            public readonly bool Sold;
            readonly string hero;
            readonly int encounter, rerolls;

            internal EquipmentOffer(RunState run, string hero, string name, int price, int gold, bool sold)
            {
                Name = name;
                Price = price;
                Gold = gold;
                Sold = sold;
                this.hero = hero;
                encounter = run.position;
                rerolls = run.rerolls;
            }

            public bool CanBuy => Name != null && !Sold && Gold >= Price;

            public bool IsStillBuyable(RunState run, string heroId, Item item) =>
                hero == heroId && TryEquipmentOffer(run, heroId, item, out var latest) && latest.CanBuy
                && latest.Name == Name && latest.encounter == encounter && latest.rerolls == rerolls && latest.Price == Price;
        }

        /// <summary>A stopped shopper cannot buy; a sold item can still be inspected. No stock, gold or gear is changed.</summary>
        public static bool TryEquipmentOffer(RunState run, string heroId, Item item, out EquipmentOffer offer)
        {
            offer = default;
            if (run == null || !Rooms.IsShop(run) || string.IsNullOrEmpty(heroId) || string.IsNullOrEmpty(item?.name)
                || run.choices?.ContainsKey(heroId) != true || run.shopItems == null || run.heroes == null) return false;
            var hero = run.Hero(heroId);
            if (hero == null) return false;
            bool sold = !run.shopItems.Contains(item.name);
            if (sold && !run.shopItems.Contains(Rooms.SoldPrefix + item.name)) return false;
            // Rooms.ItemPrice uses run.Shop, whose getter initializes old runs. Inspect must not modify even old snapshots.
            int price = run.shop == null ? new ShopRules().Discounted(item.price) : Rooms.ItemPrice(run, item);
            offer = new EquipmentOffer(run, heroId, item.name, price, Rooms.Gold(hero), sold);
            return true;
        }
    }
}
