using System.Collections.Generic;
using UnityEngine;

namespace MTGFabric.UI
{
    /// <summary>What a card, player or object is right now, as the table shows it. Several can hold at once.</summary>
    public enum UiState { Playable, LegalTarget, Selected, Targeted, Priority, ActiveTurn, Attacking, Blocking, AutoTap, Unavailable }

    /// <summary>
    /// How one state looks: <see cref="Main"/> for outlines, arrows and text, <see cref="Fill"/> for a faint tint behind
    /// something, <see cref="Glow"/> for light on the table. Never colour alone: every state also has an
    /// <see cref="Icon"/> and a <see cref="Label"/> (design system: pair every essential colour with text, icon or shape).
    /// </summary>
    public readonly struct StateStyle
    {
        public readonly Color Main, Fill, Glow;
        public readonly string Icon, Label;
        public StateStyle(Color main, Color fill, Color glow, string icon, string label)
        {
            Main = main; Fill = fill; Glow = glow; Icon = icon; Label = label;
        }
    }

    /// <summary>
    /// The design tokens (M1.1): one place for the meaning of each gameplay colour, plus the spacing, radius, type
    /// and motion scales. The values are the Astral Table palette (M1.2). Cosmetic themes must not change what a state means, only how it is drawn.
    /// </summary>
    public static class Tokens
    {
        // Astral Table state colours (M1.2, agreed with ChatGPT 2026-12-16). Fill is the main colour at 12%, glow at 30%:
        // supporting light only, never the sole sign of a state.
        static readonly Dictionary<UiState, StateStyle> States = new Dictionary<UiState, StateStyle>
        {
            [UiState.Playable] = Make("#4FDBA0", Icons.Sun, "Playable"),          // mint: you can play or use it
            [UiState.LegalTarget] = Make("#46AEFF", Icons.Target, "Can target"),   // sky blue: a valid pick or target
            [UiState.Selected] = Make("#FFF6E2", Icons.Target, "Chosen"),          // ivory: already chosen, like a chosen button
            [UiState.Targeted] = Make("#FF5F8F", Icons.Target, "Targeted"),       // rose: what a spell on the stack affects
            [UiState.Priority] = Make("#4FD8EC", Icons.Hourglass, "Priority"),     // cyan: who may act now
            [UiState.ActiveTurn] = Make("#F0BE4E", Icons.Crown, "Active turn"),    // gold: whose turn it is
            [UiState.Attacking] = Make("#F4584C", Icons.Sword, "Attacking"),       // coral red
            [UiState.Blocking] = Make("#7F9DFF", Icons.Shield, "Blocking"),        // periwinkle
            [UiState.AutoTap] = Make("#F7963E", Icons.Tap, "Auto-tap"),            // amber: Auto would tap it
            [UiState.Unavailable] = Make("#9A9FA8", Icons.Hourglass, "Unavailable"),
        };

        static StateStyle Make(string hex, string icon, string label)
        {
            var c = Theme.Hex(hex);
            return new StateStyle(c, new Color(c.r, c.g, c.b, 0.12f), new Color(c.r, c.g, c.b, 0.30f), icon, label);
        }

        public static StateStyle Of(UiState s) => States[s];
        public static Color Main(UiState s) => States[s].Main;
        public static IEnumerable<UiState> All => States.Keys;

        /// <summary>
        /// Several states at once (a chosen attacker that is also a legal target...): the one drawn as the outline.
        /// The others still show their icons. Order: what you are being asked about first.
        /// </summary>
        public static UiState Strongest(IEnumerable<UiState> states)
        {
            UiState best = UiState.Unavailable;
            int bestRank = int.MaxValue;
            foreach (var s in states)
            {
                int r = System.Array.IndexOf(Precedence, s);
                if (r >= 0 && r < bestRank) { best = s; bestRank = r; }
            }
            return best;
        }

        static readonly UiState[] Precedence =
        {
            UiState.Selected, UiState.LegalTarget, UiState.Attacking, UiState.Blocking, UiState.Targeted,
            UiState.AutoTap, UiState.Playable, UiState.Priority, UiState.ActiveTurn, UiState.Unavailable,
        };

        // Scales from the design system (candidates; validate in Unity before locking).
        public static class Space { public const float XS = 4, S = 8, M = 12, L = 16, XL = 24, XXL = 32, XXXL = 48; }
        public static class Radius { public const float S = 4, M = 8, L = 12; }
        public static class Type { public const float Caption = 12, Small = 14, Body = 16, Lead = 20, Title = 24, Heading = 32, Display = 48; }
        /// <summary>Motion durations in seconds; reduced motion shortens them, never locks input.</summary>
        public static class Motion { public const float Hover = 0.12f, Tap = 0.18f, Advance = 0.25f, Impact = 0.35f, Spell = 0.45f, Mass = 0.65f, Commander = 1.5f; }
    }
}
