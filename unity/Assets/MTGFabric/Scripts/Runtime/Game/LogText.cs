using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace MTGFabric.Game
{
    /// <summary>
    /// Forge's game log in plain words for the history column: "Test opponent assigned A, B and C to attack You."
    /// becomes "Test opponent attacks You with A, B and C"; a run of "didn't block" lines becomes "no blocks";
    /// "Life: You 40 > 36" becomes "You: 40 → 36 life (−4)"; a resolved trigger keeps only what it did.
    /// Pure C#: no Unity, unit-tested. Unknown lines pass through unchanged.
    /// </summary>
    public static class LogText
    {
        /// <param name="kind">Forge's GameLogEntryType name (COMBAT, DAMAGE, LIFE...).</param>
        /// <param name="source">The name of the card the entry is about, when known (for triggers).</param>
        public static string Rewrite(string kind, string text, string source = null)
        {
            if (string.IsNullOrEmpty(text)) return text;
            text = text.Replace("\r", "").Trim();
            switch (kind)
            {
                case "LIFE": return Life(text);
                case "DAMAGE": return Damage(text);
                case "COMBAT": return Combat(text);
                case "ZONE_CHANGE": return Zone(text);
                case "MULLIGAN": return Mulligan(text);
                case "STACK_RESOLVE": return Resolve(text, source);
                case "EFFECT_REPLACED": return Clean(text);
                default: return text;
            }
        }

        static string Life(string t)
        {
            var m = Regex.Match(t, @"^Life: (.+) (-?\d+) > (-?\d+)$");
            if (!m.Success) return t;
            int from = int.Parse(m.Groups[2].Value), to = int.Parse(m.Groups[3].Value);
            string delta = to >= from ? "+" + (to - from) : "−" + (from - to);
            return $"{m.Groups[1].Value}: {from} → {to} life ({delta})";
        }

        static string Damage(string t)
        {
            var m = Regex.Match(t, @"^(.+?) deals (\d+) combat damage to (.+?)\.?$");
            if (m.Success) return $"{m.Groups[1].Value} hits {m.Groups[3].Value} for {m.Groups[2].Value}";
            m = Regex.Match(t, @"^(.+?) deals (\d+) damage to (.+?)\.?$");
            if (m.Success) return $"{m.Groups[1].Value} deals {m.Groups[2].Value} to {m.Groups[3].Value}";
            return t;
        }

        static string Combat(string t)
        {
            var lines = t.Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0).ToList();
            var output = new List<string>();
            var unblocked = new List<string>();
            string defender = null;
            foreach (var line in lines)
            {
                var m = Regex.Match(line, @"^(.+?) assigned (.+) to attack (.+?)\.?$");
                if (m.Success) { output.Add($"{m.Groups[1].Value} attacks {m.Groups[3].Value} with {m.Groups[2].Value}"); continue; }
                m = Regex.Match(line, @"^(.+?) assigned (.+) to block (.+?)\.?$");
                if (m.Success) { output.Add($"{m.Groups[1].Value} blocks {m.Groups[3].Value} with {m.Groups[2].Value}"); continue; }
                m = Regex.Match(line, @"^(.+?) didn't block (.+?)\.?$");
                if (m.Success) { defender = m.Groups[1].Value; unblocked.Add(m.Groups[2].Value); continue; }
                output.Add(line);
            }
            if (unblocked.Count > 0)
                output.Add(output.Count == 0 ? $"{defender}: no blocks" : "Unblocked: " + Join(unblocked));
            return string.Join("\n", output);
        }

        static string Zone(string t)
        {
            var m = Regex.Match(t, @"^(.+?) was put into (\w+) from (\w+)\.?$");
            if (!m.Success) return t;
            string card = m.Groups[1].Value, to = m.Groups[2].Value, from = m.Groups[3].Value;
            if (to == "Graveyard" && from == "Battlefield") return card + " went to the graveyard";
            if (to == "Graveyard" && from == "Hand") return card + " was discarded";
            if (to == "Graveyard" && from == "Library") return card + " was milled";
            if (to == "Exile") return card + " was exiled" + (from == "Battlefield" ? "" : " from the " + from.ToLowerInvariant());
            if (to == "Hand" && from == "Battlefield") return card + " returned to its owner's hand";
            if (to == "Library") return card + " was put into the library";
            return $"{card}: {from.ToLowerInvariant()} → {to.ToLowerInvariant()}";
        }

        static string Mulligan(string t)
        {
            var m = Regex.Match(t, @"^(.+?) has kept a hand of (\d+) cards?");
            if (m.Success) return $"{m.Groups[1].Value} keeps {m.Groups[2].Value} cards";
            m = Regex.Match(t, @"^(.+?) has mulliganed down to (\d+) cards?");
            if (m.Success) return $"{m.Groups[1].Value} mulligans to {m.Groups[2].Value}";
            return t;
        }

        static string Resolve(string t, string source)
        {
            t = Clean(t);
            // "Grizzly Bears - Creature 2 / 2": a permanent spell resolved.
            var m = Regex.Match(t, @"^(.+?) - (Legendary )?(Artifact |Enchantment |Creature |Planeswalker |Battle )+[-\d /*X]*(\(.*\))?$");
            if (m.Success) return m.Groups[1].Value + " enters the battlefield";
            // "Lightning Bolt - Lightning Bolt deals 3 damage to X.": the spell and what it did.
            m = Regex.Match(t, @"^(.+?) - (.+)$");
            if (m.Success)
                return m.Groups[2].Value.StartsWith(m.Groups[1].Value) ? m.Groups[2].Value : m.Groups[1].Value + ": " + m.Groups[2].Value;
            if (!string.IsNullOrEmpty(source) && t == source) return source + " resolves";
            // A trigger: "Whenever a creature enters, untap all creatures." → "Intruder Alarm: untap all creatures."
            m = Regex.Match(t, @"^(When|Whenever|At)\b[^,]*, (.+)$");
            if (m.Success)
            {
                string effect = m.Groups[2].Value;
                effect = char.ToUpperInvariant(effect[0]) + effect.Substring(1);
                return string.IsNullOrEmpty(source) ? effect : source + ": " + effect;
            }
            return string.IsNullOrEmpty(source) || t.StartsWith(source) ? t : source + ": " + t;
        }

        /// <summary>Forge's debug tails: "[Zone Changer: X]", "([X])", "[Phase: ...]".</summary>
        static string Clean(string t) => Regex.Replace(t, @"\s*\(?\[[^\]]*\]\)?", "").Trim();

        static string Join(List<string> items) =>
            items.Count == 1 ? items[0] : string.Join(", ", items.Take(items.Count - 1)) + " and " + items.Last();
    }
}
