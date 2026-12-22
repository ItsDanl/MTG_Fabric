using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace MTGFabric.UI
{
    /// <summary>
    /// The one glow of the game (Resources/Fx/EdgeLight.shader): light that follows the edge of a card, button or
    /// portrait. The Image stays an ordinary one (colour, enabled, layout); its rectangle is the lit shape plus
    /// <see cref="reach"/> on every side. It moves by itself, so nothing is rebuilt each frame.
    /// </summary>
    [RequireComponent(typeof(Image))]
    public sealed class EdgeLight : BaseMeshEffect
    {
        /// <summary>Corner radius of the button shape: a 45 degree cut (see Surface.shader).</summary>
        public const float Cut = -1;
        /// <summary>Corner radius of a round portrait.</summary>
        public const float Circle = float.MaxValue;

        static readonly Dictionary<(string, Vector4), Material> materials = new Dictionary<(string, Vector4), Material>();
        float reach;

        /// <param name="radius">The shape's corner radius, <see cref="Cut"/> or <see cref="Circle"/>.</param>
        /// <param name="reach">How far the light goes: the image is this much bigger than the shape on each side.</param>
        /// <param name="line">Width of the hot line: 1.5 for "you may", about 2.5 for "choose this".</param>
        public static Image On(Image image, float radius, float reach, float line = 1.5f)
        {
            return Paint(image, radius, reach, line, 0);
        }

        static Image Paint(Image image, float radius, float reach, float line, float mode)
        {
            var material = Look("EdgeLight", new Vector4(radius, reach, line, mode));
            if (material == null) return image;
            image.sprite = null;
            image.type = Image.Type.Simple;
            image.material = material;
            Ui.GetOrAdd<EdgeLight>(image.gameObject).reach = reach;
            image.SetVerticesDirty();
            return image;
        }

        /// <summary>One shared material per look. (Not extra vertex channels: a card that moves to another canvas loses them.)</summary>
        internal static Material Look(string shader, Vector4 look)
        {
            look.x = Mathf.Round(look.x * 2) / 2; // a few sizes, not one per card
            if (materials.TryGetValue((shader, look), out var material) && material != null) return material;
            var source = Resources.Load<Shader>("Fx/" + shader);
            if (source == null) return null;
            material = new Material(source) { name = shader, hideFlags = HideFlags.DontSave };
            material.SetVector("_Look", look);
            return materials[(shader, look)] = material;
        }

        /// <summary>No light: one smooth line on the edge itself. It hides the stair-steps a mask cuts into a picture.</summary>
        public static Image Rim(Image image, float radius, float line) => Paint(image, radius, line, line, -1);

        void Update() { if (!Anim.Reduced) FxQuad.Clock(); }

        public override void ModifyMesh(VertexHelper mesh)
        {
            if (!IsActive()) return;
            var r = graphic.rectTransform.rect;
            Vector2 full = r.size / 2, half = Vector2.Max(full - Vector2.one * reach, Vector2.one);
            Quad(mesh, graphic, half, full);
        }

        /// <summary>One quad for a shader that works from distances: uv = place from the centre and half size.</summary>
        internal static void Quad(VertexHelper mesh, Graphic graphic, Vector2 half, Vector2 full)
        {
            var centre = graphic.rectTransform.rect.center;
            mesh.Clear();
            var v = UIVertex.simpleVert;
            v.color = graphic.color;
            for (int i = 0; i < 4; i++)
            {
                var at = new Vector2(i < 2 ? -full.x : full.x, i == 0 || i == 3 ? -full.y : full.y);
                v.position = centre + at;
                v.uv0 = new Vector4(at.x, at.y, half.x, half.y);
                mesh.AddVert(v);
            }
            mesh.AddTriangle(0, 1, 2);
            mesh.AddTriangle(0, 2, 3);
        }
    }
}
