using System.Collections.Generic;
using UnityEngine;

namespace MTGFabric.UI
{
    /// <summary>What a card, player or object is right now, as the table shows it. Several can hold at once.</summary>
    public enum UiState { Playable, LegalTarget, Selected, Targeted, Priority, ActiveTurn, Attacking, Blocking, AutoTap, Unavailable }

    /// <summary>
    /// How one state looks: <see cref="Main"/> for outlines, arrows and text, <see cref="Fill"/> for solid shapes
    /// (medallions, badges), <see cref="Glow"/> for light on the table. Never colour alone: every state also has an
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
    /// and motion scales. The values are the colours the table already used, gathered unchanged; a new palette (M1.2)
    /// changes them here. Cosmetic themes must not change what a state means, only how it is drawn.
    /// </summary>
    public static class Tokens
    {
        static readonly Dictionary<UiState, StateStyle> States = new Dictionary<UiState, StateStyle>
        {
            // Card border sky blue (was CardWidget.HighlightColor).
            [UiState.Playable] = new StateStyle(Theme.Hex("#7FD8FF"), Theme.Hex("#7FD8FF"), new Color(0.5f, 0.85f, 1f, 0.6f), Icons.Sun, "Playable"),
            // Rose: a valid pick or target (was Theme.Selectable).
            [UiState.LegalTarget] = new StateStyle(Theme.Hex("#F43F5E"), Theme.Hex("#F43F5E"), new Color(0.96f, 0.25f, 0.37f, 0.6f), Icons.Target, "Can target"),
            // Gold: already chosen (was CardWidget's Chosen border).
            [UiState.Selected] = new StateStyle(Theme.Hex("#E8B85A"), Theme.Hex("#E8B85A"), new Color(0.91f, 0.72f, 0.35f, 0.6f), Icons.Target, "Chosen"),
            // Amber: what a spell or ability on the stack targets (was TableScreen.TargetArrow).
            [UiState.Targeted] = new StateStyle(new Color(0.96f, 0.62f, 0.04f, 0.9f), new Color(0.96f, 0.62f, 0.04f), new Color(0.96f, 0.62f, 0.04f, 0.35f), Icons.Target, "Targeted"),
            // Sky blue: who may act now (was TableScreen.PriorityColor); not gold (whose turn) nor rose (targets).
            [UiState.Priority] = new StateStyle(new Color(0.49f, 0.83f, 0.99f), new Color(0.49f, 0.83f, 0.99f), new Color(0.49f, 0.83f, 0.99f, 0.35f), Icons.Hourglass, "Priority"),
            // Teal: your turn (was Theme.Accent on the turn badge and phase strip).
            [UiState.ActiveTurn] = new StateStyle(Theme.Hex("#6DD9CB"), Theme.Hex("#6DD9CB"), new Color(0.43f, 0.85f, 0.8f, 0.35f), Icons.Crown, "Active turn"),
            // Red-orange (arrow), deep red (medallion), orange light (was TableScreen.AttackArrow, CardWidget medal and glow).
            [UiState.Attacking] = new StateStyle(new Color(1f, 0.42f, 0.24f, 0.95f), Theme.Hex("#B83A2E"), new Color(1f, 0.38f, 0.18f, 0.8f), Icons.Sword, "Attacking"),
            // Steel blue (arrow), blue (medallion), blue light (was TableScreen.BlockArrow, CardWidget medal and glow).
            [UiState.Blocking] = new StateStyle(new Color(0.45f, 0.68f, 1f, 0.95f), Theme.Hex("#2F6FB8"), new Color(0.3f, 0.6f, 1f, 0.75f), Icons.Shield, "Blocking"),
            // Amber: Auto would tap it (was Theme.AutoTap).
            [UiState.AutoTap] = new StateStyle(Theme.Hex("#F59E0B"), Theme.Hex("#F59E0B"), new Color(0.96f, 0.62f, 0.04f, 0.5f), Icons.Tap, "Auto-tap"),
            // Grey steel: not available now (was Theme.Steel on idle pips).
            [UiState.Unavailable] = new StateStyle(Theme.Hex("#3A4452"), Theme.Hex("#3A4452"), Color.clear, Icons.Hourglass, "Unavailable"),
        };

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
