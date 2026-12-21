using System;
using MTGFabric.Game;
using UnityEngine;
using UnityEngine.UI;

namespace MTGFabric.UI
{
    // A thin painted edge, not another rectangular lamp. The centre is hollow; the printed face
    // determines its outline. No per-frame work, materials, targets, or layout slots.
    internal static class CommanderDockContour
    {
        const int Size = 40, Border = 13;
        const float Feather = 4f, Radius = 6f;
        static Sprite sprite;

        internal static void Add(Transform turn, float width, float height, CardHighlight state)
        {
            // Selection and legal targets already have a brighter dedicated rim. Never double it.
            if (!NeedsRim(state)) return;
            var ink = state == CardHighlight.None
                ? new Color(.86f, .72f, .44f, .62f) : CardWidget.HighlightColor(state);
            var rim = Ui.Panel(turn, "Command card rim", ink, false);
            if (sprite == null)
            {
                var texture = new Texture2D(Size, Size, TextureFormat.RGBA32, false)
                    { name = "Command card edge", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
                texture.SetPixels32(Pixels());
                texture.Apply(false, true);
                sprite = Sprite.Create(texture, new Rect(0, 0, Size, Size), Vector2.one * .5f, 100, 0,
                    SpriteMeshType.FullRect, new Vector4(Border, Border, Border, Border));
            }
            rim.sprite = sprite;
            rim.type = Image.Type.Sliced;
            rim.fillCenter = false;
            float unit = Unit(width);
            rim.pixelsPerUnitMultiplier = 1f / unit;
            rim.rectTransform.sizeDelta = new Vector2(width, height) + Vector2.one * (2f * Feather * unit);
        }

        static bool NeedsRim(CardHighlight state) =>
            state == CardHighlight.None || state == CardHighlight.Playable || state == CardHighlight.AutoTap;
        // Same 4.5% corner radius as the actual printed face at normal and partner sizes.
        static float Unit(float width) => (width * .045f) / Radius;

        internal static Color32[] Pixels()
        {
            var result = new Color32[Size * Size];
            float straight = Size * .5f - Feather - Radius;
            for (int y = 0; y < Size; ++y)
            for (int x = 0; x < Size; ++x)
            {
                double dx = Math.Abs(x + .5 - Size * .5) - straight;
                double dy = Math.Abs(y + .5 - Size * .5) - straight;
                double ax = Math.Max(0, dx), ay = Math.Max(0, dy);
                double d = Math.Sqrt(ax * ax + ay * ay) + Math.Min(Math.Max(dx, dy), 0) - Radius;
                // A soft four-texel exterior and a one-texel overlap with the antialiased art edge.
                double outside = Math.Max(0, Math.Min(1, 1 - Math.Max(0, d) / Feather));
                double inside = Math.Max(0, Math.Min(1, d + 1.5));
                result[y * Size + x] = new Color32(255, 255, 255, (byte)(255 * outside * outside * inside));
            }
            return result;
        }
    }
}
