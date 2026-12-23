using UnityEngine;
using UnityEngine.UI;

namespace MTGFabric.UI
{
    /// <summary>
    /// A place cut into the board (Resources/Fx/Inlay.shader): the wells that hold piles and the commander, and the plates
    /// a name and life total stand in. One stone, one light, so they belong to the table and not to the screen.
    /// </summary>
    [RequireComponent(typeof(Image))]
    public sealed class Inlay : BaseMeshEffect
    {
        /// <summary>Dark enough for ivory text.</summary>
        public static readonly Color Floor = new Color(.070f, .088f, .080f), Danger = new Color(.40f, .055f, .07f),
            Key = new Color(.165f, .20f, .188f); // a button: the same stone, standing a little higher
        const float Margin = 14;

        /// <param name="lip">Width of the stone rim; it lies inside the image's rectangle.</param>
        public static Image On(Image image, Color floor, float radius, float lip) => On(image, floor, radius, lip, 0);

        /// <summary>Only the stone rim and its shadow, round something that lies lower than the table (a mat).</summary>
        public static Image Rim(Image image, float radius, float lip) => On(image, Color.white, radius, lip, 1);

        static Image On(Image image, Color floor, float radius, float lip, float open)
        {
            image.color = floor;
            var material = EdgeLight.Look("Inlay", new Vector4(radius, lip, open, 0));
            if (material == null) return image;
            image.sprite = null;
            image.type = Image.Type.Simple;
            image.material = material;
            Ui.GetOrAdd<Inlay>(image.gameObject).enabled = true;
            image.SetVerticesDirty();
            return image;
        }

        /// <summary>Gives the image its plain drawing back (its next face is painted by the caller).</summary>
        public static void Remove(Image image)
        {
            if (!image.TryGetComponent<Inlay>(out var inlay)) return;
            inlay.enabled = false;
            image.material = null;
        }

        /// <summary>A well for a card of this size, centred on <paramref name="slot"/> and behind what is in it.</summary>
        public static Image Well(RectTransform slot, Vector2 card, float lip)
        {
            var well = Ui.Panel(slot, "Well", Color.white, false);
            well.rectTransform.sizeDelta = card + Vector2.one * (2 * lip + 5);
            well.transform.SetAsFirstSibling();
            return On(well, Floor, card.x * Ui.CardCorner + lip + 1, lip);
        }

        public override void ModifyMesh(VertexHelper mesh)
        {
            if (!IsActive()) return;
            var r = graphic.rectTransform.rect;
            Vector2 half = r.size / 2;
            EdgeLight.Quad(mesh, graphic, half, half + Vector2.one * Margin);
        }
    }
}
