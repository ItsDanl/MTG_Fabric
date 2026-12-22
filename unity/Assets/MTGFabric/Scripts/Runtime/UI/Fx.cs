using System;
using UnityEngine;
using UnityEngine.UI;

namespace MTGFabric.UI
{
    /// <summary>The effect shapes in Resources/Fx/TableFx.shader (same order).</summary>
    public enum FxShape { Shock, Slash, Ribbon, Flare, Ash, Aura, Rise, Orb, Rift, Pillar, Burn, Stream, Crack }

    /// <summary>
    /// One effect, one quad, one shader: the picture is worked out per pixel, so it keeps fine detail at any size.
    /// Purely visual (never takes the pointer) and removes itself. Nothing is drawn with reduced motion.
    /// </summary>
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class FxQuad : MaskableGraphic
    {
        static readonly Material[] materials = new Material[Enum.GetValues(typeof(FxShape)).Length];
        static readonly System.Random random = new System.Random(20261222); // never Unity's shared sequence

        /// <summary>The shared material for a shape, or null when the shader is missing (nothing is drawn then).</summary>
        public static Material MaterialFor(FxShape shape)
        {
            ref var material = ref materials[(int)shape];
            if (material != null) return material;
            var shader = Resources.Load<Shader>("Fx/TableFx");
            if (shader == null) return null;
            material = new Material(shader) { name = "Fx " + shape, hideFlags = HideFlags.DontSave };
            material.SetFloat("_Shape", (float)shape);
            return material;
        }

        static readonly int now = Shader.PropertyToID("_FxNow");
        static int clocked = -1;

        /// <summary>The time for effects that never end (seams, streams). The shader reads it, so nothing on the table is
        /// rebuilt just because they move. Call from the Update of whatever draws one.</summary>
        internal static void Clock()
        {
            if (clocked == Time.frameCount) return;
            clocked = Time.frameCount;
            Shader.SetGlobalFloat(now, Anim.Now % 600);
        }

        public static float Seed() => (float)random.NextDouble() * 7;

        float age, delay, life, seed;
        bool steady;
        Texture picture;

        /// <summary>The card picture a Burn eats away.</summary>
        public Texture Picture { set { picture = value; SetMaterialDirty(); } }
        public override Texture mainTexture => picture != null ? picture : s_WhiteTexture;

        /// <summary>Plays one effect centred on a world point. Sizes are in canvas units; the whole quad, not the visible core.</summary>
        public static FxQuad Play(RectTransform layer, FxShape shape, Vector3 world, Vector2 size, Color tint, float life,
            float delay = 0, float angle = 0, int order = 0)
        {
            if (!layer || !layer.gameObject.activeInHierarchy || Anim.Reduced) return null;
            var material = MaterialFor(shape);
            if (material == null) return null;
            var rect = Ui.Rect(layer, "Fx " + shape);
            rect.position = world;
            rect.sizeDelta = size;
            rect.localRotation = Quaternion.Euler(0, 0, angle);
            var fx = rect.gameObject.AddComponent<FxQuad>();
            fx.raycastTarget = false;
            fx.material = material;
            fx.color = tint;
            fx.life = Mathf.Max(0.02f, life);
            fx.delay = delay;
            fx.seed = Seed();
            if (order > 0)
            {
                var canvas = rect.gameObject.AddComponent<Canvas>();
                canvas.overrideSorting = true;
                canvas.sortingOrder = order;
            }
            return fx;
        }

        /// <summary>An effect that stays (its progress is seconds shown) until its parent goes.</summary>
        public static FxQuad Steady(RectTransform parent, FxShape shape, Vector2 size, Color tint)
        {
            var fx = Play(parent, shape, parent.position, size, tint, 1);
            if (fx != null) fx.steady = true;
            return fx;
        }

        void Update()
        {
            age += Anim.Dt;
            if (Anim.Reduced || !steady && age - delay >= life) Destroy(gameObject);
            else SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            if (age < delay || life <= 0) return;
            Quad(mesh, rectTransform.rect, color, steady ? age : (age - delay) / life, seed);
        }

        internal static void Quad(VertexHelper mesh, Rect r, Color tint, float progress, float seed)
        {
            int n = mesh.currentVertCount;
            Vertex(mesh, new Vector2(r.xMin, r.yMin), tint, new Vector4(0, 0, progress, seed));
            Vertex(mesh, new Vector2(r.xMin, r.yMax), tint, new Vector4(0, 1, progress, seed));
            Vertex(mesh, new Vector2(r.xMax, r.yMax), tint, new Vector4(1, 1, progress, seed));
            Vertex(mesh, new Vector2(r.xMax, r.yMin), tint, new Vector4(1, 0, progress, seed));
            mesh.AddTriangle(n, n + 1, n + 2);
            mesh.AddTriangle(n, n + 2, n + 3);
        }

        internal static void Vertex(VertexHelper mesh, Vector2 at, Color tint, Vector4 uv)
        {
            var v = UIVertex.simpleVert;
            v.position = at;
            v.color = tint;
            v.uv0 = uv;
            mesh.AddVert(v);
        }
    }

