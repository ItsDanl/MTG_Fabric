using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace MTGFabric.UI
{
    // The backdrop remains responsible for dismiss/priority. This sheet is decoration only.
    internal static class SecondaryPopupChrome
    {
        internal static RectTransform Backplate(RectTransform root, string name, float x0, float y0, float x1, float y1)
        {
            var plate = PopupSurface.Style(Ui.Panel(root, name, Theme.Panel, false));
            return Ui.Anchor(plate.rectTransform, x0, y0, x1, y1);
        }

        // A fixed viewport, not fixed text: accessibility scaling/long lines can grow the content.
        internal static TextMeshProUGUI ReadingPane(Transform parent, string name, string copy, float size, Color ink,
                                                    TextAlignmentOptions align, out RectTransform viewport)
        {
            var content = Ui.ScrollList(parent, name, out var scroll);
            viewport = scroll.viewport;
            viewport.GetComponent<Image>().color = Color.clear;
            var column = content.GetComponent<VerticalLayoutGroup>();
            column.padding = new RectOffset(0, 0, 0, 0);
            var words = Ui.Text(content, copy, size, ink, align);
            words.textWrappingMode = TextWrappingModes.Normal;
            words.overflowMode = TextOverflowModes.Overflow;
            return words;
        }

        // Pointer-local coordinates relative to the canvas centre; flip near an edge, then clamp
        // for small windows so the last row doesn't end up offscreen.
        internal static Vector2 ContextOrigin(Vector2 pointer, Vector2 canvas, Vector2 menu)
        {
            var half = canvas * .5f;
            float x = pointer.x + menu.x > half.x - 6f ? pointer.x - menu.x : pointer.x;
            float y = pointer.y - menu.y < -half.y + 6f ? pointer.y + menu.y : pointer.y;
            return new Vector2(Mathf.Clamp(x, -half.x + 6f, Mathf.Max(-half.x + 6f, half.x - menu.x - 6f)),
                               Mathf.Clamp(y, Mathf.Min(half.y - 6f, -half.y + menu.y + 6f), half.y - 6f));
        }
    }
}
