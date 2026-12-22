using UnityEngine;
using UnityEngine.UI;

namespace MTGFabric.UI
{
    /// <summary>
    /// Draws an Image as a table slab (Resources/Fx/TableSlab.shader): one quad carrying its real size, with room
    /// round it for the shadow. Paint only: the Image keeps its sprite, layout and clicks. Without the shader the
    /// Image shows its sprite as before.
    /// </summary>
    [RequireComponent(typeof(Image))]
    public sealed class SlabMesh : BaseMeshEffect
    {
        const float Margin = 26;
        static Material slab, cue;

        static Material Load(bool light)
        {
            ref var material = ref light ? ref cue : ref slab;
            if (material != null) return material;
            var shader = Resources.Load<Shader>("Fx/TableSlab");
            if (shader == null) return null;
            material = new Material(shader) { name = light ? "Slab Cue" : "Slab", hideFlags = HideFlags.DontSave };
            material.SetFloat("_Cue", light ? 1 : 0);
            return material;
        }

        /// <summary>Paints this image as the slab, or as the cue light on its inlay.</summary>
        public static void Apply(Image image, bool light = false)
        {
            var material = Load(light);
            if (material == null) return;
            image.color = Color.white; // the stone has its own colours
            image.material = material;
            var mesh = Ui.GetOrAdd<SlabMesh>(image.gameObject);
            mesh.enabled = true;
            image.SetVerticesDirty();
        }

        public static void Remove(Image image)
        {
            if (!image.TryGetComponent<SlabMesh>(out var mesh)) return;
            mesh.enabled = false;
            image.material = null;
        }

        public override void ModifyMesh(VertexHelper mesh)
        {
            if (!IsActive()) return;
            var r = graphic.rectTransform.rect;
            Vector2 half = r.size / 2, reach = half + Vector2.one * Margin;
            Color tint = graphic.color;
            mesh.Clear();
            for (int i = 0; i < 4; i++)
            {
                var corner = new Vector2(i == 0 || i == 1 ? -reach.x : reach.x, i == 0 || i == 3 ? -reach.y : reach.y);
                FxQuad.Vertex(mesh, r.center + corner, tint, new Vector4(corner.x, corner.y, half.x, half.y));
            }
            mesh.AddTriangle(0, 1, 2);
            mesh.AddTriangle(0, 2, 3);
        }
    }
}
