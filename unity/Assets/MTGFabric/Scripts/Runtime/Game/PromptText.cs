using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace MTGFabric.Game
{
    /// <summary>
    /// Splits Forge's prompt ("Sakashima the Impostor\n- You may have Sakashima enter as a copy...\nChoose a card")
    /// into what you can read at a glance: a short context (usually the card's name) and the one instruction
    /// (what to do now). Everything else goes in a "details" string for the hover tooltip.
    /// Pure C#: no Unity, unit-tested.
    /// </summary>
    public static class PromptText
    {
        public struct Parts
        {
            public string Context;      // small, dim: "Sakashima the Impostor" (may be empty)
            public string Instruction;  // big, bold: "Choose a card"
            public string Details;      // the full text, for the tooltip (empty when nothing was left out)
        }

        public const int MaxInstruction = 90;
        public const int MaxContext = 44;

        // Words Forge starts an instruction with.
        static readonly Regex Imperative = new Regex(
            @"^(Choose|Select|Pay|Put|Discard|Sacrifice|Exile|Return|Declare|Order|Pick|Search|Reveal|Tap|Untap|Assign|Distribute|Name|Click|Do you|Use|Cast|Play|Attack|Block|Remove|Target|Look|Send|Move|Divide|Announce|Specify|Vote|Reorder|Activate)\b",
            RegexOptions.IgnoreCase);

        public static Parts Split(string text)
        {
            var parts = new Parts { Context = "", Instruction = "", Details = "" };
            if (string.IsNullOrWhiteSpace(text)) return parts;
            var lines = text.Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0).ToList();
            if (lines.Count == 0) return parts;

            // One line: "Card - effect. Choose a card" may still hide an instruction at its end.
            if (lines.Count == 1)
            {
                string only = lines[0];
                var sentences = Regex.Split(only, @"(?<=[.?!])\s+").Where(s => s.Length > 0).ToList();
                int last = sentences.FindLastIndex(s => Imperative.IsMatch(s));
                if (sentences.Count > 1 && last > 0)
                {
                    parts.Instruction = Shorten(sentences[last], MaxInstruction);
                    parts.Context = CardName(only);
                }
                else
                {
                    var named = Regex.Match(only, @"^([^.\n]{2,60}?) - (.+)$");
                    parts.Instruction = Shorten(only, MaxInstruction);
                    if (named.Success && only.Length > MaxInstruction)
                    {
                        parts.Context = Shorten(named.Groups[1].Value, MaxContext);
                        parts.Instruction = Shorten(named.Groups[2].Value, MaxInstruction);
                    }
                }
                parts.Details = parts.Instruction == only ? "" : only;
                return parts;
            }

            // Several lines: the instruction is the last imperative line (else the last line), the context is the first.
            int pick = lines.FindLastIndex(l => Imperative.IsMatch(l));
            if (pick < 0) pick = lines.Count - 1;
            parts.Instruction = Shorten(lines[pick], MaxInstruction);
            if (pick != 0 && !lines[0].StartsWith("-")) parts.Context = CardName(lines[0]);
            string full = string.Join("\n", lines);
            parts.Details = full == parts.Instruction ? "" : full;
            return parts;
        }

        /// <summary>"Sakashima the Impostor - You may have..." → "Sakashima the Impostor"; capped.</summary>
        public static string CardName(string line)
        {
            string s = line.Trim();
            int dash = s.IndexOf(" - ", System.StringComparison.Ordinal);
            if (dash > 1) s = s.Substring(0, dash);
            int colon = s.IndexOf(": ", System.StringComparison.Ordinal);
            if (colon > 1) s = s.Substring(0, colon);
            return Shorten(s.TrimEnd('.', ':'), MaxContext);
        }

        /// <summary>Cuts at a word boundary with an ellipsis; leaves short text alone.</summary>
        public static string Shorten(string s, int max)
        {
            s = (s ?? "").Trim();
            if (s.Length <= max) return s;
            int cut = s.LastIndexOf(' ', max - 1);
            if (cut < max / 2) cut = max - 1;
            return s.Substring(0, cut).TrimEnd(',', ';', ' ') + "…";
        }
    }
}
