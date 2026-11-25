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
            if ((b - a).magnitude < 30) return;
            // A wide faint pass for the glow, then the ribbon itself.
            Ribbon(layer, a, b, new Color(color.r, color.g, color.b, color.a * 0.22f), 16, 40);
            Ribbon(layer, a, b, color, 5, 15);
        }

        static void Ribbon(RectTransform layer, Vector2 a, Vector2 b, Color color, float startWidth, float endWidth)
        {
            var go = Ui.Rect(layer, "Arrow").gameObject;
            go.AddComponent<CanvasRenderer>(); // not added automatically for a custom Graphic created from code
            var g = go.AddComponent<ArrowGraphic>();
            Ui.Stretch(g.rectTransform);
            g.raycastTarget = false;
            g.color = color;
            g.Set(a, b, startWidth, endWidth);
        }
    }

    /// <summary>A curved arrow mesh: a bezier ribbon widening toward a big head, fading in from its source.</summary>
    public sealed class ArrowGraphic : MaskableGraphic
    {
        Vector2 from, to;
        float startWidth, endWidth;

        public void Set(Vector2 a, Vector2 b, float w0, float w1)
        {
            from = a; to = b; startWidth = w0; endWidth = w1;
            SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            Vector2 d = to - from;
            float length = d.magnitude;
            if (length < 1) return;
            Vector2 normal = new Vector2(-d.y, d.x) / length;
            Vector2 control = (from + to) / 2 + normal * length * 0.16f;
            float headLength = Mathf.Min(endWidth * 2.4f, length * 0.35f);
            float tEnd = 1 - headLength / length;
            const int segments = 28;
            for (int i = 0; i <= segments; i++)
            {
                float t = tEnd * i / segments, k = i / (float)segments;
                Vector2 p = Point(t, control), side = Perp(Tangent(t, control));
                float half = Mathf.Lerp(startWidth, endWidth, k) / 2;
                var c = color;
                c.a *= Mathf.Lerp(0.25f, 1f, Mathf.SmoothStep(0, 1, k));
                vh.AddVert(p + side * half, c, Vector2.zero);
                vh.AddVert(p - side * half, c, Vector2.zero);
                if (i > 0)
                {
                    int v = i * 2;
                    vh.AddTriangle(v - 2, v - 1, v);
                    vh.AddTriangle(v - 1, v + 1, v);
                }
            }
            Vector2 baseCentre = Point(tEnd, control), dir = (to - baseCentre).normalized, across = Perp(dir);
            int h = vh.currentVertCount;
            vh.AddVert(baseCentre + across * endWidth * 1.25f, color, Vector2.zero);
            vh.AddVert(baseCentre - across * endWidth * 1.25f, color, Vector2.zero);
            vh.AddVert(to, color, Vector2.zero);
            vh.AddTriangle(h, h + 1, h + 2);
        }

        Vector2 Point(float t, Vector2 c) => (1 - t) * (1 - t) * from + 2 * (1 - t) * t * c + t * t * to;
        Vector2 Tangent(float t, Vector2 c) => (2 * (1 - t) * (c - from) + 2 * t * (to - c)).normalized;
        static Vector2 Perp(Vector2 v) => new Vector2(-v.y, v.x);
    }
}
