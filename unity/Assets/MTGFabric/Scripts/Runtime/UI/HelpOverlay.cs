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
            (Icons.Sword, "Attack", "Creatures that can attack carry a jade shard on their front edge: click them, or press All attack. An attacker's shard turns orange. Drag one onto a player or planeswalker to choose whom it attacks."),
            (Icons.Shield, "Block", "Creatures that can block carry a jade crescent: click one, then the attacker it blocks (or drag it there). Both marks turn gold; an attacker still orange is unblocked."),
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
            var dim = Ui.Panel(parent, "Help", new Color(0.01f, 0.013f, 0.012f, 0.95f));
            root = Stage.Layer(Ui.Stretch(dim.rectTransform));
            Juice.Appear(root.gameObject);
            Ui.Clickable(dim.gameObject, Hide);
            // STRUCTURE: the topics grouped by what you are doing, in three columns read left to right: the cards,
            // acting on your turn, the rest of the table. Flat rows with an icon and a hairline between them.
            var title = Ui.Text(root, "HOW TO PLAY", 34, Theme.Text, TextAlignmentOptions.BottomLeft);
            if (Theme.Display != null) title.font = Theme.Display;
            title.characterSpacing = 8;
            Ui.Anchor(title.rectTransform, 0.06f, 0.9f, 0.94f, 0.96f);
            var rule = Ui.Panel(root, "Rule", new Color(Theme.Gold.r, Theme.Gold.g, Theme.Gold.b, 0.45f), false).rectTransform;
            Ui.Anchor(rule, 0.06f, 0.893f, 0.94f, 0.893f);
            rule.sizeDelta = new Vector2(0, 1);
            var groups = new[] { ("CARDS", new[] { 0, 1, 2, 8 }), ("ON YOUR TURN", new[] { 3, 4, 5, 6, 7, 9, 10 }), ("THE TABLE", new[] { 11, 12, 13, 14 }) };
            for (int c = 0; c < groups.Length; c++)
            {
                var (name, topics) = groups[c];
                var col = Ui.Rect(root, "Topics " + name);
                Ui.Anchor(col, 0.06f + c * 0.3f, 0.07f, 0.06f + c * 0.3f + 0.28f, 0.87f);
                var v = Ui.VCol(col, 0, 0);
                v.childForceExpandHeight = false;
                var head = Ui.Text(col, name, 14, Theme.Gold, TextAlignmentOptions.BottomLeft, "Heading");
                head.characterSpacing = 6;
                head.fontStyle = FontStyles.Bold;
                Ui.Size(head, -1, 32);
                foreach (int k in topics)
                {
                    var (icon, topic, text) = Topics[k];
                    var row = Ui.Rect(col, topic);
                    var t = Ui.Text(row, "<b>" + topic + "</b>\n<size=14><color=#D6CEBF>" + text + "</color></size>", 17, Theme.Text, TextAlignmentOptions.TopLeft);
                    float h = t.GetPreferredValues(t.text, 0.28f * 1920 - 50, 0).y + 18;
                    Ui.Size(row, -1, h);
                    Ui.Stretch(t.rectTransform, 44, 9, 0, 9);
                    var i = Ui.Text(row, icon == Icons.Tap ? Icons.Mana(icon) : Icons.Game(icon), 22, Theme.Gold, TextAlignmentOptions.TopLeft);
                    Ui.Stretch(i.rectTransform, 4, 9, 0, 9);
                    var line = Ui.Panel(row, "Line", new Color(1, 1, 1, 0.08f), false).rectTransform;
                    Ui.Anchor(line, 0, 0, 1, 0);
                    line.sizeDelta = new Vector2(0, 1);
                }
            }
            var hint = Ui.Text(root, "Click anywhere or press Esc to close  ·  F1 opens this page", 14, Theme.TextDim, TextAlignmentOptions.Left);
            Ui.Anchor(hint.rectTransform, 0.06f, 0.01f, 0.94f, 0.05f);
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
