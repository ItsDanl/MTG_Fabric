using System;
using MTGFabric.Game;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace MTGFabric.UI
{
    public static class CommanderHeroIconRow
    {
        public const string Search = "commander local hero badge icon avatar mascot owl pin plain preview reset default";

        public static void Bind(RectTransform row, CommanderHeroIconChoice profile, Action changed)
        {
            var title = Ui.Text(row, "Hero badge icon", 22, Theme.Text, TextAlignmentOptions.MidlineLeft);
            title.fontStyle = FontStyles.Bold;
            var head = Ui.Anchor(title.rectTransform, 0, .61f, .4f, 1);
            head.offsetMin = new Vector2(20, 0);
            head.offsetMax = new Vector2(-8, -8);
            var hint = Ui.Text(row, "", 18, Theme.TextDim, TextAlignmentOptions.TopLeft, "Scope");
            var body = Ui.Anchor(hint.rectTransform, 0, 0, .4f, .61f);
            body.offsetMin = new Vector2(20, 8);
            body.offsetMax = new Vector2(-8, 0);

            Button plain = null, owl = null;
            plain = Tile("Plain", CommanderHeroIconChoice.Plain, .4f, .7f);
            owl = Tile("Owl", CommanderHeroIconChoice.Owl, .7f, 1);
            Refresh();

            Button Tile(string title, string id, float left, float right)
            {
                var button = Ui.Button(row, "", null, 18, "Equip " + title);
                button.onClick.AddListener(() => Choose(button, id));
                var frame = Ui.Anchor((RectTransform)button.transform, left, 0, right, 1);
                frame.offsetMin = new Vector2(9, 12);
                frame.offsetMax = new Vector2(-9, -12);
                var label = Ui.Anchor(button.GetComponentInChildren<TextMeshProUGUI>(true).rectTransform, 0, 0, 1, 0);
                label.offsetMin = new Vector2(6, 4);
                label.offsetMax = new Vector2(-6, 40);

                // Same pin and same size as the table. No session or live identity needed.
                var plate = Ui.Round(Ui.Panel(frame, "Preview", Theme.Panel, false)).rectTransform;
                plate.anchorMin = plate.anchorMax = new Vector2(.5f, .67f);
                plate.sizeDelta = new Vector2(100, 34);
                var name = Ui.Text(plate, "You", 24, Theme.Text, TextAlignmentOptions.MidlineLeft, "Seat name");
                name.fontStyle = FontStyles.Bold;
                Ui.Stretch(name.rectTransform, 8, 0, 0, 0);
                if (id == CommanderHeroIconChoice.Owl) CommanderHeroIcon.Pin(Ui.Anchor(Ui.Rect(plate, "Badge"), 0, 0, 1, 1, 4));
                return button;
            }

            void Style(Button button, string caption, bool selected)
            {
                var label = button.transform.Find("Label").GetComponent<TextMeshProUGUI>();
                label.text = caption;
                label.color = selected ? Theme.Gold : Theme.Text;
                label.fontStyle = selected ? FontStyles.Bold : FontStyles.Normal;
                button.GetComponent<Image>().color = selected ? Theme.PanelActive : Theme.Background;
            }

            void Refresh()
            {
                bool picked = profile.Selected == CommanderHeroIconChoice.Owl;
                hint.text = "Commander, 3+ players.\nOnly visible to you.";
                Style(plain, picked ? "Reset to Plain" : "Plain equipped", !picked);
                Style(owl, picked ? "Owl equipped" : "Owl", picked);
            }

            void Choose(Button button, string id)
            {
                if (button == null || !button.isActiveAndEnabled || !button.IsInteractable()) return;
                bool different = profile.Selected != id;
                if (!profile.TryEquip(id))
                {
                    hint.text = "Couldn't save the icon.\nYour selection is unchanged.";
                    return;
                }
                Refresh();
                if (different) changed?.Invoke();
            }
        }
    }
}
