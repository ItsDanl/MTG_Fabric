using UnityEngine;
using UnityEngine.UI;

namespace MTGFabric.UI
{
    // One non-interactive mesh per decorated control. Rebuild only on layout or state changes.
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class MenuTrim : MaskableGraphic
    {
        public enum Style { Seal, Frame, Action, Rule, Current }
        Style style;
        static readonly Color Bronze = Theme.Hex("#3D7A62");
        static readonly Color Light = Theme.Hex("#F4EFE3");
        static readonly Color Jade = Theme.Hex("#83E7D5");

        public static MenuTrim Add(Transform parent, Style kind)
        {
            var rt = Ui.Stretch(Ui.Rect(parent, "Inlay " + kind));
            rt.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
            var trim = rt.gameObject.AddComponent<MenuTrim>();
            trim.style = kind;
            trim.raycastTarget = false;
            return trim;
        }

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            Rect rect = rectTransform.rect;
            float w = rect.width, h = rect.height;
            if (w < 2 || h < 2) return;
            Vector2 origin = rect.min;
            void Line(Vector2 a, Vector2 b, float width, Color start, Color end)
            {
                Vector2 d = Vector2.Perpendicular(b - a).normalized * (width / 2);
                int first = mesh.currentVertCount;
                mesh.AddVert(origin + a - d, start, Vector2.zero);
                mesh.AddVert(origin + a + d, start, Vector2.zero);
                mesh.AddVert(origin + b + d, end, Vector2.zero);
                mesh.AddVert(origin + b - d, end, Vector2.zero);
                mesh.AddTriangle(first, first + 1, first + 2);
                mesh.AddTriangle(first, first + 2, first + 3);
            }
            void Lozenge(Vector2 p, float x, float y, Color c)
            {
                Vector2 u = Vector2.up * y, r = Vector2.right * x;
                Line(p - r, p + u, 1.7f, Bronze, c);
                Line(p + u, p + r, 1.7f, c, Bronze);
                Line(p + r, p - u, 1.7f, Bronze, c);
                Line(p - u, p - r, 1.7f, c, Bronze);
            }

            var centre = new Vector2(w / 2, h / 2);
            if (style == Style.Seal)
            {
                float r = Mathf.Min(h * .39f, w * .19f);
                Vector2 Orbit(float i, float radius)
                {
                    float a = i * Mathf.PI / 48;
                    return centre + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * radius;
                }
                for (int i = 0; i < 96; ++i)
                {
                    if (i % 24 < 3 || i % 24 >= 21) continue;
                    Line(Orbit(i, r), Orbit(i + 1, r), 1.7f, Light, Bronze);
                    if (i % 3 == 0) Line(Orbit(i, r * 1.07f), Orbit(i, r * (i % 12 == 0 ? 1.23f : 1.14f)), 1.4f, Light, Bronze);
                }
                Lozenge(centre, r * 1.65f, r * .46f, Light);
                Lozenge(centre, r * .75f, r * 1.26f, Light);
                Lozenge(centre, r * .32f, r * .62f, Jade);
                Line(centre - Vector2.up * r * .32f, centre + Vector2.up * r * .32f, 4, Theme.PanelActive, Jade);
                for (int i = -1; i <= 1; i += 2)
                    Line(centre + Vector2.right * (r * 1.65f * i), centre + Vector2.right * (w * .48f * i), 1.5f, Light, Color.clear);
                return;
            }
            if (style == Style.Rule || style == Style.Current)
            {
                bool on = style == Style.Current;
                Vector2 mid = new Vector2(w / 2, 2);
                for (int i = -1; i <= 1; i += 2)
                    Line(mid + Vector2.right * (on ? 9 * i : 0), mid + Vector2.right * (w * .5f * i),
                        on ? 2 : 1, on ? Light : Bronze, Color.clear);
                if (on) Lozenge(mid, 9, 5, Jade);
                return;
            }
            if (style == Style.Action)
            {
                for (int i = -1; i <= 1; i += 2)
                {
                    var gem = centre + Vector2.right * (i * (w / 2 - 25));
                    Lozenge(gem, 6, 11, Light);
                    Line(gem - Vector2.up * 5, gem + Vector2.up * 5, 3, Bronze, Light);
                    for (int k = -1; k <= 1; k += 2)
                        Line(gem + Vector2.up * (12 * k), gem + new Vector2(-i * 11, k * (h / 2 - 8)), 1.5f, Light, Bronze);
                }
                return;
            }
            float cut = Mathf.Min(14, h * .21f);
            foreach (int sx in new[] { -1, 1 })
            foreach (int sy in new[] { -1, 1 })
            {
                Vector2 P(float x, float y) => new Vector2(sx > 0 ? x : w - x, sy > 0 ? y : h - y);
                Color edge = Bronze;
                Line(P(cut, 3), P(w / 2, 3), 1.5f, Light, edge);
                Line(P(3, cut), P(3, h / 2), 1.5f, Light, Bronze);
                Line(P(3, cut), P(cut, 3), 2, Bronze, Light);
                Line(P(6, cut + 5), P(cut + 5, 6), 1.5f, Light, Bronze);
                Line(P(cut + 5, 6), P(w * .32f, 6), 1, edge, Color.clear);
            }
        }
    }
}
