using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace MTGFabric.UI
{
    /// <summary>
    /// The Esc menu: a short column of buttons in the middle of the screen, over everything. What it offers depends
    /// on where you are (the app fills it in): in a game Resume, Auto-pass, Concede, Leave game, Quit; on the menus
    /// Resume, Playing online, Quit. Buttons that end something you're in (leave, concede, quit mid-game) ask once.
    /// Esc or a click outside closes it.
    /// </summary>
    public sealed class EscapeMenu
    {
        public enum Kind { Normal, Primary, Danger }

        public struct Item
        {
            public string Label;
            public Action Action;
            public Kind Kind;
            /// <summary>Non-null: ask this first ("Leave the game?"), with the item's label as the yes.</summary>
            public string Confirm;

            public Item(string label, Action action, Kind kind = Kind.Normal, string confirm = null)
            {
                Label = label; Action = action; Kind = kind; Confirm = confirm;
            }
        }

        const float Width = 380;
        static EscapeMenu current;
        static int closedFrame = -1;

        /// <summary>
        /// True while the Esc menu or the online help is open, and on the frame one of them closed: other screens leave
        /// the keyboard alone then (so the Esc that closed the menu doesn't also cancel a spell or close the deck).
        /// </summary>
        public static bool HasKeyboard => (current != null && current.IsOpen) || OnlineHelp.IsOpen || Time.frameCount == closedFrame;

        public static void MarkClosed() => closedFrame = Time.frameCount;
        readonly RectTransform root, panel, list;
        readonly TextMeshProUGUI title;

        public EscapeMenu(Transform canvas)
        {
            var backdrop = Ui.Panel(canvas, "Escape Menu", new Color(0, 0, 0, 0.6f));
            root = Stage.Layer(Ui.Stretch(backdrop.rectTransform), 90); // over toasts (70), under the card preview (100)
            Ui.Clickable(backdrop.gameObject, Close);

            var box = Ui.Round(Ui.Panel(root, "Panel", new Color(0.06f, 0.08f, 0.11f, 0.97f)));
            Ui.Clickable(box.gameObject, () => { }); // a click on the panel itself doesn't close it
            var edge = box.gameObject.AddComponent<Outline>();
            edge.effectColor = new Color(Theme.Gold.r, Theme.Gold.g, Theme.Gold.b, 0.5f);
            edge.effectDistance = new Vector2(1, -1);
            panel = box.rectTransform;
            panel.anchorMin = panel.anchorMax = panel.pivot = new Vector2(0.5f, 0.5f);
            var col = Ui.VCol(panel, 10, 24);
            col.childAlignment = TextAnchor.UpperCenter;
            col.childForceExpandHeight = false;
            panel.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            panel.sizeDelta = new Vector2(Width, 0);

            title = Ui.Text(panel, "MENU", 26, Theme.Gold, TextAlignmentOptions.Center);
            if (Theme.Display != null) title.font = Theme.Display;
            title.characterSpacing = 8;
            Ui.Size(title, -1, 48);
            Ui.Flourishes(title, 90, 16);
            Ui.Ornament(panel, 22);
            list = Ui.Rect(panel, "Buttons");
            var v = Ui.VCol(list, 10, 0);
            v.childForceExpandHeight = false;

            Juice.Appear(root.gameObject);
            root.gameObject.SetActive(false);
            current = this;
        }

        public bool IsOpen => root.gameObject.activeSelf;

        public void Open(string heading, IList<Item> items)
        {
            root.gameObject.SetActive(true);
            root.SetAsLastSibling();
            Show(heading, items);
            Sfx.Play("open");
        }

        public void Close()
        {
            if (!IsOpen) return;
            root.gameObject.SetActive(false);
            MarkClosed();
        }

        void Show(string heading, IList<Item> items)
        {
            title.text = heading;
            Ui.Clear(list);
            foreach (var item in items)
            {
                var it = item;
                var b = Ui.Button(list, it.Label, () =>
                {
                    if (it.Confirm != null) AskFirst(heading, items, it);
                    else { Close(); it.Action?.Invoke(); }
                }, 20, it.Label);
                Style(b, it.Kind);
            }
            LayoutRebuilder.ForceRebuildLayoutImmediate(panel);
        }

        /// <summary>"Leave the game?": the item's own label confirms, Back returns to the list.</summary>
        void AskFirst(string heading, IList<Item> items, Item it)
        {
            title.text = it.Confirm;
            Ui.Clear(list);
            Style(Ui.Button(list, it.Label, () => { Close(); it.Action?.Invoke(); }, 20, "Confirm"), it.Kind == Kind.Normal ? Kind.Primary : it.Kind);
            Style(Ui.Button(list, "Back", () => Show(heading, items), 20, "Back"), Kind.Normal);
            LayoutRebuilder.ForceRebuildLayoutImmediate(panel);
        }

        static void Style(Button b, Kind kind)
        {
            Ui.Size(b, Width - 48, 50);
            if (kind == Kind.Primary) Ui.Primary(b);
            else
            {
                Theme.Ghost(b);
                if (kind == Kind.Danger)
                {
                    var label = b.GetComponentInChildren<TextMeshProUGUI>();
                    if (label != null) label.color = Theme.Danger;
                }
            }
        }
    }
}
