using System;

namespace MTGFabric.Campaign
{
    /// <summary>
    /// Everything that sizes and prices the shop, in one place, kept on the run (<see cref="RunState.shop"/>) so it is
    /// saved and sent to every hero's game. Roguelike effects (a relic, a sale, a cursed floor) change these numbers
    /// instead of the shop's code: "+2 cards per stall" is <c>run.Shop.cardsPerStall += 2</c>.
    /// Prices follow Forge's Adventure mode (common 50 · uncommon 150 · rare 300 · mythic 500), scaled to our gold
    /// (a normal fight pays 30-40): a common is about a quarter of a fight, a rare one fight, a mythic two.
    /// </summary>
    public sealed class ShopRules
    {
        /// <summary>Cards on each card-type stall, and pieces of equipment on show.</summary>
        public int cardsPerStall = 10, itemsShown = 3;
        /// <summary>Base price of a card by its rarity (Scryfall's: common, uncommon, rare, mythic; special and bonus
        /// count as mythic). Basic lands are never sold.</summary>
        public int common = 10, uncommon = 20, rare = 40, mythic = 70;
        /// <summary>Each card's price wobbles by up to this much either way (set once, when the stall is stocked).</summary>
        public int jitterPercent = 10;
        /// <summary>Taken off every card and item price (negative: a mark-up).</summary>
        public int discountPercent;

        public int BasePrice(string rarity)
        {
            switch ((rarity ?? "").ToLowerInvariant())
            {
                case "common": return common;
                case "uncommon": return uncommon;
                case "rare": return rare;
                case "mythic": case "special": case "bonus": return mythic;
                default: return uncommon; // unknown (an old save): middle of the road
            }
        }

        /// <summary>A card's price: its rarity's base, the wobble (when <paramref name="rng"/> is given), the discount.</summary>
        public int CardPrice(string rarity, Random rng = null)
        {
            float price = BasePrice(rarity);
            if (rng != null && jitterPercent > 0) price *= 1 + (rng.Next(-jitterPercent, jitterPercent + 1) / 100f);
            return Discounted((int)Math.Round(price));
        }

        /// <summary>Any shop price after the discount (never below 1 gold).</summary>
        public int Discounted(int price) => Math.Max(1, (int)Math.Round(price * (100 - discountPercent) / 100f));
    }
}
