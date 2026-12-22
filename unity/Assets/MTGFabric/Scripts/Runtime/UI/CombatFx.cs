using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace MTGFabric.UI
{
    /// <summary>
    /// What combat looks like at its four moments. The table and the marks only say what happened and where; every
    /// effect is chosen here, so a better one can replace it in one place.
    /// </summary>
    public static class CombatFx
    {
        static readonly Color Fire = new Color(1f, 0.52f, 0.14f), Gold = new Color(1f, 0.80f, 0.38f),
            Stone = new Color(0.80f, 0.74f, 0.63f), Glass = new Color(0.17f, 0.18f, 0.18f), Jade = new Color(0.42f, 0.90f, 0.66f);

        /// <summary>The effects layer of the table in play (null: nothing is drawn).</summary>
        public static RectTransform Layer;

        static Vector3 Across(Vector3 v) => new Vector3(v.y, -v.x, 0);

        /// <summary>Blades break out from behind the card: grit at the root, embers off the points.</summary>
        public static void Declared(Vector3 root, Vector3 tip, float size)
        {
            var bits = Bits.On(Layer);
            if (bits == null) return;
            Vector3 up = tip - root, across = Across(up);
            bits.Emit(Bits.Kind.Light, Vector3.Lerp(root, tip, 0.5f), up, 1, 0, 0, 0.5f, size * 1.2f, Fire * 0.55f);
            for (int i = -2; i <= 2; i++)
            {
                Vector3 at = root + up * 0.25f + across * (i * 0.46f), point = at + up * (0.95f - 0.17f * Mathf.Abs(i));
                Vector3 fan = up + across * (i * 0.35f);
                bits.Emit(Bits.Kind.Dust, at, fan, 2, size * 0.45f, 50, 0.6f, size * 0.17f, Stone * 0.8f);
                bits.Emit(Bits.Kind.Chip, at, fan, 2, size * 3.2f, 34, 0.55f, size * 0.03f, Glass);
                bits.Emit(Bits.Kind.Ember, point, fan, 5, size * 1.15f, 46, 0.85f, size * 0.06f, Fire);
                bits.Emit(Bits.Kind.Spark, point, fan, 2, size * 4.6f, 30, 0.26f, size * 0.04f, Fire);
            }
        }

        /// <summary>The shield comes up: stone dust rolls off its rim, with a run of jade light.</summary>
        public static void Guarded(Vector3 root, Vector3 tip, float size)
        {
            var bits = Bits.On(Layer);
            if (bits == null) return;
            Vector3 up = tip - root, across = Across(up);
            bits.Emit(Bits.Kind.Light, Vector3.Lerp(root, tip, 0.5f), up, 1, 0, 0, 0.45f, size * 1.2f, Jade * 0.4f);
            for (int i = 0; i <= 10; i++)
            {
                float angle = Mathf.Lerp(-1.35f, 1.35f, i / 10f);
                Vector3 outward = up * Mathf.Cos(angle) + across * Mathf.Sin(angle);
                Vector3 at = root + up * (Mathf.Cos(angle) * 0.92f) + across * (Mathf.Sin(angle) * 1.05f);
                bits.Emit(Bits.Kind.Dust, at, outward, 1, size * 0.5f, 24, 0.55f, size * 0.14f, Stone * 0.85f);
                bits.Emit(Bits.Kind.Ember, at, outward, 1, size * 0.8f, 30, 0.5f, size * 0.045f, Jade);
                if (i % 2 == 0) bits.Emit(Bits.Kind.Chip, at, outward, 1, size * 2.4f, 40, 0.5f, size * 0.025f, Stone);
            }
        }

        /// <summary>Blocker and attacker are paired: gold beads fly off the point and the rim.</summary>
        public static void Joined(Vector3 root, Vector3 tip, float size)
        {
            var bits = Bits.On(Layer);
            if (bits == null) return;
            bits.Emit(Bits.Kind.Light, tip, tip - root, 1, 0, 0, 0.55f, size * 0.8f, Gold * 0.55f, 0.12f);
            bits.Emit(Bits.Kind.Ember, tip, tip - root, 12, size * 0.8f, 100, 0.7f, size * 0.05f, Gold, 0.12f);
        }

        /// <summary>A blow reaches a player: their plate cracks white-hot and cools. Harder blows crack wider and throw more.</summary>
        public static void Struck(Vector3 at, Vector3 centre, Vector3 from, float size, int power)
        {
            var bits = Bits.On(Layer);
            if (bits == null) return;
            float might = Mathf.Clamp01(power / 8f), wide = size * Mathf.Lerp(0.8f, 1.5f, might);
            Vector3 along = (centre - from).normalized, across = Across(along), hit = Vector3.Lerp(at, centre, 0.55f);
            bits.Emit(Bits.Kind.Light, hit, along, 1, 0, 0, 0.42f, wide * 1.9f, new Color(1f, 0.46f, 0.18f) * 0.8f);
            FxQuad.Play(Layer, FxShape.Crack, hit, Vector2.one * wide * 1.9f, Fire, 1.1f, 0, 0, 34);
            FxQuad.Play(Layer, FxShape.Flare, hit, Vector2.one * wide * 2.4f, new Color(1f, 0.82f, 0.55f), 0.15f, 0, 0, 37);
            // Thrown back at the attacker, and round the sides.
            int many = Mathf.RoundToInt(Mathf.Lerp(10, 34, might));
            bits.Emit(Bits.Kind.Spark, hit, -along, many, wide * 8f, 80, 0.4f, size * 0.045f, Gold);
            bits.Emit(Bits.Kind.Ember, hit, -along, many, wide * 2.2f, 110, 1f, size * 0.055f, Fire);
            bits.Emit(Bits.Kind.Chip, hit, -along, many / 3, wide * 4f, 90, 0.75f, size * 0.045f, Glass);
            foreach (int side in new[] { -1, 1 })
                bits.Emit(Bits.Kind.Dust, hit, across * side, 3, wide * 2.6f, 40, 0.6f, size * 0.16f, Stone * 0.8f);
        }

        /// <summary>Embers stream off the blades on their way to a player.</summary>
        public static void Rushing(Vector3 tip, Vector3 along, float size)
        {
            var bits = Bits.On(Layer);
            if (bits == null) return;
            bits.Emit(Bits.Kind.Ember, tip, -along, 3, size * 1.6f, 34, 0.55f, size * 0.05f, Fire);
            bits.Emit(Bits.Kind.Spark, tip, -along, 1, size * 5f, 22, 0.2f, size * 0.035f, Gold);
        }

        /// <summary>The mark of a creature that died flies apart (<see cref="EdgeMark.Shatter"/> moves the pieces): grit, dust and the gold from its cracks.</summary>
        public static void Broken(Vector3 root, Vector3 tip, float size, bool shield)
        {
            var bits = Bits.On(Layer);
            if (bits == null) return;
            Vector3 up = tip - root, across = Across(up);
            bits.Emit(Bits.Kind.Light, Vector3.Lerp(root, tip, 0.5f), up, 1, 0, 0, 0.3f, size * 1.1f, Gold * 0.7f);
            var stone = shield ? Stone : Glass;
            for (int i = 0; i < 12; i++)
            {
                float angle = Mathf.Lerp(-1.4f, 1.4f, (i + 0.5f) / 12);
                Vector3 way = up * Mathf.Cos(angle) + across * Mathf.Sin(angle), at = root + way * (i % 2 == 0 ? 0.85f : 0.45f);
                bits.Emit(Bits.Kind.Dust, at, way, 1, size * 1.4f, 30, 0.7f, size * 0.13f, Stone);
                bits.Emit(Bits.Kind.Chip, at, way, 2, size * 3.4f, 40, 0.8f, size * 0.028f, stone);
                bits.Emit(Bits.Kind.Ember, at, way, 2, size * 1.8f, 50, 0.8f, size * 0.05f, Gold);
            }
        }

        /// <summary>Blade meets shield (<paramref name="along"/>: the way the blow travels).</summary>
        public static void Clash(Vector3 at, Vector3 along, float size)
        {
            var bits = Bits.On(Layer);
            if (bits == null) return;
            Vector3 across = Across(along);
            bits.Emit(Bits.Kind.Light, at, along, 1, 0, 0, 0.38f, size * 2.4f, new Color(1f, 0.62f, 0.26f) * 0.8f);
            FxQuad.Play(Layer, FxShape.Flare, at, Vector2.one * size * 3.2f, new Color(1f, 0.86f, 0.6f), 0.16f, 0, 0, 37);
            FxQuad.Play(Layer, FxShape.Shock, at, new Vector2(size * 3.4f, size * 1.5f), Fire, 0.30f, 0.02f,
                Mathf.Atan2(across.y, across.x) * Mathf.Rad2Deg, 35);
            // The force has nowhere to go but sideways: two sheets of sparks along the shield, a few thrown back.
            foreach (int side in new[] { -1, 1 })
            {
                bits.Emit(Bits.Kind.Dust, at, across * side, 5, size * 3.4f, 24, 0.6f, size * 0.17f, Stone);
                bits.Emit(Bits.Kind.Chip, at, across * side - along * 0.5f, 7, size * 5f, 50, 0.7f, size * 0.04f, side < 0 ? Glass : Stone);
                bits.Emit(Bits.Kind.Ember, at, across * side - along * 0.4f, 16, size * 2.6f, 55, 0.95f, size * 0.055f, Fire);
                bits.Emit(Bits.Kind.Spark, at, across * side - along * 0.25f, 26, size * 11f, 30, 0.45f, size * 0.05f, Gold);
            }
            bits.Emit(Bits.Kind.Spark, at, -along, 16, size * 8f, 75, 0.34f, size * 0.04f, Fire);
        }
    }

    /// <summary>The combat particles: one mesh, moved here, drawn by Resources/Fx/Bits.shader. Nothing with reduced motion.</summary>
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class Bits : MaskableGraphic
    {
        public enum Kind { Ember, Spark, Dust, Chip, Light }

        struct Bit
        {
            public Kind Kind;
            public Vector2 At, Velocity;
            public float Age, Life, Size, Seed, Angle, Spin;
            public Color Tint;
        }

        const string Name = "Combat particles";
        const int Capacity = 700;
        static Material shared;
        readonly List<Bit> live = new List<Bit>(Capacity);
        readonly System.Random random = new System.Random(20261223);

        /// <summary>The particles of this layer (made on first use), or null when there is nothing to draw them on.</summary>
        public static Bits On(RectTransform layer)
        {
            if (!layer || !layer.gameObject.activeInHierarchy || Anim.Reduced) return null;
            var found = layer.Find(Name);
            if (found != null) return found.GetComponent<Bits>();
            if (shared == null)
            {
                var shader = Resources.Load<Shader>("Fx/Bits");
                if (shader == null) return null;
                shared = new Material(shader) { hideFlags = HideFlags.DontSave };
            }
            var host = Ui.Stretch(Ui.Rect(layer, Name));
            var canvas = host.gameObject.AddComponent<Canvas>(); // its mesh changes every frame: keep that off the cards
            canvas.overrideSorting = true;
            canvas.sortingOrder = 36;
            var made = host.gameObject.AddComponent<Bits>();
            made.raycastTarget = false;
            made.material = shared;
            return made;
        }

        float Unit() => (float)random.NextDouble();

        /// <param name="spread">Degrees to either side of <paramref name="towards"/>.</param>
        /// <param name="speed">Canvas units a second, at most; most are slower.</param>
        public void Emit(Kind kind, Vector3 world, Vector3 towards, int count, float speed, float spread, float life, float size, Color tint, float delay = 0)
        {
            Vector2 at = rectTransform.InverseTransformPoint(world);
            float heading = Mathf.Atan2(towards.y, towards.x);
            tint.a = 1;
            for (int i = 0; i < count && live.Count < Capacity; i++)
            {
                float a = heading + (Unit() + Unit() - 1) * spread * Mathf.Deg2Rad, v = speed * Mathf.Lerp(0.2f, 1, Unit() * Unit());
                bool light = kind == Kind.Light;
                live.Add(new Bit
                {
                    Kind = kind, At = at, Velocity = new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * v, Age = -delay,
                    Life = light ? life : life * Mathf.Lerp(0.55f, 1.15f, Unit()),
                    Size = light ? size : size * Mathf.Lerp(0.6f, 1.35f, Unit()),
                    Seed = Unit() * 0.98f, Angle = Unit() * 6.28f, Spin = (Unit() - 0.5f) * (kind == Kind.Chip ? 22 : 1.6f), Tint = tint
                });
            }
        }

        void Update()
        {
            if (live.Count == 0) return;
            float dt = Anim.Dt;
            for (int i = live.Count - 1; i >= 0; i--)
            {
                var b = live[i];
                b.Age += dt;
                if (b.Age >= b.Life || Anim.Reduced) { live.RemoveAt(i); continue; }
                if (b.Age > 0)
                {
                    float drag = b.Kind == Kind.Spark ? 5.5f : b.Kind == Kind.Dust ? 4.5f : b.Kind == Kind.Chip ? 3f : 2.6f;
                    b.Velocity *= Mathf.Exp(-drag * dt);
                    if (b.Kind == Kind.Ember) // lifted by its own heat, pushed about by the air
                        b.Velocity += new Vector2(Mathf.Sin(b.Age * 9 + b.Seed * 40) * 90, 46) * dt;
                    else if (b.Kind == Kind.Chip) b.Velocity += Vector2.down * (420 * dt);
                    else if (b.Kind == Kind.Spark) b.Velocity += Vector2.down * (160 * dt);
                    b.At += b.Velocity * dt;
                    b.Angle += b.Spin * dt;
                }
                live[i] = b;
            }
            SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            foreach (var b in live)
            {
                if (b.Age < 0) continue;
                float t = b.Age / b.Life, half = b.Size;
                Vector2 x, y;
                if (b.Kind == Kind.Spark)
                {
                    float speed = b.Velocity.magnitude;
                    x = speed > 1 ? b.Velocity / speed : Vector2.right;
                    y = Vector2.Perpendicular(x) * (half * 0.6f);
                    x *= half + speed * 0.028f;
                }
                else
                {
                    if (b.Kind == Kind.Dust) half *= 1 + 1.3f * Anim.OutQuad(t);
                    x = new Vector2(Mathf.Cos(b.Angle), Mathf.Sin(b.Angle)) * half;
                    y = Vector2.Perpendicular(x) * (b.Kind == Kind.Chip ? 0.35f + 0.4f * b.Seed : 1);
                }
                int n = mesh.currentVertCount;
                float kind = (int)b.Kind + b.Seed;
                FxQuad.Vertex(mesh, b.At - x - y, b.Tint, new Vector4(-1, -1, kind, t));
                FxQuad.Vertex(mesh, b.At - x + y, b.Tint, new Vector4(-1, 1, kind, t));
                FxQuad.Vertex(mesh, b.At + x + y, b.Tint, new Vector4(1, 1, kind, t));
                FxQuad.Vertex(mesh, b.At + x - y, b.Tint, new Vector4(1, -1, kind, t));
                mesh.AddTriangle(n, n + 1, n + 2);
                mesh.AddTriangle(n, n + 2, n + 3);
            }
        }
    }
}
