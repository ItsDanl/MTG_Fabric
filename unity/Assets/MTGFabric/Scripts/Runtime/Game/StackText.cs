using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using MTGFabric.Protocol;

namespace MTGFabric.Game
{
    /// <summary>
    /// Plain-language wording for a spell or ability on the stack: what kind it is ("Cast", "Activated",
    /// "Triggered"), Forge's description without its debug tails, and which line of the card's rules text it
    /// comes from (to highlight it). Pure C#: no Unity, unit-tested.
    /// </summary>
    public static class StackText
    {
        /// <summary>
        /// Forge names the plain spell "Mulldrifter - Creature 2 / 2" next to "Evoke {2}{U}...": that one becomes
        /// "Cast Mulldrifter". A spell another card lets you cast its own way keeps what makes it different, e.g.
        /// "The Ur-Dragon - Creature 10 / 10 by Dracogenesis (333) (without paying its mana cost)" →
        /// "Cast The Ur-Dragon without paying its mana cost (Dracogenesis)"; dropping it left two identical choices.
        /// Null when the label is not Forge's spell label for this card.
        /// </summary>
        public static string CastLabel(string label, string cardName)
        {
            if (string.IsNullOrEmpty(label) || string.IsNullOrEmpty(cardName) || !label.StartsWith(cardName + " - ")) return null;
            string rest = CardIds.Replace(label.Substring(cardName.Length + 3), "");
            var notes = Regex.Matches(rest, @"\(([^)]+)\)").Cast<Match>().Select(m => m.Groups[1].Value.Trim()).ToList();
            rest = Regex.Replace(rest, @"\s*\([^)]+\)", "");
            var by = Regex.Match(rest, @"\bby (.+)$");
            string text = "Cast " + cardName;
            if (notes.Count > 0) text += " " + string.Join(", ", notes);
            if (by.Success) text += " (" + by.Groups[1].Value.Trim() + ")";
            return text;
        }

        public static string ActionLabel(string label, bool mine)
        {
            if (string.Equals(label?.Trim(), "End Turn", StringComparison.OrdinalIgnoreCase))
                return mine ? "End turn" : "Pass this turn";
            return label;
        }

        public static string TypeLabel(StackItemState item) =>
            item.copy ? "COPY" : KindOf(item) == Kind.Spell ? "SPELL" : Label(KindOf(item));

        public static string Link(StackItemState item, IList<StackItemState> stack)
        {
            var parent = stack.FirstOrDefault(x => x.id == item.causeId);
            if (parent == null) return null;
            string name = parent.source?.name ?? Clean(parent.text);
            if (string.IsNullOrWhiteSpace(name)) return null;
            return item.triggerMode == "BecomesTarget" ? "Targeted by " + name : "Triggered by " + name;
        }

        public static string Instruction(string text, string source, string player)
        {
            if (string.IsNullOrWhiteSpace(text) || string.IsNullOrWhiteSpace(source)) return text;
            if (text.IndexOf(source, StringComparison.OrdinalIgnoreCase) >= 0) return text;
            return "<size=16><color=#E6DECB>" + (string.IsNullOrEmpty(player) ? "" : player + "  /  ")
                + source + "</color></size>\n" + text;
        }

        public enum Kind { Spell, Activated, Triggered }

        public static Kind KindOf(StackItemState item)
        {
            switch (item?.kind)
            {
                case "trigger": return Kind.Triggered;
                case "ability": return Kind.Activated;
                case "spell": return Kind.Spell;
            }
            // Older bridge without "kind": abilities carry an auto-yield key, spells don't.
            return item?.yieldKey != null ? Kind.Activated : Kind.Spell;
        }

        /// <summary>Short label for the badge: CAST / ACTIVATED / TRIGGERED.</summary>
        public static string Label(Kind k) => k == Kind.Triggered ? "TRIGGERED" : k == Kind.Activated ? "ACTIVATED" : "CAST";

        /// <summary>Who it belongs to, under the badge ("You" / "AI 2"): the badge already says what happened.</summary>
        public static string Headline(Kind k, string who, bool mine) => mine ? "You" : who;

        static readonly Regex CardIds = new Regex(@" \(\d+\)");
        static readonly Regex DebugTail = new Regex(@"\s*\[(Card|Zone Changer|Attacker|Attackers|Blocker|Defender|Activator|SpellAbility|Cause|Source|Player|Destination)[^\]]*\]", RegexOptions.IgnoreCase);
        static readonly Regex Targeting = new Regex(@"\s*\(Targeting:\s*(.*?)\)\s*$");

