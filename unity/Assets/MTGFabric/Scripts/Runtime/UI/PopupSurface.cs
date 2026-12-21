using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace MTGFabric.UI
{
    // Eclipse obsidian plate with a jade seam (Theme colours): paint only; no new input targets.
    internal static class PopupSurface
    {
        internal static Image Style(Image plate)
        {
            if (plate == null) return null;
            Ui.Round(plate);
            plate.color = Theme.Panel;
            CommanderUiMaterial.Apply(plate, inset: 8);
            if (plate.transform.Find("Popup seam") == null)
            {
                var edge = Ui.Panel(plate.transform, "Popup seam", Theme.GoldDeep, false);
                edge.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
                Ui.Anchor(edge.rectTransform, 0, 1, 1, 1);
                edge.rectTransform.offsetMin = new Vector2(18, -3);
                edge.rectTransform.offsetMax = new Vector2(-18, -1);
            }
            return plate;
        }

        internal static void Action(Button button, bool primary)
        {
            var face = button.GetComponent<Image>();
            face.color = primary ? Theme.Accent : Theme.PanelActive;
            CommanderUiMaterial.Apply(face, inset: 5);
            var label = button.GetComponentInChildren<TextMeshProUGUI>();
            label.color = primary ? Theme.OnGold : Theme.Text;
            label.fontStyle = FontStyles.Bold;
            label.characterSpacing = 0;
            label.textWrappingMode = TextWrappingModes.Normal;
            label.enableAutoSizing = false;
        }
    }
}
