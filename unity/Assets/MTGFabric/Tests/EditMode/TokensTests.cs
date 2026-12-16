using System.Collections.Generic;
using System.Linq;
using MTGFabric.UI;
using NUnit.Framework;
using UnityEngine;

namespace MTGFabric.Tests
{
    /// <summary>
    /// The gameplay state tokens: readable on the table, never colour alone, and telling states apart. Known clashes
    /// in today's colours are listed, not hidden: the palette work (M1.2) must remove them.
    /// </summary>
    public class TokensTests
    {
        static double Luminance(Color c)
        {
            double Lin(float v) => v <= 0.03928 ? v / 12.92 : System.Math.Pow((v + 0.055) / 1.055, 2.4);
            return 0.2126 * Lin(c.r) + 0.7152 * Lin(c.g) + 0.0722 * Lin(c.b);
        }

        static double Contrast(Color a, Color b)
        {
            double la = Luminance(a), lb = Luminance(b);
            return (System.Math.Max(la, lb) + 0.05) / (System.Math.Min(la, lb) + 0.05);
        }

        [Test]
        public void EveryStateHasAnIconAndALabel()
        {
            foreach (var s in Tokens.All)
            {
                Assert.IsNotEmpty(Tokens.Of(s).Icon, s.ToString());
                Assert.IsNotEmpty(Tokens.Of(s).Label, s.ToString());
            }
        }

        /// <summary>WCAG non-text contrast (3:1) against the table background and panels; Unavailable is meant to recede.</summary>
        [Test]
        public void StatesStandOutFromTheTable()
        {
            foreach (var s in Tokens.All.Where(s => s != UiState.Unavailable))
                foreach (var bg in new[] { Theme.Background, Theme.Panel })
                    Assert.GreaterOrEqual(Contrast(Tokens.Main(s), bg), 3.0, $"{s} on {bg}");
        }

        /// <summary>
        /// Pairs that look the same today (Euclidean RGB distance under 0.15). Kept as they are in M1.1 (no colour
        /// changes); M1.2 must separate them, then this list shrinks to nothing.
        /// </summary>
        static readonly HashSet<(UiState, UiState)> KnownClashes = new HashSet<(UiState, UiState)>
        {
            (UiState.Playable, UiState.Priority),   // sky blue border vs sky blue priority glow
            (UiState.Targeted, UiState.AutoTap),    // stack target arrows and auto-tap marks share one amber
        };

        [Test]
        public void StatesAreDistinctExceptKnownClashes()
        {
            var states = Tokens.All.ToList();
            var clashes = new List<string>();
            for (int i = 0; i < states.Count; i++)
                for (int j = i + 1; j < states.Count; j++)
                {
                    Color a = Tokens.Main(states[i]), b = Tokens.Main(states[j]);
                    float d = Mathf.Sqrt((a.r - b.r) * (a.r - b.r) + (a.g - b.g) * (a.g - b.g) + (a.b - b.b) * (a.b - b.b));
                    bool known = KnownClashes.Contains((states[i], states[j])) || KnownClashes.Contains((states[j], states[i]));
                    if (d < 0.15f && !known) clashes.Add($"{states[i]} / {states[j]} ({d:0.00})");
                    if (d >= 0.15f && known) clashes.Add($"{states[i]} / {states[j]} no longer clash: remove from KnownClashes");
                }
            Assert.IsEmpty(clashes, string.Join("\n", clashes));
        }

        [Test]
        public void OverlappingStates_TheQuestionBeingAskedWins()
        {
            Assert.AreEqual(UiState.Selected, Tokens.Strongest(new[] { UiState.Playable, UiState.Selected, UiState.Attacking }));
            Assert.AreEqual(UiState.LegalTarget, Tokens.Strongest(new[] { UiState.Blocking, UiState.LegalTarget }));
            Assert.AreEqual(UiState.Attacking, Tokens.Strongest(new[] { UiState.Playable, UiState.Attacking }));
        }

        [Test]
        public void HighlightsUseTheTokens()
        {
            Assert.AreEqual(Tokens.Main(UiState.Playable), CardWidget.HighlightColor(MTGFabric.Game.CardHighlight.Playable));
            Assert.AreEqual(Tokens.Main(UiState.LegalTarget), CardWidget.HighlightColor(MTGFabric.Game.CardHighlight.Selectable));
            Assert.AreEqual(Tokens.Main(UiState.Selected), CardWidget.HighlightColor(MTGFabric.Game.CardHighlight.Chosen));
            Assert.AreEqual(Tokens.Main(UiState.AutoTap), CardWidget.HighlightColor(MTGFabric.Game.CardHighlight.AutoTap));
        }
    }
}
