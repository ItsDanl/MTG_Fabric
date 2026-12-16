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

        static Sprite sharedGrain;
        static bool loaded;

        static Sprite SharedGrain
        {
            get
            {
                if (!loaded)
                {
                    sharedGrain = Resources.Load<Sprite>(GrainResource);
                    loaded = true;
                }
                return sharedGrain;
            }
        }

        /// <summary>
        /// Add or update a quiet, non-interactive grain behind a plate's content. Use on flat fills,
        /// not tiny badges; inset must cover the existing cut corners. A null swatch uses the shared
        /// loose Sprite, and a missing/incompatible swatch leaves the plate completely unchanged.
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

        /// <summary>Hide the decoration without touching the plate's visuals or interactions.</summary>
        public static void Clear(Image plate)
        {
            if (plate == null) return;
            var grain = Find(plate);
            if (grain != null) grain.enabled = false;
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
