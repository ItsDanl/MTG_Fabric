using UnityEngine;
using UnityEngine.UI;

namespace MTGFabric.UI
{
    /// <summary>How much attention a surface asks for. The corner says it at a glance: the more it matters, the more
    /// worked its corners.</summary>
    public enum Attention
    {
        /// <summary>Straight corners: panels, mats, name plates, lists, ordinary buttons.</summary>
        Quiet,
        /// <summary>Small cut corners: the one main button on the screen.</summary>
        Action,
        /// <summary>Stepped corners and an ivory line: a boxed decision, while the game waits for you.</summary>
        Answer,
        /// <summary>Ornament in the corners: a victory, a mythic pull, a boss reward. Then it goes away.</summary>
        Rare
    }

    /// <summary>
    /// The one finish of every surface (Resources/Fx/Surface.shader): a solid colour with a material's texture, never a
    /// gradient, and a corner for its <see cref="Attention"/>. Drawn from the element's real size, so nothing stretches.
    /// Paint only: the Image keeps its sprite (shown if the shader is missing), its colour, layout and clicks.
    /// </summary>
    [RequireComponent(typeof(Image))]
    public sealed class Surface : BaseMeshEffect
    {
        /// <summary>What it is made of: one plain colour (buttons, lists, anything small), faint stone for big panels,
        /// woven cloth for mats, or only the cue line on a mat's edge.</summary>
        enum Kind { Plain, Stone, Cloth, Cue }

        const float Margin = 26;
        static readonly Material[] materials = new Material[16];
        float shadow;

        static Material Load(Kind kind, Attention level)
        {
            ref var material = ref materials[(int)kind * 4 + (int)level];
            if (material != null) return material;
            var shader = Resources.Load<Shader>("Fx/Surface");
            if (shader == null) return null;
            material = new Material(shader) { name = kind + " " + level, hideFlags = HideFlags.DontSave };
            material.SetFloat("_Kind", (int)kind);
            material.SetFloat("_Level", (int)level);
            material.SetColor("_Base", kind == Kind.Cloth ? Theme.Mat : Color.white);
            return material;
        }

        /// <summary>A button, row or field: one plain colour.</summary>
        public static Image Plain(Image image, Attention level, Color colour) => Apply(image, Kind.Plain, level, colour, false);

        /// <summary>A big panel: faint stone that casts a small shadow. Not under lists or small text.</summary>
        public static Image Panel(Image image, Attention level) => Apply(image, Kind.Stone, level, Theme.Panel, true);

        /// <summary>A seat's mat (its own colour; the image's colour only tints it).</summary>
        public static Image Mat(Image image) => Apply(image, Kind.Cloth, Attention.Quiet, Color.white, true);

        /// <summary>The line on a mat's edge that lights up; tint it.</summary>
        public static Image Cue(Image image) => Apply(image, Kind.Cue, Attention.Quiet, image.color, false);

        static Image Apply(Image image, Kind kind, Attention level, Color colour, bool raised)
        {
            image.color = colour;
            var material = Load(kind, level);
            if (material == null) return image;
            image.material = material;
            var surface = Ui.GetOrAdd<Surface>(image.gameObject);
            surface.enabled = true;
            surface.shadow = raised ? 1 : 0;
            image.SetVerticesDirty();
            return image;
        }

        public static void Remove(Image image)
        {
            if (!image.TryGetComponent<Surface>(out var surface)) return;
            surface.enabled = false;
            image.material = null;
        }

        public override void ModifyMesh(VertexHelper mesh)
        {
            if (!IsActive()) return;
            var r = graphic.rectTransform.rect;
            Vector2 half = r.size / 2, reach = half + Vector2.one * (shadow > 0 ? Margin : 1);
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