        /// <summary>Forge's stack text without card ids, debug blocks or the targeting note.</summary>
        public static string Clean(string text)
        {
            if (string.IsNullOrEmpty(text)) return "";
            string t = CardIds.Replace(text, "");
            t = DebugTail.Replace(t, "");
            t = Targeting.Replace(t, "");
            return t.Replace("[[", "").Replace("]]", "").Trim();
        }

        /// <summary>The targets Forge lists in "(Targeting: ...)", cleaned, or null.</summary>
        public static string TargetsNote(string text)
        {
            if (string.IsNullOrEmpty(text)) return null;
            string t = DebugTail.Replace(CardIds.Replace(text, ""), "");
            var m = Targeting.Match(t);
            if (!m.Success) return null;
            string s = m.Groups[1].Value.Replace("[[", "").Replace("]]", "").Trim();
            // Player names carry the deck in brackets: "AI 3 (eldrazi-kozilek)" -> "AI 3".
            s = Regex.Replace(s, @" \([^()]*\)", "");
            return s.Length == 0 ? null : s;
        }

        /// <summary>
        /// The ability's own wording, as printed on the card: Forge's auto-yield key is "Card (id): ability text".
        /// Null for spells or when the key is missing.
        /// </summary>
        public static string AbilityText(StackItemState item)
        {
            string key = item?.yieldKey;
            if (string.IsNullOrEmpty(key)) return null;
            int i = key.IndexOf("): ", StringComparison.Ordinal);
            return i < 0 ? null : key.Substring(i + 3).Trim();
        }

        /// <summary>
        /// Index of the rules-text line this ability comes from, or -1. Exact containment first, then the line
        /// sharing most words (at least 60% of the ability's words), so "CARDNAME" and small rewordings still match.
        /// </summary>
        public static int MatchLine(IList<string> lines, string ability, string cardName)
        {
            if (lines == null || lines.Count == 0 || string.IsNullOrEmpty(ability)) return -1;
            string a = Norm(ability, cardName);
            if (a.Length == 0) return -1;
            for (int i = 0; i < lines.Count; i++)
            {
                string l = Norm(lines[i], cardName);
                if (l.Length > 0 && (l.Contains(a) || a.Contains(l))) return i;
            }
            var aw = new HashSet<string>(Words(a));
            if (aw.Count == 0) return -1;
            int best = -1;
            double bestScore = 0;
            for (int i = 0; i < lines.Count; i++)
            {
                var lw = new HashSet<string>(Words(Norm(lines[i], cardName)));
                if (lw.Count == 0) continue;
                double score = aw.Count(lw.Contains) / (double)aw.Count;
                if (score > bestScore) { bestScore = score; best = i; }
            }
            return bestScore >= 0.6 ? best : -1;
        }

        /// <summary>
        /// The card's rules text for TextMeshPro with line <paramref name="lit"/> highlighted (marker + bright) and the
        /// other lines dimmed. With lit = -1 the text is returned plain.
        /// </summary>
        public static string Highlight(IList<string> lines, int lit, string markColor = "#E8B85A55", string litColor = "#FFF4E0")
        {
            var sb = new StringBuilder();
            for (int i = 0; i < lines.Count; i++)
            {
                if (i > 0) sb.Append('\n');
                string l = Escape(lines[i]);
                if (lit < 0) sb.Append(l);
                else if (i == lit) sb.Append("<color=").Append(litColor).Append("><mark=").Append(markColor).Append(" padding=\"6,6,2,2\">").Append(l).Append("</mark></color>");
                else sb.Append("<alpha=#70>").Append(l).Append("<alpha=#FF>");
            }
            return sb.ToString();
        }

        /// <summary>Rules text split into abilities (one per line), empty lines dropped.</summary>
        public static List<string> Lines(string rulesText) =>
            string.IsNullOrEmpty(rulesText) ? new List<string>()
                : rulesText.Replace("\r", "").Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0).ToList();

        // TextMeshPro would read "<" in card text as a tag.
        static string Escape(string s) => s.Replace("<", "<noparse><</noparse>");

        static string Norm(string s, string cardName)
        {
            string t = s;
            if (!string.IsNullOrEmpty(cardName))
            {
                t = t.Replace(cardName, "~");
                int comma = cardName.IndexOf(',');
                if (comma > 0) t = t.Replace(cardName.Substring(0, comma), "~"); // "Kozilek" for "Kozilek, the Great Distortion"
            }
            t = t.Replace("CARDNAME", "~").Replace("NICKNAME", "~");
            t = Regex.Replace(t, @"\([^()]*\)", " ");       // reminder text
            t = Regex.Replace(t.ToLowerInvariant(), @"[^a-z0-9~{}+/\- ]", " ");
            return Regex.Replace(t, @"\s+", " ").Trim();
        }

        static IEnumerable<string> Words(string normalized) =>
            normalized.Split(' ').Where(w => w.Length > 2 || w == "~");
    }
}
