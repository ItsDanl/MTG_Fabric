using UnityEngine;
using UnityEngine.UI;

namespace MTGFabric.UI
{
    /// <summary>Straight arrows drawn on an overlay layer (targets, attacks, blocks). Purely visual: no raycasts.</summary>
    public sealed class Arrows
    {
        readonly RectTransform layer, dragLayer;

        public Arrows(RectTransform layer)
        {
            this.layer = Ui.Stretch(Ui.Rect(layer, "State"));
            dragLayer = Ui.Stretch(Ui.Rect(layer, "Drag"));
        }

        public void Clear() => Ui.Clear(layer);

        /// <summary>The arrow that follows the pointer while dragging a card.</summary>
        public void DrawDrag(RectTransform from, Vector2 screenPoint, Camera cam)
        {
            Ui.Clear(dragLayer);
            var target = Ui.Rect(dragLayer, "Pointer");
            RectTransformUtility.ScreenPointToLocalPointInRectangle(dragLayer, screenPoint, cam, out var local);
            target.anchorMin = target.anchorMax = new Vector2(0.5f, 0.5f);
            target.anchoredPosition = local;
            Draw(from, target, new Color(1f, 0.85f, 0.3f, 0.95f), dragLayer);
        }

        public void ClearDrag() => Ui.Clear(dragLayer);

        /// <summary>Draws an arrow between two UI elements (from their centres, stopping short of the target).</summary>
        public void Draw(RectTransform from, RectTransform to, Color color) => Draw(from, to, color, layer);

        void Draw(RectTransform from, RectTransform to, Color color, RectTransform layer)
        {
            if (from == null || to == null) return;
            Vector2 a = layer.InverseTransformPoint(from.TransformPoint(from.rect.center));
            Vector2 b = layer.InverseTransformPoint(to.TransformPoint(to.rect.center));
            Vector2 d = b - a;
            float length = d.magnitude;
            if (length < 20) return;
            b = a + d * ((length - 18) / length); // stop just before the target so the head stays visible
            float angle = Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg;

            var line = Ui.Panel(layer, "Arrow", color, false);
            line.rectTransform.pivot = new Vector2(0, 0.5f);
            line.rectTransform.anchorMin = line.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
            line.rectTransform.sizeDelta = new Vector2((b - a).magnitude, 5);
            line.rectTransform.anchoredPosition = a;
            line.rectTransform.localRotation = Quaternion.Euler(0, 0, angle);

            var head = Ui.Panel(layer, "Head", color, false);
            head.rectTransform.anchorMin = head.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
            head.rectTransform.sizeDelta = new Vector2(16, 16);
            head.rectTransform.anchoredPosition = b;
            head.rectTransform.localRotation = Quaternion.Euler(0, 0, angle + 45);
        }
    }
}
