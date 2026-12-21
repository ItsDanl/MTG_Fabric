using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace MTGFabric.UI
{
    /// <summary>
    /// "How do I…": every control and feature of the table on one page (Help button, or F1). Click anywhere or press
    /// Esc / F1 to close.
    /// </summary>
    public sealed class HelpOverlay
    {
        readonly RectTransform root;

        static readonly (string icon, string title, string text)[] Topics =
        {
            (Icons.Cards, "Look at a card", "Point at any card, line or chip: it shows large with its Oracle text and every keyword explained. Counters are the circles on a card's corner; point at one for its name."),
            (Icons.Cards, "Play a card", "Click a card in your hand or drag it up onto the table. Cards you can play now glow blue. Your commander plays the same way from its pedestal."),
            (Icons.Cards, "Reorder your hand", "Drag a card sideways within your hand."),
            (Icons.Tap, "Pay mana", "Pay pays for you (the gold-marked lands are what it would tap), or click lands yourself. Phyrexian mana: Pay 2 life. Esc cancels and untaps."),
            (Icons.Sword, "Attack", "Creatures that can attack carry a sword: click them, or press All attack. Drag one onto a player or planeswalker to choose whom it attacks. The main button then says Attack."),
            (Icons.Shield, "Block", "Creatures that can block carry a shield: drag one onto an attacker (or click the blocker, then the attacker)."),
            (Icons.Sun, "Stops (when you get to act)", "The ladder in the middle is the turn. Click the top half of a step to stop there on opponents' turns, the bottom half for your own turns. A dot shows where you stop."),
            (Icons.Hourglass, "Pass", "Space: pass / OK (the big button). Enter: pass the turn, stopping if an opponent acts; Shift+Enter: pass the turn even if they do. With 2+ spells on the stack, Pass stack passes until it is empty. While passing, a pill above the button says so: click it to stop."),
            (Icons.Cards, "Card art", "P while pointing at a card: pick the printing you want to see. It's used everywhere from then on (only on your screen)."),
            (Icons.Crown, "Full control", "Hold Ctrl: you get every chance to act while held. Ctrl+Shift: full control stays on until you press it again."),
            (Icons.Target, "Undo and cancel", "Z: undo (where the rules allow it). Esc: cancel what you started or close a popup; otherwise it opens the menu (concede, leave, quit, playing online)."),
            (Icons.Tombstone, "Graveyard, exile, library", "Click the chips next to a player to see their graveyard or exile. Searches and \"look at the top\" open as a picker."),
            (Icons.Scroll, "History", "The scroll at the top left: what everyone played, plus the game log (lands, combat, damage, life). Point at a line for the card."),
            (Icons.Player, "Emotes", "Click your own portrait: Hello, Good game, Nice, Thinking, Oops, Wow. Everyone at the table sees it by your portrait. The gear has Mute emotes."),
            (Icons.Cog, "Settings", "The gear: board views, Auto-pass (what stops your passing: spells, attacks, targeting...), concede, leave. The main menu has Settings for sound and opponent speed."),
        };

        public HelpOverlay(Transform parent)
        {
            var dim = Ui.Panel(parent, "Help", new Color(0.01f, 0.015f, 0.02f, 0.95f));
            root = Stage.Layer(Ui.Stretch(dim.rectTransform));
            Juice.Appear(root.gameObject);
            Ui.Clickable(dim.gameObject, Hide);
            var title = Ui.Text(root, "HOW TO PLAY", 34, Theme.Gold, TextAlignmentOptions.Center);
            if (Theme.Display != null) title.font = Theme.Display;
            title.characterSpacing = 8;
            Ui.Anchor(title.rectTransform, 0.1f, 0.88f, 0.9f, 0.96f);
            Ui.Flourishes(title, 220);
            var grid = Ui.ScrollList(root, "Topics", out var scroll);
            var viewport = Ui.Anchor(scroll.viewport, .06f, .075f, .94f, .86f);
            viewport.GetComponent<Image>().color = Color.clear;
            UnityEngine.Object.DestroyImmediate(grid.GetComponent<VerticalLayoutGroup>());
            var g = grid.gameObject.AddComponent<GridLayoutGroup>();
            g.cellSize = new Vector2(500, 182);
            g.spacing = new Vector2(16, 10);
            g.childAlignment = TextAnchor.UpperCenter;
            foreach (var (icon, head, text) in Topics)
            {
                var card = PopupSurface.Style(Ui.Panel(grid, head, Theme.Panel, false)).rectTransform;
                var i = Ui.Text(card, icon == Icons.Tap ? Icons.Mana(icon) : Icons.Game(icon), 30, Theme.Gold, TextAlignmentOptions.Center);
                i.rectTransform.anchorMin = new Vector2(0, 0);
                i.rectTransform.anchorMax = new Vector2(0, 1);
                i.rectTransform.pivot = new Vector2(0, 0.5f);
                i.rectTransform.sizeDelta = new Vector2(64, 0);
                var t = Ui.Text(card, "<b>" + head + "</b>\n<size=18><color=#CED9E3>" + text + "</color></size>", 17, Theme.Text, TextAlignmentOptions.MidlineLeft);
                Ui.Stretch(t.rectTransform, 68, 8, 14, 8);
            }
            Ui.CenterGrid(g, viewport);
            var hint = Ui.Text(root, "Click anywhere or press Esc to close  ·  F1 opens this page", 14, Theme.TextDim, TextAlignmentOptions.Center);
            Ui.Anchor(hint.rectTransform, 0.1f, 0.01f, 0.9f, 0.05f);
            root.gameObject.SetActive(false);
        }

        public bool IsOpen => root.gameObject.activeSelf;
        public RectTransform Root => root;

        public void Toggle()
        {
            root.gameObject.SetActive(!IsOpen);
            if (IsOpen) root.SetAsLastSibling();
        }

        public void Hide() => root.gameObject.SetActive(false);
    }
}
