using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace MTGFabric.Game
{
    /// <summary>
    /// The prompt banner's words from Forge's prompt ("Card - what it does\n\nInstruction"): the card is already on
    /// screen, so the instruction is the prompt and the card's name becomes the source shown above it
    /// (<see cref="StackText.Instruction"/>). Pure C#: no Unity, unit-tested.
    /// </summary>
    public static class PromptText
    {
        static readonly Regex SourcePrefix = new Regex(@"^([^\n]{2,70}?) (?:\(\d+\) )?- .+\n");
        static readonly Regex CardRulesLine = new Regex(@"^[^.\n]{2,60}? - ");
        static readonly Regex CardIds = new Regex(@" \(\d+\)");

        /// <summary>Banner text (lines joined with " · ") and the source card's name (the given one, else Forge's prefix).</summary>
        public static (string Text, string Source) Banner(string text, string sourceName)
        {
            text = text ?? "";
            var prefix = SourcePrefix.Match(text);
            if (string.IsNullOrEmpty(sourceName) && prefix.Success) sourceName = prefix.Groups[1].Value;
            var blocks = Regex.Split(text, @"\n\s*\n");
            string chosen = null;
            if (blocks.Length > 1 && CardRulesLine.IsMatch(blocks[0]))
            {
                // Paying for a spell whose targets are already chosen: Forge's rules line then names them
                // ("Exile Serra Angel (338). ..."). Its first sentence goes with the cost, so you see what you pay for.
                var rules = blocks[0].Substring(blocks[0].IndexOf(" - ") + 3);
                var first = Regex.Match(rules, @"^[^.\n]*\(\d+\)[^.\n]*\.?");
                if (first.Success) chosen = CardIds.Replace(first.Value, "").Trim().TrimEnd('.');
                text = string.Join("\n", blocks.Skip(1));
            }
            var lines = CardIds.Replace(text, "").Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0).ToList();
            // Forge's "Card - what it does" line repeats the card that is already on screen (casting / stack): with an
            // instruction after it, the instruction alone is the prompt.
            if (lines.Count > 1 && Regex.IsMatch(lines[0], @"^[^.]{2,60}? - ")) lines.RemoveAt(0);
            // Forge sometimes splits the source and its leading dash across two lines.
            if (lines.Count >= 3 && lines[1].StartsWith("- ") &&
                (lines.Last().StartsWith("Choose") || lines.Last().StartsWith("Select")))
            {
                string action = lines.Last();
                if (action == "Choose a card" && lines[1].Contains("enter as a copy"))
                    action = "Choose a card to copy";
                lines = new List<string> { "<b>" + action + "</b>", lines[0] };
            }
            // "Pay Mana Cost: {W}" -> "Pay {W}", with what it pays for when Forge names it.
            int cost = lines.FindIndex(l => l.StartsWith("Pay Mana Cost:"));
            if (cost >= 0)
            {
                lines[cost] = "<b>Pay " + lines[cost].Substring("Pay Mana Cost:".Length).Trim() + "</b>"
                    + (string.IsNullOrEmpty(chosen) ? "" : "  ·  " + chosen);
                // A line of its own before it is the card's name, already shown as the source.
                if (cost == 1 && (string.IsNullOrEmpty(sourceName) || lines[0] == sourceName))
                {
                    sourceName = lines[0];
                    lines.RemoveAt(0);
                }
            }
            return (string.Join("  ·  ", lines), sourceName);
        }
    }
}
