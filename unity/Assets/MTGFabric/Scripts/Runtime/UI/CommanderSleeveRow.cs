using System;
using MTGFabric.Game;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace MTGFabric.UI
{
    /// <summary>Install-local library art, not hidden card customization or opponent equipment.</summary>
    public static class CommanderSleeveRow
    {
        public const string Search = "commander your local library sleeve sleeves card back compass tideweave preview reset default";

        public static void Bind(RectTransform row, CommanderSleeveChoice profile, Action changed)
        {
            var title = Ui.Text(row, "Your library sleeve", 22, Theme.Text, TextAlignmentOptions.MidlineLeft);
            title.fontStyle = FontStyles.Bold;
            var header = Ui.Anchor(title.rectTransform, 0, .62f, .4f, 1);
            header.offsetMin = new Vector2(20, 0);
            header.offsetMax = new Vector2(-8, -10);
            var scope = Ui.Text(row, "", 18, Theme.TextDim, TextAlignmentOptions.TopLeft, "Scope");
            var body = Ui.Anchor(scope.rectTransform, 0, 0, .4f, .62f);
            body.offsetMin = new Vector2(20, 10);
            body.offsetMax = new Vector2(-8, 0);

            Button compass = null, tide = null;
            Button Tile(string name, string id, float left, float right)
            {
                var button = Ui.Button(row, "", () => Choose(id), 18, "Equip " + name);
                var frame = Ui.Anchor((RectTransform)button.transform, left, 0, right, 1);
                frame.offsetMin = new Vector2(9, 12);
                frame.offsetMax = new Vector2(-9, -12);
                var label = Ui.Anchor(button.GetComponentInChildren<TextMeshProUGUI>(true).rectTransform, 0, 0, 1, 0);
                label.offsetMin = new Vector2(5, 4);
                label.offsetMax = new Vector2(-5, 44);
                var preview = Ui.Panel(frame, "Preview", Color.white, false);
                preview.sprite = CommanderSleeveArt.For(id);
                preview.preserveAspect = true;
                Ui.Stretch(preview.rectTransform, 8, 46, 8, 8);
                return button;
            }

            compass = Tile("Compass", CommanderSleeveChoice.Compass, .4f, .7f);
            tide = Tile("Tideweave", CommanderSleeveChoice.Tideweave, .7f, 1);
            Refresh();

            void Style(Button button, string text, bool equipped)
            {
                var label = button.GetComponentInChildren<TextMeshProUGUI>(true);
                label.text = text;
                label.fontStyle = equipped ? FontStyles.Bold : FontStyles.Normal;
                label.color = equipped ? Theme.Gold : Theme.Text;
                button.GetComponent<Image>().color = equipped ? Theme.PanelActive : Theme.Background;
            }

            const string Uncertain = "Couldn't verify the saved sleeve.\nChoose again to retry.";

            void Refresh()
            {
                bool alternate = profile.Selected == CommanderSleeveChoice.Tideweave;
                scope.text = profile.SaveUncertain ? Uncertain : "Commander, 3+ players.\nOnly you see this on your library.";
                Style(compass, alternate ? "Reset to Compass" : "Compass equipped", !alternate);
                Style(tide, alternate ? "Tideweave equipped" : "Tideweave", alternate);
            }

            void Choose(string id)
            {
                if (!row.gameObject.activeInHierarchy) return;
                var key = id == CommanderSleeveChoice.Compass ? compass : tide;
                if (key == null || !key.isActiveAndEnabled || !key.IsInteractable()) return;
                if (!profile.TryEquip(id))
                {
                    scope.text = profile.SaveUncertain ? Uncertain : "Couldn't save this sleeve.\nYour equipped sleeve is unchanged.";
                    return;
                }
                Refresh();
                changed?.Invoke();
            }
        }
    }
}
