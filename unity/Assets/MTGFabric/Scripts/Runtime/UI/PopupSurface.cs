using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace MTGFabric.UI
{
    // A popup's sheet and its answers. Paint only; no new input targets.
    internal static class PopupSurface
    {
        internal static Image Style(Image plate)
        {
            if (plate == null) return null;
            Ui.Round(plate);
            Surface.Panel(plate, Attention.Quiet);
            return plate;
        }

        internal static void Action(Button button, bool primary)
        {
            Metalwork.Apply(button, primary ? Metalwork.Finish.Gold : Metalwork.Finish.Steel);
            var label = button.GetComponentInChildren<TextMeshProUGUI>();
            label.color = primary ? Theme.OnGold : Theme.Text;
            label.fontStyle = FontStyles.Bold;
            label.characterSpacing = 0;
            label.textWrappingMode = TextWrappingModes.Normal;
            label.enableAutoSizing = false;
        }
    }
}
