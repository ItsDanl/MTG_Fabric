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

        static Material material;
        float radius, reach, line;
        bool plain;

        /// <param name="radius">The shape's corner radius, <see cref="Cut"/> or <see cref="Circle"/>.</param>
        /// <param name="reach">How far the light goes: the image is this much bigger than the shape on each side.</param>
        /// <param name="line">Width of the hot line: 1.5 for "you may", about 2.5 for "choose this".</param>
        public static Image On(Image image, float radius, float reach, float line = 1.5f)
        {
            if (material == null)
            {
                var shader = Resources.Load<Shader>("Fx/EdgeLight");
                if (shader == null) return image;
                material = new Material(shader) { name = "Edge light", hideFlags = HideFlags.DontSave };
            }
            image.sprite = null;
            image.type = Image.Type.Simple;
            image.material = material;
            var light = Ui.GetOrAdd<EdgeLight>(image.gameObject);
            light.radius = radius;
            light.reach = reach;
            light.line = line;
            image.SetVerticesDirty();
            return image;
        }

        /// <summary>No light: one smooth line on the edge itself. It hides the stair-steps a mask cuts into a picture.</summary>
        public static Image Rim(Image image, float radius, float line)
        {
            On(image, radius, line, line);
            if (image.TryGetComponent<EdgeLight>(out var light)) light.plain = true;
            return image;
        }

        void Update() { if (!plain) FxQuad.Clock(); }

        public override void ModifyMesh(VertexHelper mesh)
        {
            if (!IsActive()) return;
            var canvas = graphic.canvas;
            if (canvas != null) canvas.additionalShaderChannels |= AdditionalCanvasShaderChannels.TexCoord1;
            var r = graphic.rectTransform.rect;
            Vector2 full = r.size / 2, half = Vector2.Max(full - Vector2.one * reach, Vector2.one);
            float corner = radius == Cut ? -half.y * 2 * .18f : Mathf.Min(radius, Mathf.Min(half.x, half.y));
            var look = new Vector4(corner, reach, line, plain ? -1 : Anim.Reduced ? 0 : 1);
            mesh.Clear();
            var v = UIVertex.simpleVert;
            v.color = graphic.color;
            v.uv1 = look;
            for (int i = 0; i < 4; i++)
            {
                var at = new Vector2(i < 2 ? -full.x : full.x, i == 0 || i == 3 ? -full.y : full.y);
                v.position = r.center + at;
                v.uv0 = new Vector4(at.x, at.y, half.x, half.y);
                mesh.AddVert(v);
            }
            mesh.AddTriangle(0, 1, 2);
            mesh.AddTriangle(0, 2, 3);
        }
    }
}
