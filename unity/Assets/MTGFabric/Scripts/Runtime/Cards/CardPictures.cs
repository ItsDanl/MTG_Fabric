using System;
using System.Collections.Generic;
using System.Linq;

namespace MTGFabric.Cards
{
    /// <summary>One picture of a card, with every printing that uses it (a much reprinted card has far fewer pictures than printings).</summary>
    public sealed class CardPicture
    {
        public string Artist;
        /// <summary>Newest first, as Scryfall lists them.</summary>
        public readonly List<CardInfo> Printings = new List<CardInfo>();

        public int FirstYear => Printings.Select(CardPictures.Year).Where(y => y > 0).DefaultIfEmpty(0).Min();

        /// <summary>The printing "set#number" of this picture, or null.</summary>
        public CardInfo Find(string printing) => Printings.FirstOrDefault(p => CardPictures.Same(p, printing));

        /// <summary>The printing shown for this picture until you pick one: a normal, paper one if there is any.</summary>
        public CardInfo Best => Printings.FirstOrDefault(p => !p.unusual) ?? Printings[0];
    }

    public static class CardPictures
    {
        /// <summary>
        /// Groups a card's printings by picture: the one in use first, then the most printed, then the oldest.
        /// A printing Scryfall names no picture for stays on its own.
        /// </summary>
        public static List<CardPicture> Group(IEnumerable<CardInfo> printings, string inUse)
        {
            var found = new Dictionary<string, CardPicture>();
            var order = new List<CardPicture>();
            foreach (var p in printings)
            {
                string key = p.illustration_id ?? p.printingId ?? p.set + "#" + p.collector_number;
                if (!found.TryGetValue(key, out var picture))
                {
                    found.Add(key, picture = new CardPicture { Artist = p.artist });
                    order.Add(picture);
                }
                picture.Printings.Add(p);
            }
            return order.OrderBy(p => p.Find(inUse) == null).ThenByDescending(p => p.Printings.Count).ThenBy(p => p.FirstYear).ToList();
        }

        public static bool Same(CardInfo p, string printing) => p != null && printing != null &&
            string.Equals(CardImages.Printing(p.set, p.collector_number), printing, StringComparison.OrdinalIgnoreCase);

        public static int Year(CardInfo p) =>
            p.released_at != null && p.released_at.Length >= 4 && int.TryParse(p.released_at.Substring(0, 4), out int year) ? year : 0;
    }
}
