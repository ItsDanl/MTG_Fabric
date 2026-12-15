using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace MTGFabric.Game
{
    /// <summary>
    /// Which floating mana the table spends by itself while Forge asks for a mana cost. Only a spend that takes no
    /// choice away from the player is automatic: mana of a colour the cost names (that colour is needed anyway), or a
    /// generic cost when the pool holds one kind of mana. Several kinds against a generic cost are the player's
    /// choice (keep green for the next spell?): the pool's chips stay clickable for that. Forge still checks every
    /// spend (restricted mana is refused there). Pure C#: no Unity, unit-tested.
    /// </summary>
    public static class FloatingMana
    {
        static readonly Regex Generic = new Regex(@"\{(\d+|X)\}");

        /// <summary>The pool key to spend next ("G", "C"...), or null to leave the choice to the player.</summary>
        public static string Pick(string cost, IReadOnlyDictionary<string, int> pool)
        {
            if (string.IsNullOrEmpty(cost) || pool == null) return null;
            var kinds = pool.Where(kv => kv.Value > 0).Select(kv => kv.Key).ToList();
            if (kinds.Count == 0) return null;
            // A plain coloured symbol only this colour pays: always worth spending.
            string named = kinds.FirstOrDefault(k => cost.Contains("{" + k + "}"));
            if (named != null) return named;
            // A hybrid symbol ({R/G}, {2/W}) when only one kind in the pool pays it. Phyrexian ({G/P}) is left alone:
            // paying life instead is the player's call.
            var hybrid = kinds.Where(k => Regex.IsMatch(cost, @"\{(" + k + @"/(?!P\})[^}]+|[^}]+/" + k + @")\}")).ToList();
            if (hybrid.Count == 1) return hybrid[0];
            return Generic.IsMatch(cost) && kinds.Count == 1 ? kinds[0] : null;
        }
    }
}
