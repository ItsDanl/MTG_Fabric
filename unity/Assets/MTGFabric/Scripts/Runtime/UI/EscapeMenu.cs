using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace MTGFabric.UI
{
    /// <summary>
    /// The Esc menu is a right-edge sheet over the current screen. What it offers depends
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

        const float Width = 460;
        static EscapeMenu current;
        static int closedFrame = -1;

        /// <summary>
        /// True while the Esc menu, the online help or an invite is open, and on the frame one of them closed: other screens leave
        /// the keyboard alone then (so the Esc that closed the menu doesn't also cancel a spell or close the deck).
        /// </summary>
        public static bool HasKeyboard => (current != null && current.IsOpen) || OnlineHelp.IsOpen || InviteCard.IsOpen || Time.frameCount == closedFrame;

        public static void MarkClosed() => closedFrame = Time.frameCount;
        readonly RectTransform root, panel, list, exits;
        readonly TextMeshProUGUI question;
        readonly Image divider;
        readonly TextMeshProUGUI title;

        public EscapeMenu(Transform canvas)
        {
            var backdrop = Ui.Panel(canvas, "Escape Menu", new Color(0, 0, 0, 0.6f));
            root = Stage.Layer(Ui.Stretch(backdrop.rectTransform), 90); // over toasts (70), under the card preview (100)
            Ui.Clickable(backdrop.gameObject, Close);

            // STRUCTURE (ECLIPSE): a flat sheet docked on the right edge, full height, like the decision column it
            // covers: the menu's name top-left over a hairline, the ways back into play first, and anything that
            // ends the game (Danger) set apart at the foot, so it is never the next thing under the pointer.
            var box = Ui.Panel(root, "Panel", new Color(0.035f, 0.042f, 0.039f, 0.98f));
            Ui.Clickable(box.gameObject, () => { }); // a click on the panel itself doesn't close it
            panel = box.rectTransform;
            Ui.Anchor(panel, 1, 0, 1, 1);
            panel.pivot = new Vector2(1, 0.5f);
            panel.sizeDelta = new Vector2(Width, 0);
            panel.anchoredPosition = Vector2.zero;
            var edge = Ui.Panel(panel, "Edge", new Color(Theme.Gold.r, Theme.Gold.g, Theme.Gold.b, 0.55f), false).rectTransform;
            Ui.Anchor(edge, 0, 0, 0, 1);
            edge.sizeDelta = new Vector2(2, 0);
            edge.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
            var col = Ui.VCol(panel, 10, 24);
            col.childAlignment = TextAnchor.UpperLeft;
            col.childForceExpandHeight = false;
            col.padding.top = 48;
            col.padding.bottom = 44;

            title = Ui.Text(panel, "MENU", 30, Theme.Text, TextAlignmentOptions.BottomLeft);
            if (Theme.Display != null) title.font = Theme.Display;
            title.characterSpacing = 1;
            title.richText = false;
            Ui.Size(title, -1, 48);
            var rule = Ui.Panel(panel, "Rule", new Color(Theme.Gold.r, Theme.Gold.g, Theme.Gold.b, 0.45f), false);
            Ui.Size(rule, -1, 1);
            question = Ui.Text(panel, "", 22, Theme.Text, TextAlignmentOptions.MidlineLeft, "Question");
            question.richText = false;
            Ui.Size(question, -1, 112);
            list = Ui.Rect(panel, "Buttons");
            var v = Ui.VCol(list, 10, 0);
            v.childForceExpandHeight = false;

            Ui.Size(Ui.Rect(panel, "Space"), -1, 32, -1, 1);
            divider = Ui.Panel(panel, "Exit rule", new Color(Theme.Danger.r, Theme.Danger.g, Theme.Danger.b, 0.45f), false);
            Ui.Size(divider, -1, 1);
            exits = Ui.Rect(panel, "Exit actions");
            Ui.VCol(exits, 10, 0);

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
            SetHeading(heading);
            question.gameObject.SetActive(false);
            divider.gameObject.SetActive(true);
            Ui.Clear(list);
            Ui.Clear(exits);
            foreach (var item in items)
            {
                var it = item;
                var b = Ui.Button(it.Kind == Kind.Danger ? exits : list, it.Label, () =>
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
            question.text = it.Confirm;
            question.gameObject.SetActive(true);
            divider.gameObject.SetActive(false);
            Ui.Clear(list);
            Ui.Clear(exits);
            // Move confirmation away from the original exit button so a double-click cannot accept it.
            Style(Ui.Button(list, it.Label, () => { Close(); it.Action?.Invoke(); }, 20, "Confirm"), it.Kind == Kind.Normal ? Kind.Primary : it.Kind);
            Style(Ui.Button(list, "Back", () => Show(heading, items), 20, "Back"), Kind.Normal);
            LayoutRebuilder.ForceRebuildLayoutImmediate(panel);
        }

        void SetHeading(string heading)
        {
            title.text = heading;
            Ui.Size(title, -1, Mathf.Max(48f, Mathf.Ceil(title.GetPreferredValues(heading, Width - 48, 0).y) + 10));
        }

        static void Style(Button b, Kind kind)
        {
            Ui.Size(b, Width - 48, 58);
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
