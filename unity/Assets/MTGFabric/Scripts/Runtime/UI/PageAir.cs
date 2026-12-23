using UnityEngine;
using UnityEngine.UI;

namespace MTGFabric.UI
{
    /// <summary>
    /// The air on the quieter pages: grains of dust in the light, layered between a page's ground and what lies on it. They drift,
    /// and shift a little against the mouse, near ones more than far ones. With reduced motion they hang still.
    /// </summary>
    public sealed class PageAir : MaskableGraphic
    {
        const int Grains = 110;
        static readonly Color32 Ivory = new Color32(255, 236, 200, 255), Jade = new Color32(120, 235, 180, 255);

        RectTransform picture; // a picture behind the page, which shifts as the farthest layer
        Vector2 look;

        /// <summary>Lies on whatever the page has so far; what is added later covers it.</summary>
        public static PageAir On(RectTransform page, RectTransform picture = null)
        {
            var air = Ui.Stretch(Ui.Rect(page, "Air")).gameObject.AddComponent<PageAir>();
            air.raycastTarget = false;
            air.picture = picture;
            if (picture != null) Ui.Stretch(picture, -24, -24, -24, -24); // room to shift without showing its edge
            return air;
        }

        public override Texture mainTexture => HallAir.Dot();

        void Update()
        {
            if (Anim.Reduced) { if (look != Vector2.zero) { look = Vector2.zero; Shift(); SetVerticesDirty(); } return; }
            var mouse = new Vector2(Mathf.Clamp01(Input.mousePosition.x / Mathf.Max(1, Screen.width)), Mathf.Clamp01(Input.mousePosition.y / Mathf.Max(1, Screen.height)));
            look = Vector2.Lerp(look, mouse * 2 - Vector2.one, Anim.Smooth(3.2f));
            Shift();
            SetVerticesDirty();
        }

        void Shift() { if (picture != null) picture.anchoredPosition = look * new Vector2(-16, -9); }

        static float Chance(int i, int salt) { float v = Mathf.Sin(i * 127.1f + salt * 311.7f) * 43758.547f; return v - Mathf.Floor(v); }

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            var r = rectTransform.rect;
            float time = Anim.Reduced ? 0 : Anim.Now % 3600;
            for (int i = 0; i < Grains; i++)
            {
                float near = Chance(i, 1); // 0 far away, 1 close to you
                near *= near;
                float x = Chance(i, 2) + time * Mathf.Lerp(.0016f, .006f, near) * (Chance(i, 3) - .3f) * 2 + .012f * Mathf.Sin(time * (.2f + .3f * Chance(i, 4)) + i);
                float y = Chance(i, 5) + time * Mathf.Lerp(.002f, .008f, near) * (Chance(i, 6) - .25f) + .010f * Mathf.Sin(time * (.17f + .3f * Chance(i, 7)) + 2 * i);
                x -= Mathf.Floor(x);
                y -= Mathf.Floor(y);
                float glint = .5f + .5f * Mathf.Sin(time * (.5f + 1.1f * Chance(i, 8)) + 7 * i); // it turns in the light
                float edge = Mathf.Clamp01(Mathf.Min(Mathf.Min(x, 1 - x), Mathf.Min(y, 1 - y)) * 14);
                float size = Mathf.Lerp(1.3f, 7, near); // the closest are out of focus: larger and fainter
                float alpha = Mathf.Lerp(.55f, .10f, Mathf.Sqrt(near)) * (.25f + .75f * glint * glint) * edge;
                var at = new Vector2(r.xMin + x * r.width, r.yMin + y * r.height) - look * Mathf.Lerp(3, 26, near);
                Color32 tint = Chance(i, 9) < .3f ? Jade : Ivory;
                tint.a = (byte)(255 * alpha * color.a);
                int n = mesh.currentVertCount;
                mesh.AddVert(at + new Vector2(-size, -size), tint, Vector2.zero);
                mesh.AddVert(at + new Vector2(-size, size), tint, Vector2.up);
                mesh.AddVert(at + new Vector2(size, size), tint, Vector2.one);
                mesh.AddVert(at + new Vector2(size, -size), tint, Vector2.right);
                mesh.AddTriangle(n, n + 1, n + 2);
                mesh.AddTriangle(n, n + 2, n + 3);
            }
        }
    }
}
