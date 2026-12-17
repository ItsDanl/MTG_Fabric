using UnityEngine;
using UnityEngine.UI;

namespace MTGFabric.UI
{
    /// <summary>Optional fine grain for a flat Commander seat plate or lobby tile. The plate keeps its own fill.</summary>
    public static class CommanderUiMaterial
    {
        public const string GrainResource = "Mats/CommanderEnamel";
        const string Layer = "Commander Enamel Grain";
        const float Opacity = 0.04f;
        const int TileSize = 64;

        static Sprite sharedGrain;
        static bool loaded;

        static Sprite SharedGrain
        {
            get
            {
                if (!loaded)
                {
                    sharedGrain = Resources.Load<Sprite>(GrainResource);
                    if (!CanRepeat(sharedGrain)) sharedGrain = CreateBrushedSwatch();
                    loaded = true;
                }
                return sharedGrain;
            }
        }

        /// <summary>
        /// Add or update a quiet, non-interactive grain behind a plate's content. Use on flat fills,
        /// not tiny badges; inset must cover the existing cut corners. A null swatch uses the shared
        /// authored or built-in tile. An incompatible explicit swatch leaves the plate unchanged.
        /// </summary>
        public static Image Apply(Image plate, Sprite swatch = null, float inset = 6f)
        {
            if (plate == null) return null;
            var grain = Find(plate);
            if (swatch == null) swatch = SharedGrain;
            if (!CanRepeat(swatch))
            {
                if (grain != null) grain.enabled = false;
                return null;
            }

            if (grain == null)
            {
                grain = Ui.Panel(plate.transform, Layer, Color.clear, false);
                grain.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
                grain.transform.SetAsFirstSibling();
                grain.type = Image.Type.Tiled;
            }

            // Keep the texture below the content and inside the existing edge, without a new mask.
            inset = float.IsNaN(inset) || float.IsInfinity(inset) ? 6f : Mathf.Max(2f, inset);
            var box = grain.rectTransform;
            if (box.anchorMin != Vector2.zero || box.anchorMax != Vector2.one ||
                box.offsetMin != Vector2.one * inset || box.offsetMax != -Vector2.one * inset)
                Ui.Stretch(box, inset, inset, inset, inset);
            if (grain.sprite != swatch) grain.sprite = swatch;
            grain.color = new Color(1f, 1f, 1f, Opacity * Mathf.Clamp01(plate.color.a));
            grain.enabled = true;
            return grain;
        }

        // Match Log text stays on the original flat fill, darkened only by the existing
        // shared tile. Preserve its rounded edge and do not use the bright lobby finish.
        internal static Image ApplyMatchLog(Image plate)
        {
            var grain = Apply(plate, inset: 10f);
            if (grain != null) grain.color = MatchLogTint(plate.color.a);
            return grain;
        }

        static Color MatchLogTint(float fillAlpha) => new Color(0f, 0f, 0f, .12f * Mathf.Clamp01(fillAlpha));

        /// <summary>Hide the decoration without touching the plate's visuals or interactions.</summary>
        public static void Clear(Image plate)
        {
            if (plate == null) return;
            var grain = Find(plate);
            if (grain != null) grain.enabled = false;
        }

        static Sprite CreateBrushedSwatch()
        {
            var tex = new Texture2D(TileSize, TileSize, TextureFormat.RGBA32, false)
            {
                name = "Commander Matte Grain Tile",
                wrapMode = TextureWrapMode.Repeat,
                filterMode = FilterMode.Bilinear,
                hideFlags = HideFlags.HideAndDontSave
            };
            tex.SetPixels32(BrushedPixels());
            tex.Apply(false, true);
            var swatch = Sprite.Create(tex, new Rect(0, 0, TileSize, TileSize), Vector2.one * 0.5f,
                100f, 0, SpriteMeshType.FullRect);
            swatch.name = "Commander Matte Grain";
            swatch.hideFlags = HideFlags.HideAndDontSave;
            return swatch;
        }

        static Color32[] BrushedPixels()
        {
            var pixels = new Color32[TileSize * TileSize];
            for (int y = 0; y < TileSize; y++)
                for (int x = 0; x < TileSize; x++)
                {
                    // Uneven micro-grain, not a highlight gradient: packed horizontal samples make
                    // short scratches and vertical neighbors keep them from looking like stripes.
                    int brush = (Noise(x - 2, y) + 2 * Noise(x - 1, y) + 3 * Noise(x, y)
                        + 2 * Noise(x + 1, y) + Noise(x + 2, y)) / 9;
                    int grain = (6 * brush + Noise(x, y - 1) + Noise(x, y + 1)) / 8;
                    int alpha = Mathf.Clamp(63 + (grain - 127) * 17 / 10, 8, 175);
                    pixels[y * TileSize + x] = new Color32(210, 210, 210, (byte)alpha);
                }
            return pixels;
        }

        static int Noise(int x, int y)
        {
            // Mask both axes before hashing, so sample neighbors wrap smoothly on the tile edges.
            unchecked
            {
                const int mask = TileSize - 1;
                uint bits = (uint)((x & mask) | ((y & mask) * TileSize)) + 0x9E3779B9u;
                bits = (bits ^ (bits >> 16)) * 0x21F0AAADu;
                bits = (bits ^ (bits >> 15)) * 0x735A2D97u;
                return (int)((bits ^ (bits >> 15)) & 255);
            }
        }

        static Image Find(Image plate)
        {
            var child = plate.transform.Find(Layer);
            return child != null ? child.GetComponent<Image>() : null;
        }

        static bool CanRepeat(Sprite swatch)
        {
            if (swatch == null || swatch.packed || swatch.border != Vector4.zero) return false;
            var tex = swatch.texture;
            if (tex == null || tex.wrapModeU != TextureWrapMode.Repeat || tex.wrapModeV != TextureWrapMode.Repeat)
                return false;
            // A full, unpacked, borderless repeat tile is the one-quad path in uGUI. Reject all other
            // inputs rather than accidentally building hundreds of quads for every roster tile.
            Rect r = swatch.rect;
            return r.x == 0f && r.y == 0f && r.width == tex.width && r.height == tex.height;
        }
    }
}
