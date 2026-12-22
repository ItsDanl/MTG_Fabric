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
            // The same obsidian slab as the menus: solid stone with one thin worked edge.
            Flat.Textured(plate, Flat.PanelColor);
            plate.material = null;
            var edge = Ui.GetOrAdd<Outline>(plate.gameObject);
            edge.effectColor = Theme.Hex("#46524D");
            edge.effectDistance = new Vector2(1, -1);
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
