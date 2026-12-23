using MTGFabric.Game;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace MTGFabric.UI
{
    /// <summary>
    /// "How do I…" in pictures: what each sign on the table means, drawn with the table's own signs, a few words under
    /// each, and the keys. Pointing at a picture tells the rest. Help button or F1; click anywhere or Esc to close.
    /// </summary>
    public sealed class HelpOverlay
    {
        const float Width = 1240, Height = 764, Pad = 48;
        readonly RectTransform root;

        public HelpOverlay(Transform parent)
        {
            var dim = Ui.Panel(parent, "Help", new Color(0, 0, 0, Stage.DimAlpha));
            root = Stage.Layer(Ui.Stretch(dim.rectTransform));
            Juice.Appear(root.gameObject);
            Ui.Clickable(dim.gameObject, Hide);

            var slab = MenuScreen.Slab(root, "How to play");
            slab.anchorMin = slab.anchorMax = slab.pivot = new Vector2(0.5f, 0.5f);
            slab.sizeDelta = new Vector2(Width, Height);
            var title = Ui.Text(slab, "How to play", 42, Flat.Ivory, TextAlignmentOptions.MidlineLeft, "Title");
            if (Theme.Display != null) title.font = Theme.Display;
            Put(title.rectTransform, Pad, 28, 700, 60);

            const float tile = (Width - 2 * Pad) / 4, row = 246;
            RectTransform Tile(int i, string words, string more)
            {
                var hit = Ui.Panel(slab, "Help " + words, Color.clear);
                Put(hit.rectTransform, Pad + i % 4 * tile, 100 + i / 4 * row, tile, row - 8);
                Tooltip.Attach(hit, "<b>" + words + "</b>\n<color=#D6CEBF>" + more + "</color>");
                var t = Ui.Text(hit.transform, words, 23, Flat.Ivory, TextAlignmentOptions.Top, "Words");
                Put(t.rectTransform, 6, 176, tile - 12, 60);
                var picture = Ui.Rect(hit.transform, "Picture");
                picture.anchorMin = picture.anchorMax = new Vector2(0.5f, 1);
                picture.anchoredPosition = new Vector2(0, -92);
                return picture;
            }

            var play = Tile(0, "Green: play it", "Click a card in your hand or drag it onto the table. Your commander is played the same way, from its place by the buttons.");
            Card(play, -34, 0, 6, Icons.Game(Icons.Shield), CardHighlight.None);
            Card(play, 30, 6, -6, Icons.Game(Icons.Sword), CardHighlight.Playable);
            var pick = Tile(1, "Blue: choose it, white: chosen", "Everything you may choose for this question is lit blue: cards and players. What you chose is lit white. Click it again to take it back.");
            Card(pick, 56, 0, 0, Icons.Game(Icons.Target), CardHighlight.Chosen, 0.9f);
            Card(pick, -56, 0, 0, Icons.Game(Icons.Target), CardHighlight.Selectable);
            var pay = Tile(2, "Orange: pays for it", "Pay taps the lands marked orange. Or click the lands you want to use yourself. Phyrexian mana: Pay 2 life. Esc takes it back.");
            Card(pay, 0, 0, 0, Icons.Mana(Icons.Tap), CardHighlight.AutoTap);
            var read = Tile(3, "Point to read", "Point at any card, line or sign to see it large. Pointing at a counter or a sign names it.");
            Card(read, -52, -30, 0, Icons.Game(Icons.Book), CardHighlight.None, 0.55f);
            Card(read, 30, 0, 0, Icons.Game(Icons.Book), CardHighlight.None, 1.1f);

            var attack = Tile(4, "Blade: it can attack", "Click it, or press All attack, and its blade turns orange. Drag it onto a player or planeswalker to choose whom it attacks.");
            Card(attack, 0, -22, 0, Icons.Game(Icons.Sword), CardHighlight.None, 0.9f, CombatMark.Attacking);
            var block = Tile(5, "Blocker first, then attacker", "A shield marks who can block. Both marks turn gold when they meet; an attacker still orange is not blocked.");
            Card(block, -46, -22, 0, Icons.Game(Icons.Shield), CardHighlight.None, 0.8f, CombatMark.Blocking);
            Card(block, 46, 22, 0, Icons.Game(Icons.Sword), CardHighlight.None, 0.8f, CombatMark.Blocked, true);
            var stop = Tile(6, "Dot above: stop on their turn, below: on yours", "The signs in the middle are the steps of a turn. Click the top half of one to stop there on opponents' turns, the bottom half for your own. The next step that stops for you shows its name.");
            Pip(stop, -62, Icons.Cards, -1);
            Pip(stop, 0, Icons.CrossedSwords, 0);
            Pip(stop, 62, Icons.MoonSun, 1);
            var pile = Tile(7, "Click a pile to look inside", "Graveyard and exile open as a page; what you can play from there is lit green.");
            for (int i = 0; i < 4; i++) Card(pile, i * 4 - 6, i * 4 - 6, 0, i == 3 ? Icons.Game(Icons.Tombstone) : "", CardHighlight.None);

            Flat.Rule(slab, 100 + 2 * row + 4, Width - 2 * Pad);
            var keys = new[]
            {
                ("Space", "OK, pass", "The big button."),
                ("Enter", "End turn", "It stops if an opponent does something. With Shift it doesn't."),
                ("Ctrl", "Full control", "While held you get every chance to act. Ctrl+Shift keeps it on."),
                ("Z", "Undo", "Where the rules allow it."),
                ("P", "Change art", "While pointing at a card: choose the printing you see."),
                ("Esc", "Cancel, menu", "Takes back what you started, closes a page, or opens the menu."),
            };
            float each = (Width - 2 * Pad) / keys.Length;
            for (int i = 0; i < keys.Length; i++)
            {
                var (key, does, more) = keys[i];
                var hit = Ui.Panel(slab, "Key " + key, Color.clear);
                Put(hit.rectTransform, Pad + i * each, Height - 160, each, 130);
                Tooltip.Attach(hit, "<b>" + key + "</b>\n<color=#D6CEBF>" + more + "</color>");
                var cap = Inlay.On(Ui.Panel(hit.transform, "Cap", Color.white, false), Inlay.Key, 7, 3);
                float wide = key.Length > 1 ? 104 : 58;
                Put(cap.rectTransform, (each - wide) / 2, 12, wide, 54);
                var letters = Ui.Text(cap.transform, key, 24, Flat.Ivory, TextAlignmentOptions.Center);
                letters.fontStyle = FontStyles.Bold;
                Ui.Stretch(letters.rectTransform);
                Put(Ui.Text(hit.transform, does, 21, Flat.Dim, TextAlignmentOptions.Top).rectTransform, 0, 78, each, 32);
            }
            root.gameObject.SetActive(false);
        }

        static void Put(RectTransform r, float x, float y, float w, float h)
        {
            r.anchorMin = r.anchorMax = r.pivot = new Vector2(0, 1);
            r.anchoredPosition = new Vector2(x, -y);
            r.sizeDelta = new Vector2(w, h);
        }

        /// <summary>A plain card with one sign on it, lit and marked exactly as on the table.</summary>
        static void Card(Transform parent, float x, float y, float turn, string sign, CardHighlight lit, float size = 1,
            CombatMark mark = CombatMark.None, bool facesDown = false)
        {
            float w = 92 * size, h = w * CardWidget.BaseHeight / CardWidget.BaseWidth;
            var card = Ui.Rect(parent, "Card");
            card.anchoredPosition = new Vector2(x, y);
            card.localRotation = Quaternion.Euler(0, 0, turn);
            if (mark != CombatMark.None)
            {
                var edge = Ui.Rect(card, "Mark").gameObject.AddComponent<EdgeMark>();
                edge.raycastTarget = false;
                CardWidget.PlaceMark(edge.rectTransform, h, facesDown);
                edge.Show(mark);
            }
            if (lit != CardHighlight.None)
            {
                var light = Ui.Panel(card, "Light", CardWidget.HighlightColor(lit), false);
                light.rectTransform.sizeDelta = new Vector2(w + 44, h + 44);
                EdgeLight.On(light, w * Ui.CardCorner, 22, 2.5f);
            }
            var rim = Ui.Panel(card, "Rim", Theme.Hex("#0B0E0D"), false);
            rim.sprite = Theme.CardRounded;
            rim.type = Image.Type.Sliced;
            rim.rectTransform.sizeDelta = new Vector2(w, h);
            if (sign.Length == 0) return; // lower in a pile: only its edge shows
            var face = Ui.Panel(rim.transform, "Face", Theme.Hex("#CFC5B1"), false);
            Ui.Anchor(face.rectTransform, 0.07f, 0.05f, 0.93f, 0.95f);
            var art = Ui.Panel(face.transform, "Art", Theme.Hex("#26352F"), false);
            Ui.Anchor(art.rectTransform, 0.07f, 0.42f, 0.93f, 0.86f);
            Ui.Stretch(Ui.Text(art.transform, sign, 38 * size, Flat.Ivory, TextAlignmentOptions.Center).rectTransform);
            for (int i = 0; i < 3; i++) // its name and rules, as lines
            {
                var line = Ui.Panel(face.transform, "Line", new Color(0.1f, 0.12f, 0.11f, 0.55f), false);
                float at = i == 0 ? 0.92f : i == 1 ? 0.29f : 0.17f;
                Ui.Anchor(line.rectTransform, 0.1f, at - 0.018f, i == 2 ? 0.62f : i == 0 ? 0.7f : 0.88f, at + 0.018f);
            }
        }

        static void Pip(Transform parent, float x, string sign, int stops)
        {
            var pip = Ui.Panel(parent, "Step", Theme.Hex("#1F2A26"), false);
            pip.sprite = Theme.Circle;
            pip.rectTransform.sizeDelta = Vector2.one * 54;
            pip.rectTransform.anchoredPosition = new Vector2(x, 0);
            Ui.Stretch(Ui.Text(pip.transform, Icons.Game(sign), 28, stops != 0 ? Flat.Ivory : Flat.Dim, TextAlignmentOptions.Center).rectTransform);
            if (stops == 0) return;
            var dot = Ui.Panel(pip.transform, "Dot", Color.white, false);
            dot.sprite = Theme.Circle;
            dot.rectTransform.sizeDelta = Vector2.one * 14;
            dot.rectTransform.anchoredPosition = new Vector2(20, 22 * stops);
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