    /// <summary>
    /// A streaming tail along the exact curve something flew. It samples the curve itself (not last frame's
    /// position), so it bends smoothly at any speed or frame rate.
    /// </summary>
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class FxRibbon : MaskableGraphic
    {
        const int Steps = 26;
        float seed, scroll;
        Vector3 from, control, to;
        float head, tail, width;

        public static FxRibbon Create(RectTransform layer, Color tint, float width)
        {
            var material = FxQuad.MaterialFor(FxShape.Ribbon);
            if (!layer || material == null || Anim.Reduced) return null;
            var rect = Ui.Stretch(Ui.Rect(layer, "Fx Trail"));
            var ribbon = rect.gameObject.AddComponent<FxRibbon>();
            ribbon.raycastTarget = false;
            ribbon.material = material;
            ribbon.color = tint;
            ribbon.width = width;
            ribbon.seed = FxQuad.Seed();
            return ribbon;
        }

        /// <summary>Shows the part of the curve between two progress values (world-space points).</summary>
        public void Set(Vector3 from, Vector3 control, Vector3 to, float tail, float head)
        {
            this.from = from; this.control = control; this.to = to;
            this.tail = Mathf.Clamp01(tail); this.head = Mathf.Clamp01(head);
            scroll += Anim.Dt;
            SetVerticesDirty();
        }

        /// <summary>What it followed has arrived: the tail catches up with the head, then it is gone.</summary>
        public void Release() { released = true; }
        bool released;

        void Update()
        {
            if (!released) return;
            tail = Mathf.MoveTowards(tail, head, Anim.Dt / 0.22f);
            scroll += Anim.Dt;
            if (Anim.Reduced || head - tail < 0.004f) Destroy(gameObject);
            else SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            if (head - tail < 0.004f) return;
            var world = rectTransform;
            Vector2 At(float t) => world.InverseTransformPoint(Anim.Arc(from, control, to, t));
            for (int i = 0; i <= Steps; i++)
            {
                float k = i / (float)Steps, t = Mathf.Lerp(tail, head, k);
                Vector2 point = At(t), along = (At(Mathf.Min(1, t + 0.01f)) - At(Mathf.Max(0, t - 0.01f))).normalized;
                Vector2 side = Vector2.Perpendicular(along) * width * 0.5f * Mathf.Lerp(0.25f, 1, Mathf.Sqrt(k));
                FxQuad.Vertex(mesh, point - side, color, new Vector4(k, 0, scroll, seed));
                FxQuad.Vertex(mesh, point + side, color, new Vector4(k, 1, scroll, seed));
                if (i == 0) continue;
                int v = i * 2;
                mesh.AddTriangle(v - 2, v - 1, v + 1);
                mesh.AddTriangle(v - 2, v + 1, v);
            }
        }
    }
}
