using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace MTGFabric.Cards
{
    /// <summary>
    /// Card search with Scryfall's syntax (the common part), run on the local card index:
    /// plain words, "quoted phrases" and <c>n:</c> match either face; <c>!"Exact Name"</c> prefers a
    /// canonical or front name over a reverse alias; <c>t:</c> type; <c>o:</c> rules text;
    /// <c>c:</c> colours (<c>c:gw</c> at least green and white, <c>c=gw</c> exactly, <c>c&lt;=gw</c> within; <c>c:c</c>
    /// colourless, <c>c:m</c> multicolour); <c>id:</c> colour identity within (fits a commander); <c>mv</c>/<c>cmc</c>,
    /// <c>pow</c>, <c>tou</c>, <c>loy</c> with <c>: = &lt; &lt;= &gt; &gt;=</c>; <c>r:</c> rarity; <c>s:</c> set;
    /// <c>f:</c> format; <c>k:</c> keyword; <c>is:commander</c>. A leading <c>-</c> negates a term.
    /// Unknown terms match nothing, so a typo shows "no results" instead of everything.
    /// </summary>
    public static class CardSearch
    {
        public static List<IndexCard> Run(CardIndex index, string query, int limit = int.MaxValue)
        {
            var test = Compile(query, index);
            var results = new List<IndexCard>();
            foreach (var c in index.Cards)
            {
                if (!test(c)) continue;
                results.Add(c);
                if (results.Count >= limit) break;
            }
            return results;
        }

        /// <summary>The query as one test (all terms must match). An empty query matches every card.</summary>
        public static Func<IndexCard, bool> Compile(string query, CardIndex index = null)
        {
            var tests = Tokens(query ?? "").Select(t => Term(t, index)).ToList();
            return c => tests.All(t => t(c));
        }

        /// <summary>Splits on spaces, keeping "quoted parts" together (the quotes are kept, for exact-name terms).</summary>
        public static List<string> Tokens(string query)
        {
            var tokens = new List<string>();
            var sb = new StringBuilder();
            bool quoted = false;
            foreach (char ch in query)
            {
                if (ch == '"') { quoted = !quoted; sb.Append(ch); continue; }
                if (char.IsWhiteSpace(ch) && !quoted)
                {
                    if (sb.Length > 0) tokens.Add(sb.ToString());
                    sb.Clear();
                    continue;
                }
                sb.Append(ch);
            }
            if (sb.Length > 0) tokens.Add(sb.ToString());
            return tokens;
        }

        static readonly string[] Ops = { "<=", ">=", "!=", ":", "=", "<", ">" };

        static Func<IndexCard, bool> Term(string token, CardIndex index)
        {
            bool negate = token.StartsWith("-") && token.Length > 1;
            if (negate) token = token.Substring(1);
            var test = Positive(token, index);
            return negate ? (Func<IndexCard, bool>)(c => !test(c)) : test;
        }

        static Func<IndexCard, bool> Positive(string token, CardIndex index)
        {
            if (token.StartsWith("!"))
            {
                string exact = Unquote(token.Substring(1));
                bool Primary(IndexCard c) => string.Equals(c.Name, exact, StringComparison.OrdinalIgnoreCase)
                    || (c.Name != null && string.Equals(CardData.Front(c.Name), exact, StringComparison.OrdinalIgnoreCase));
                // Some reverse faces reuse an existing card's name. Resolve precedence once per query,
                // independent of index order, before applying format, colour or other per-card filters.
                bool allowReverse = exact.Length > 0 && (index == null || !index.Cards.Any(Primary));
                return c => Primary(c) || (allowReverse && string.Equals(c.BackName, exact, StringComparison.OrdinalIgnoreCase));
            }
            // key + operator + value, e.g. "mv<=3"; a token without a known key is a name search.
            foreach (string op in Ops)
            {
                int at = token.IndexOf(op, StringComparison.Ordinal);
                if (at <= 0) continue;
                string key = token.Substring(0, at).ToLowerInvariant();
                if (!Keys.Contains(key)) break; // e.g. a name containing ':'
                string value = Unquote(token.Substring(at + op.Length));
                return Keyed(key, op, value, index);
            }
            string word = Unquote(token);
            return c => NameContains(c, word);
        }

        static readonly HashSet<string> Keys = new HashSet<string>
        {
            "t", "type", "o", "oracle", "c", "color", "colors", "id", "ci", "identity", "mv", "cmc", "manavalue",
            "pow", "power", "tou", "toughness", "loy", "loyalty", "r", "rarity", "s", "set", "e", "edition",
            "f", "format", "legal", "k", "kw", "keyword", "is", "name", "n",
        };

        static Func<IndexCard, bool> Keyed(string key, string op, string value, CardIndex index)
        {
            switch (key)
            {
                case "n": case "name": return c => NameContains(c, value);
                case "t": case "type": return c => Contains(c.TypeLine, value) || Contains(c.BackType, value);
                case "o": case "oracle": return c => Contains(c.Text, value) || Contains(c.BackText, value);
                case "c": case "color": case "colors": return Colours(value, op, c => c.Colors, false);
                case "id": case "ci": case "identity": return Colours(value, op, c => c.Identity, true);
                case "mv": case "cmc": case "manavalue": return Number(op, value, c => c.ManaValue);
                case "pow": case "power": return Number(op, value, c => Num(c.Power));
                case "tou": case "toughness": return Number(op, value, c => Num(c.Toughness));
                case "loy": case "loyalty": return Number(op, value, c => Num(c.Loyalty));
                case "r": case "rarity":
                    string r = RarityLetter(value);
                    return c => r != null && string.Equals(c.Rarity, r, StringComparison.OrdinalIgnoreCase);
                case "s": case "set": case "e": case "edition":
                    return c => c.Printings != null && c.Printings.Any(p => p.StartsWith(value + ":", StringComparison.OrdinalIgnoreCase));
                case "f": case "format": case "legal":
                    if (index == null) return c => false;
                    int fi = index.Formats.ToList().FindIndex(f => f.StartsWith(value, StringComparison.OrdinalIgnoreCase));
                    return c => fi >= 0 && c.Legal != null && c.Legal.Contains(fi);
                case "k": case "kw": case "keyword":
                    return c => c.Keywords != null && c.Keywords.Any(k => string.Equals(k, value, StringComparison.OrdinalIgnoreCase));
                case "is":
                    if (value.Equals("commander", StringComparison.OrdinalIgnoreCase)) return c => c.CanBeCommander;
                    return c => false;
            }
            return c => false;
        }

        /// <summary>
        /// Colour terms. <c>c:</c> / <c>c&gt;=</c> at least these, <c>c=</c> exactly, <c>c&lt;=</c> within; identity
        /// (<c>id:</c>) means "within" like Scryfall. "c" = colourless, "m" = multicolour; colour names work too.
        /// </summary>
        static Func<IndexCard, bool> Colours(string value, string op, Func<IndexCard, string> of, bool identity)
        {
            string v = value.ToLowerInvariant();
            if (v == "m" || v == "multicolor" || v == "multicolour") return c => (of(c) ?? "").Length >= 2;
            if (v == "c" || v == "colorless" || v == "colourless") return c => (of(c) ?? "").Length == 0;
            string want = Letters(v);
            if (want == null) return c => false;
            if (identity && op == ":") op = "<=";
            switch (op)
            {
                case "=": return c => Same(of(c), want);
                case "!=": return c => !Same(of(c), want);
                case "<=": return c => (of(c) ?? "").All(ch => want.IndexOf(ch) >= 0);
                case "<": return c => (of(c) ?? "").All(ch => want.IndexOf(ch) >= 0) && !Same(of(c), want);
                case ">": return c => want.All(ch => (of(c) ?? "").IndexOf(ch) >= 0) && !Same(of(c), want);
                default: return c => want.All(ch => (of(c) ?? "").IndexOf(ch) >= 0); // ":" and ">="
            }
        }

        static readonly Dictionary<string, string> ColourNames = new Dictionary<string, string>
        {
            ["white"] = "W", ["blue"] = "U", ["black"] = "B", ["red"] = "R", ["green"] = "G",
            ["azorius"] = "WU", ["dimir"] = "UB", ["rakdos"] = "BR", ["gruul"] = "RG", ["selesnya"] = "GW",
            ["orzhov"] = "WB", ["izzet"] = "UR", ["golgari"] = "BG", ["boros"] = "RW", ["simic"] = "GU",
        };

        /// <summary>"gw" / "green" / "selesnya" → "WG" order-free letters; null if not colours.</summary>
        static string Letters(string v)
        {
            if (ColourNames.TryGetValue(v, out var named)) return named;
            var sb = new StringBuilder();
            foreach (char ch in v.ToUpperInvariant())
            {
                if ("WUBRG".IndexOf(ch) < 0) return null;
                if (sb.ToString().IndexOf(ch) < 0) sb.Append(ch);
            }
            return sb.Length == 0 ? null : sb.ToString();
        }

        static bool Same(string a, string b)
        {
            a = a ?? "";
            return a.Length == b.Length && a.All(ch => b.IndexOf(ch) >= 0);
        }

        static Func<IndexCard, bool> Number(string op, string value, Func<IndexCard, float?> of)
        {
            if (!float.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out float n)) return c => false;
            return c =>
            {
                var x = of(c);
                if (x == null) return false;
                switch (op)
                {
                    case "<": return x < n;
                    case "<=": return x <= n;
                    case ">": return x > n;
                    case ">=": return x >= n;
                    case "!=": return Math.Abs(x.Value - n) > 0.001f;
                    default: return Math.Abs(x.Value - n) < 0.001f;
                }
            };
        }

        /// <summary>"3" → 3; "*" or "1+*" → null (no fixed number).</summary>
        static float? Num(string s) =>
            float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out float n) ? n : (float?)null;

        static string RarityLetter(string v)
        {
            switch (v.ToLowerInvariant())
            {
                case "c": case "common": return "C";
                case "u": case "uncommon": return "U";
                case "r": case "rare": return "R";
                case "m": case "mythic": return "M";
                case "s": case "special": return "S";
                default: return null;
            }
        }

        static string Unquote(string s) => s.Length >= 2 && s.StartsWith("\"") && s.EndsWith("\"") ? s.Substring(1, s.Length - 2) : s.Trim('"');

        static bool NameContains(IndexCard card, string word) =>
            Contains(card.Name, word) || Contains(card.BackName, word);

        static bool Contains(string text, string part) =>
            !string.IsNullOrEmpty(text) && text.IndexOf(part, StringComparison.OrdinalIgnoreCase) >= 0;
    }
}
