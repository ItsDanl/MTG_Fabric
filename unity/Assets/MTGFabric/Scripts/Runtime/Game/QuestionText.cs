using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace MTGFabric.Game
{
    /// <summary>
    /// Plain wording for Forge's yes/no questions (its InputConfirm: optional replacement effects, "may" triggers,
    /// free casts, optional payments, top-or-bottom choices...). Forge's own text is written for its desktop app
    /// ("Apply replacement effect of Golgari Thug?\r\nGolgari Thug - Dredge 4", buttons Yes / No); this turns it
    /// into a short question, one line saying what happens, and buttons that name the result ("Draw a card" /
    /// "Dredge Golgari Thug").
    ///
    /// The rules below are a table: known shapes of Forge's question (from forge-gui/res/languages/en-US.properties
    /// and PlayerControllerHuman) plus keyword-specific wording found in the effect's description. Anything else
    /// still gets a clean question: Forge's text without ids, and its own Yes / No.
    /// Pure logic (no Unity), covered by QuestionTextTests.
    /// </summary>
    public static class QuestionText
    {
        static Question Commander(string name) => new Question
        {
            Title = "Send " + (string.IsNullOrWhiteSpace(name) ? "your commander" : name) + " to the command zone?",
            CommanderSubject = string.IsNullOrWhiteSpace(name) ? "Your commander" : name,
            Yes = "Move to command zone", No = "Leave where it is"
        };

        public sealed class Question
        {
            /// <summary>The question, short ("Draw or dredge?").</summary>
            public string Title = "";
            /// <summary>What it means, in a sentence or two; may be empty. Rich text (bold card names).</summary>
            public string Detail = "";
            /// <summary>Already-disclosed identity used only for commander decision typography.</summary>
            public string CommanderSubject;
            /// <summary>The card the question itself names, when Forge sends no card with it.</summary>
            public string Subject;
            /// <summary>Label of Forge's first button (OK = yes).</summary>
            public string Yes = "Yes";
            /// <summary>Label of Forge's second button (Cancel = no).</summary>
            public string No = "No";
        }

        /// <summary>
        /// Words a question. <paramref name="yes"/> / <paramref name="no"/> are Forge's button labels: when Forge
        /// already names the answers (Top / Bottom, Heads / Tails, Cast / Put into hand) they are kept; plain
        /// Yes / No are replaced by what the answer does where the question is known.
        /// </summary>
        public static Question Describe(string message, string yes = "Yes", string no = "No", string commanderName = null)
        {
            string text = Clean(message);
            var lines = text.Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0).ToList();
            string first = lines.Count > 0 ? lines[0] : "";
            string rest = string.Join(" ", lines.Skip(1));
            bool plain = IsPlain(yes) && IsPlain(no);
            var q = new Question { Yes = string.IsNullOrEmpty(yes) ? "Yes" : yes, No = string.IsNullOrEmpty(no) ? "No" : no };
            Match m;

            var named = Regex.Match(first, @"^(.+?): If a commander is in a graveyard or in exile", RegexOptions.IgnoreCase);
            if (named.Success)
                return Commander(named.Groups[1].Value);

            // --- Replacement effects: "Apply replacement effect of X?" / "... of X to Y?" + the effect's description.
            if ((m = Regex.Match(first, @"^Apply replacement effect of (.+?)(?: to (.+?))?\?$")).Success)
            {
                string source = m.Groups[1].Value, affected = m.Groups[2].Success ? m.Groups[2].Value : null;
                string effect = StripSource(rest, source);
                if ((m = Regex.Match(effect, @"\bDredge (\d+)", RegexOptions.IgnoreCase)).Success)
                {
                    string n = m.Groups[1].Value;
                    q.Title = "Draw or dredge?";
                    q.Detail = "Instead of drawing, you can mill " + n + " (put the top " + n + " cards of your library into your graveyard) and return <b>" + source + "</b> from your graveyard to your hand.";
                    if (plain) { q.Yes = "Dredge " + source; q.No = "Draw a card"; }
                    return q;
                }
                if (effect.IndexOf("command zone", System.StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    return Commander(affected ?? (source == "Commander Effect" ? commanderName : source));
                }
                q.Title = affected != null && affected != source ? "Apply " + source + " to " + affected + "?" : "Use " + source + "'s effect?";
                q.Detail = effect;
                if (plain) { q.Yes = "Use it"; q.No = "Don't use it"; }
                return q;
            }

            // --- The commander rule after it has already moved: "Helga, Skittish Seer: If a commander is in a graveyard
            // or in exile and that card was put into that zone since the last time state-based actions were checked,
            // its owner may put it into the command zone."
            if ((m = Regex.Match(first, @"^(.+?): If a commander .*command zone", RegexOptions.IgnoreCase)).Success)
                return Commander(m.Groups[1].Value.Trim());

            // --- "May" triggers: "Use triggered ability of X?" + "(trigger description)" + "Attacker: / Triggered by:".
            if ((m = Regex.Match(first, @"^Use triggered ability of (.+?)\?$")).Success)
            {
                string source = m.Groups[1].Value;
                var extra = lines.Skip(1).Where(l => l.StartsWith("Attacker:") || l.StartsWith("Triggered by:")).ToList();
                string description = string.Join(" ", lines.Skip(1).Where(l => !extra.Contains(l)));
                if (description.StartsWith("(") && description.EndsWith(")")) description = description.Substring(1, description.Length - 2);
                string effect = StripSource(description, source), detail = effect;
                if (Regex.IsMatch(effect, @"\bMiracle\b", RegexOptions.IgnoreCase))
                {
                    q.Title = "Use " + source + "'s miracle?";
                    q.Detail = "It's the first card you drew this turn, so you can reveal it and cast it now for its miracle cost.";
                    if (plain) { q.Yes = "Reveal and cast"; q.No = "Keep in hand"; }
                    return q;
                }
                if (Regex.IsMatch(effect, @"\bmadness\b", RegexOptions.IgnoreCase))
                {
                    q.Title = "Cast " + source + " with madness?";
                    q.Detail = "You discarded it, so you can cast it now for its madness cost. If you don't, it goes to your graveyard.";
                    if (plain) { q.Yes = "Cast it"; q.No = "Put in graveyard"; }
                    return q;
                }
                q.Title = "Use " + source + "'s ability?";
                q.Detail = detail + (extra.Count > 0 ? (detail.Length > 0 ? "\n" : "") + string.Join("  ·  ", extra) : "");
                if (plain) { q.Yes = "Use it"; q.No = "Skip it"; }
                return q;
            }

            // --- Discover: cast it free, or put it into your hand (Forge names the buttons).
            if ((m = Regex.Match(first, @"^Do you want to cast (.+?) without paying its mana cost or put it into your hand\?$")).Success)
            {
                q.Title = "Cast " + m.Groups[1].Value + " for free?";
                q.Detail = "Or put it into your hand instead.";
                if (plain) { q.Yes = "Cast it"; q.No = "Put into hand"; }
                return q;
            }

            // --- Free casts (cascade, "you may cast it without paying its mana cost").
            if ((m = Regex.Match(first, @"^Do you want to (?:play|cast) (.+?) without paying its mana cost(.*)\?$")).Success)
            {
                q.Title = "Cast " + m.Groups[1].Value + " for free?";
                q.Detail = Join(m.Groups[2].Value.Trim(), rest);
                if (plain) { q.Yes = "Cast it"; q.No = "Don't cast it"; }
                return q;
            }
            if ((m = Regex.Match(first, @"^Do you want to (play|cast) (.+?)( transformed)?\?$")).Success)
            {
                string verb = m.Groups[1].Value;
                q.Title = Cap(verb) + " " + m.Groups[2].Value + m.Groups[3].Value + "?";
                q.Detail = rest;
                if (plain) { q.Yes = Cap(verb) + " it"; q.No = "Don't " + verb + " it"; }
                return q;
            }

            // --- Optional payments (shock lands, echo, ward, "unless you pay"): "Do you want to pay 2 life?"
            if ((m = Regex.Match(first, @"^Do you want to pay (\d+) life\?$")).Success)
            {
                q.Title = "Pay " + m.Groups[1].Value + " life?";
                q.Detail = rest;
                if (plain) { q.Yes = "Pay " + m.Groups[1].Value + " life"; q.No = "Don't pay"; }
                return q;
            }
            if ((m = Regex.Match(first, @"^Do you want to pay (?:Echo )?(.+?)\??$")).Success && first.StartsWith("Do you want to pay"))
            {
                bool echo = first.StartsWith("Do you want to pay Echo");
                q.Title = (echo ? "Pay echo " : "Pay ") + m.Groups[1].Value.TrimEnd('?') + "?";
                q.Detail = echo && rest.Length == 0 ? "If you don't, you sacrifice it." : rest;
                if (plain) { q.Yes = "Pay"; q.No = "Don't pay"; }
                return q;
            }

            // --- Top or bottom of your library (Forge names the buttons itself).
            if ((m = Regex.Match(first, @"^Put (.+?) on the top or bottom of your library\?$")).Success)
            {
                q.Title = "Top or bottom?";
                q.Detail = "Put <b>" + m.Groups[1].Value + "</b> on the top or the bottom of your library.";
                if (q.Yes == "Top") q.Yes = "Top of library";
                if (q.No == "Bottom") q.No = "Bottom of library";
                return q;
            }

            // --- "Sol Ring - Would you like to put this card on the top of its owner's library rather than in the graveyard?"
            if ((m = Regex.Match(first, @"^(.{2,60}?) - (Would you like .+)$")).Success)
            {
                q.Subject = m.Groups[1].Value;
                q.Title = m.Groups[2].Value;
                q.Detail = rest;
                if (q.Yes == "Top" && Regex.IsMatch(q.Title, @"^Would you like to put this card on the top of its owner's library rather than in the graveyard\?$"))
                {
                    q.Title = "Where does it go?";
                    q.Yes = "Top of library";
                }
                return q;
            }

            // --- Any other "Do you want to X?": ask "X?" with the first letter raised.
            if ((m = Regex.Match(first, @"^Do you want to (.+)$")).Success)
            {
                q.Title = Cap(m.Groups[1].Value);
                q.Detail = rest;
                return q;
            }

            // --- Unknown: Forge's text, cleaned. A "Card - what it does" first line is the detail, not the title.
            if (lines.Count > 1 && Regex.IsMatch(first, @"^[^.?]{2,60}? - ") && !first.EndsWith("?"))
            {
                q.Title = lines.Last();
                q.Detail = string.Join(" ", lines.Take(lines.Count - 1));
                return q;
            }
            q.Title = first;
            q.Detail = rest;
            return q;
        }

        /// <summary>Forge's text without card ids ("Thug (57)"), Windows line ends, and debug brackets.</summary>
        public static string Clean(string message)
        {
            if (string.IsNullOrEmpty(message)) return "";
            string t = message.Replace("\r", "");
            t = Regex.Replace(t, @" \(\d+\)", "");
            t = Regex.Replace(t, @"\s*\[[^\]]*\]", "");
            return t.Trim();
        }

        /// <summary>True for Forge's default answers, which say nothing about what happens.</summary>
        static bool IsPlain(string label) => string.IsNullOrEmpty(label) || label == "Yes" || label == "No" || label == "OK" || label == "Cancel";

        /// <summary>"Golgari Thug - Dredge 4" → "Dredge 4": the card is already named in the title.</summary>
        static string StripSource(string effect, string source)
        {
            if (string.IsNullOrEmpty(effect)) return "";
            if (effect.StartsWith(source + " - ")) return effect.Substring(source.Length + 3).Trim();
            return effect.Trim();
        }

        static string Cap(string s) => string.IsNullOrEmpty(s) ? s : char.ToUpperInvariant(s[0]) + s.Substring(1);

        static string Join(string a, string b) => a.Length == 0 ? b : b.Length == 0 ? a : a + " " + b;
    }
}
