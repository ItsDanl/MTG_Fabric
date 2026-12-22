using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace MTGFabric.UI
{
    // The obsidian plate every popup stands on: paint only; no new input targets.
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
            Craft.Paint(button, primary ? Craft.Kind.Main : Craft.Kind.Quiet);
            var label = button.GetComponentInChildren<TextMeshProUGUI>();
            label.textWrappingMode = TextWrappingModes.Normal;
            label.enableAutoSizing = false;
        }
    }
}
