using System.Collections.Generic;
using System.Linq;
using MTGFabric.UI;
using NUnit.Framework;
using UnityEngine;

namespace MTGFabric.Tests
{
    /// <summary>
    /// The gameplay state tokens: readable on the table, never colour alone, and telling states apart. The Astral
    /// Table palette (M1.2) removed the two clashes the old colours had (Playable/Priority, Targeted/AutoTap).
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
                foreach (var bg in new[] { Theme.Background, Theme.Panel, Theme.PanelLight, Theme.PanelActive })
                    Assert.GreaterOrEqual(Contrast(Tokens.Main(s), bg), 3.0, $"{s} on {bg}");
        }

        static double[] Lab(Color c)
        {
            double Lin(float v) => v <= 0.04045 ? v / 12.92 : System.Math.Pow((v + 0.055) / 1.055, 2.4);
            double r = Lin(c.r), g = Lin(c.g), b = Lin(c.b);
            double x = (0.4124 * r + 0.3576 * g + 0.1805 * b) / 0.95047, y = 0.2126 * r + 0.7152 * g + 0.0722 * b,
                z = (0.0193 * r + 0.1192 * g + 0.9505 * b) / 1.08883;
            double F(double t) => t > 0.008856 ? System.Math.Pow(t, 1.0 / 3) : 7.787 * t + 16.0 / 116;
            return new[] { 116 * F(y) - 16, 500 * (F(x) - F(y)), 200 * (F(y) - F(z)) };
        }

        /// <summary>
        /// Every two states differ visibly (CIELAB distance at least 15). The closest Astral pairs, LegalTarget/Blocking
        /// (15.3) and Selected/Blocking (17.6), also differ by icon; a colour-vision preset (M1.3e) must keep them apart.
        /// </summary>
        [Test]
        public void StatesAreDistinct()
        {
            var states = Tokens.All.ToList();
            var clashes = new List<string>();
            for (int i = 0; i < states.Count; i++)
                for (int j = i + 1; j < states.Count; j++)
                {
                    double[] a = Lab(Tokens.Main(states[i])), b = Lab(Tokens.Main(states[j]));
                    double d = System.Math.Sqrt((a[0] - b[0]) * (a[0] - b[0]) + (a[1] - b[1]) * (a[1] - b[1]) + (a[2] - b[2]) * (a[2] - b[2]));
                    if (d < 15) clashes.Add($"{states[i]} / {states[j]} ({d:0.0})");
                }
            Assert.IsEmpty(clashes, string.Join("\n", clashes));
        }

        /// <summary>Text reads at 4.5:1 on every surface.</summary>
        [Test]
        public void TextIsReadableOnEverySurface()
        {
            foreach (var text in new[] { Theme.Text, Theme.TextDim })
                foreach (var bg in new[] { Theme.Background, Theme.Panel, Theme.PanelLight, Theme.PanelActive })
                    Assert.GreaterOrEqual(Contrast(text, bg), 4.5, $"{text} on {bg}");
            Assert.GreaterOrEqual(Contrast(Theme.OnGold, Theme.Accent), 4.5, "dark text on gold");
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
