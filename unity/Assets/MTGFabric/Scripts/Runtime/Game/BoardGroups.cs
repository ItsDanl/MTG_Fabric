using System.Collections.Generic;
using System.Linq;
using MTGFabric.Protocol;

namespace MTGFabric.Game
{
    /// <summary>
    /// Which permanents may share one pile on the board (M2.1c). A pile is only a way of drawing: every card keeps its
    /// own id. Cards pile together only when everything Forge tells us about them is the same, so a pile never hides
    /// a difference that matters (a pumped token, one with an Aura, a different controller, a different action).
    /// When in doubt, the card stands alone. Pure C#: unit-tested.
    /// </summary>
    public static class BoardGroups
    {
        /// <summary>
        /// The key two cards must share to pile up, or null when this card must stand alone. <paramref name="extra"/>
        /// carries what only the table knows (combat role, highlight); <paramref name="hasAttachments"/> is true when an
        /// Aura or Equipment hangs on it (it stays alone so the link to its host stays visible).
        /// </summary>
        public static string Key(CardState c, bool hasAttachments, string extra)
        {
            if (c == null || hasAttachments || c.attachedToId.HasValue || c.faceDown || c.commander) return null;
            string counters = c.counters == null ? "" : string.Join(",", c.counters.OrderBy(k => k.Key).Select(k => k.Key + k.Value));
            string keywords = c.keywords == null ? "" : string.Join(",", c.keywords.OrderBy(k => k));
            return string.Join("|", c.name, c.setCode, c.number, c.typeLine, c.text, c.controllerId, c.ownerId, c.tapped,
                c.power + "/" + c.toughness, c.damage, c.summoningSick, counters, keywords, extra);
        }

        /// <summary>
        /// Splits <paramref name="cards"/> into piles; cards with no key are piles of one. Order follows the first card
        /// of each pile. <paramref name="eligible"/> picks which cards may pile at all (e.g. tokens and lands).
        /// </summary>
        public static List<List<CardState>> Piles(IEnumerable<CardState> cards, System.Func<CardState, bool> eligible,
            System.Func<CardState, string> extra, ISet<int> hosts)
        {
            var piles = new List<List<CardState>>();
            var byKey = new Dictionary<string, List<CardState>>();
            foreach (var c in cards)
            {
                string key = eligible(c) ? Key(c, hosts != null && hosts.Contains(c.id), extra(c)) : null;
                if (key != null && byKey.TryGetValue(key, out var pile)) { pile.Add(c); continue; }
                var fresh = new List<CardState> { c };
                piles.Add(fresh);
                if (key != null) byKey[key] = fresh;
            }
            return piles;
        }

        /// <summary>Ids of cards something is attached to (Aura, Equipment, Fortification).</summary>
        public static HashSet<int> Hosts(IEnumerable<CardState> cards) =>
            new HashSet<int>(cards.Where(c => c.attachedToId.HasValue).Select(c => c.attachedToId.Value));
    }
}
