using UnityEngine;
using UnityEngine.UI;

namespace MTGFabric.UI
{
    /// <summary>A card's part in combat. The shape says the role, the light how far it is.</summary>
    public enum CombatMark { None, CanAttack, Attacking, Blocked, CanBlock, Blocking }

    /// <summary>
    /// The one combat sign of a card. It stands behind the card and rises over the edge that faces the enemy: a fan of
    /// obsidian blades for an attacker, a shield of jade and travertine for a blocker. Half hidden and dark = can,
    /// molten = attacking and unanswered, gold in the seams = paired. Points up; turned over for the far side.
    /// </summary>
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class EdgeMark : MaskableGraphic
    {
        public static readonly Color Gold = new Color(1f, 0.80f, 0.38f), Ember = new Color(1f, 0.50f, 0.13f);
        /// <summary>The art's height for its width.</summary>
        public const float Aspect = 448f / 1024;
        const float Wind = 0.10f, Out = 0.15f, Waits = 0.52f, Settles = 1.2f;

        static readonly Material[] materials = new Material[2];
        CombatMark mark;
        float age = 9, rise, heat, gold, dim = 1;
        float riseFrom, heatFrom, goldFrom;
        bool burst;
        float struck = -9, there = 1, broken = -1;
        const float Falls = 0.85f; // seconds its pieces are seen

        static bool Shield(CombatMark m) => m == CombatMark.CanBlock || m == CombatMark.Blocking;
        static bool Waiting(CombatMark m) => m == CombatMark.CanAttack || m == CombatMark.CanBlock;
        static bool Paired(CombatMark m) => m == CombatMark.Blocked || m == CombatMark.Blocking;

        static Material Load(bool shield)
        {
            ref var material = ref materials[shield ? 1 : 0];
            if (material != null) return material;
            var shader = Resources.Load<Shader>("Fx/CombatMark");
            if (shader == null) return null;
            string name = shield ? "block" : "attack";
            material = new Material(shader) { name = "Combat mark " + name, hideFlags = HideFlags.DontSave };
            material.SetTexture("_Shape", Baked(name + "-a"));
            material.SetTexture("_Parts", Baked(name + "-b"));
            material.SetFloat("_Shield", shield ? 1 : 0);
            return material;
        }

        static Texture2D Baked(string name)
        {
            var bytes = Resources.Load<TextAsset>("Fx/mark-" + name);
            // Shrunk to a fifth on the table, and its glow is read from the small mip levels.
            var texture = new Texture2D(2, 2, TextureFormat.RGBA32, true)
                { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear, mipMapBias = -0.4f, hideFlags = HideFlags.DontSave };
            if (bytes != null) texture.LoadImage(bytes.bytes, true);
            return texture;
        }

        /// <summary>Goes from what it shows to <paramref name="now"/> (None: it sinks back and is gone).</summary>
        public void Show(CombatMark now)
        {
            if (now == mark) return;
            if (now != CombatMark.None) material = Load(Shield(now));
            bool turned = mark != CombatMark.None && now != CombatMark.None && Shield(mark) != Shield(now);
            mark = now;
            riseFrom = turned ? 0 : rise;
            heatFrom = turned ? 0 : heat;
            goldFrom = turned ? 0 : gold;
            age = 0;
            burst = now != CombatMark.None && !Waiting(now) && !Anim.Reduced;
            SetVerticesDirty();
        }

        /// <summary>The blow lands on it: every seam goes white for a moment.</summary>
        public void Struck() => struck = Anim.Now;

        /// <summary>Its creature died: it bursts into pieces.</summary>
        public void Shatter()
        {
            var r = rectTransform.rect;
            if (rise > 0.5f && !Anim.Reduced) CombatFx.Broken(transform.TransformPoint(new Vector3(r.center.x, r.yMin, 0)), Tip, r.width, Shield(mark));
            if (rise <= 0.5f || Anim.Reduced || !CombatFx.Layer) { Destroy(gameObject); return; }
            transform.SetParent(CombatFx.Layer, true);
            broken = 0;
        }

        // The art itself, cut along an uneven net of cracks; every piece tumbles away from the blow on its own.
        void Pieces(VertexHelper mesh, Rect r, float side)
        {
            const int Columns = 8, Rows = 4;
            float t = Mathf.Max(0, broken);
            var tint = new Color(heat, gold, Mathf.Exp(-t / 0.09f), Mathf.Clamp01((Falls - t) / 0.25f));
            Vector2 Knot(int x, int y)
            {
                float jx = x == 0 || x == Columns ? 0 : Chance(x * 7 + y * 31) - 0.5f, jy = y == 0 || y == Rows ? 0 : Chance(x * 13 + y * 57 + 5) - 0.5f;
                return new Vector2((x + jx * 0.75f) / Columns, (y + jy * 0.75f) / Rows);
            }
            float down = transform.InverseTransformVector(Vector3.down).normalized.y;
            for (int y = 0; y < Rows; y++)
                for (int x = 0; x < Columns; x++)
                    for (int half = 0; half < 2; half++)
                    {
                        int seed = (y * Columns + x) * 2 + half;
                        Vector2 a = Knot(x, y), b = Knot(x + 1, y + 1), c = half == 0 ? Knot(x, y + 1) : Knot(x + 1, y);
                        Vector2 middle = (a + b + c) / 3, out_ = new Vector2((middle.x - 0.5f) * r.width, (middle.y - 0.35f) * r.height);
                        float speed = Mathf.Lerp(1.1f, 3.2f, Chance(seed * 3 + 1)), drag = (1 - Mathf.Exp(-3.2f * t)) / 3.2f;
                        Vector2 move = (out_ * speed * 2.2f + new Vector2(Chance(seed * 5 + 2) - 0.5f, 0) * r.width * 0.9f) * drag;
                        move.y += down * 300 * t * t;
                        float turn = (Chance(seed * 11 + 3) - 0.5f) * 9 * t, flip = Mathf.Cos((Chance(seed * 17 + 4) - 0.5f) * 15 * t);
                        float axis = Chance(seed * 19 + 6) * Mathf.PI;
                        int n = mesh.currentVertCount;
                        foreach (var uv in new[] { a, b, c })
                        {
                            var p = Vector2.Scale(uv - middle, r.size);
                            // Turned over about its own axis (squashed across it), then spun.
                            Vector2 along = new Vector2(Mathf.Cos(axis), Mathf.Sin(axis)), across = Vector2.Perpendicular(along);
                            p = along * Vector2.Dot(p, along) + across * (Vector2.Dot(p, across) * flip);
                            p = new Vector2(p.x * Mathf.Cos(turn) - p.y * Mathf.Sin(turn), p.x * Mathf.Sin(turn) + p.y * Mathf.Cos(turn));
                            FxQuad.Vertex(mesh, r.min + Vector2.Scale(middle, r.size) + p + move, tint, new Vector4(uv.x, uv.y, 0, side * 2));
                        }
                        mesh.AddTriangle(n, n + 1, n + 2);
                    }
        }

        static float Chance(int seed)
        {
            float v = Mathf.Sin(seed * 12.9898f + 4.1f) * 43758.55f;
            return v - Mathf.Floor(v);
        }

        /// <summary>0: gone from here, a copy of it is on its way with the card (<see cref="Carried"/>).</summary>
        public void There(float share) { there = share; SetVerticesDirty(); }

        /// <summary>A copy as it looks now, for the picture of the card that flies at the enemy.</summary>
        public EdgeMark Carried(Transform by)
        {
            var copy = Ui.Rect(by, "Combat").gameObject.AddComponent<EdgeMark>();
            copy.raycastTarget = false;
            copy.material = material;
            copy.mark = mark;
            copy.rise = copy.riseFrom = 1;
            copy.heat = copy.heatFrom = heat;
            copy.gold = copy.goldFrom = gold;
            copy.rectTransform.sizeDelta = rectTransform.rect.size;
            copy.transform.SetAsFirstSibling();
            return copy;
        }

        /// <summary>Stepped back: not a choice for the blocker being held.</summary>
        public void Quiet(bool quiet)
        {
            dim = quiet ? 0.35f : 1;
            SetVerticesDirty();
        }

        void Update()
        {
            FxQuad.Clock();
            if (broken >= 0)
            {
                broken += Anim.Dt;
                if (broken > Falls) Destroy(gameObject);
                SetVerticesDirty();
                return;
            }
            age += Anim.Dt;
            float to = mark == CombatMark.None ? 0 : Waiting(mark) ? Waits : 1;
            bool thrust = to == 1 && riseFrom < 0.9f;
            if (Anim.Reduced) rise = to;
            else if (!thrust) rise = Mathf.Lerp(riseFrom, to, Anim.OutCubic(age / 0.22f));
            // Draws back, drives out past its mark, settles.
            else if (age < Wind) rise = Mathf.Lerp(riseFrom, riseFrom * 0.55f, Anim.OutQuad(age / Wind));
            else if (age < Wind + Out) rise = Mathf.Lerp(riseFrom * 0.55f, 1.13f, Anim.OutCubic((age - Wind) / Out));
            else rise = Mathf.Lerp(1.13f, 1, Anim.InOutCubic(Mathf.Clamp01((age - Wind - Out) / 0.22f)));
            float lit = Anim.Reduced ? 1 : Mathf.Clamp01((age - (thrust ? Wind : 0)) / 0.2f);
            heat = Mathf.Lerp(heatFrom, mark == CombatMark.None || Waiting(mark) ? 0 : 1, lit);
            gold = Paired(mark)
                ? Anim.Reduced ? 1 : Mathf.Lerp(goldFrom, 1, Anim.InOutCubic(Mathf.Clamp01((age - (thrust ? Wind + Out : 0)) / 0.5f)))
                : Mathf.Lerp(goldFrom, 0, Mathf.Clamp01(age / 0.15f));
            if (burst && age >= (thrust ? Wind + Out * 0.35f : 0))
            {
                burst = false;
                var r = rectTransform.rect;
                Vector3 root = transform.TransformPoint(new Vector3(r.center.x, r.yMin, 0)), tip = Tip;
                if (thrust && !Shield(mark)) CombatFx.Declared(root, tip, r.width);
                else if (thrust) CombatFx.Guarded(root, tip, r.width);
                if (Paired(mark)) CombatFx.Joined(root, tip, r.width);
            }
            if (mark == CombatMark.None && rise <= 0.01f) { Destroy(gameObject); return; }
            if (age < Settles || Anim.Now - struck < Settles) SetVerticesDirty(); // at rest only the shader moves (FxQuad.Clock)
        }

        /// <summary>Where it points, in world space.</summary>
        public Vector3 Tip => transform.TransformPoint(new Vector3(rectTransform.rect.center.x, rectTransform.rect.yMax, 0));

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            if (rise <= 0.01f) return;
            var r = rectTransform.rect;
            if (broken >= 0) { Pieces(mesh, r, transform.up.y < 0 ? -1 : 1); return; }
            float since = age - (Wind + Out * 0.5f);
            float flash = Waiting(mark) || mark == CombatMark.None || Anim.Reduced || since < 0 ? 0 : Mathf.Exp(-since / 0.13f);
            if (!Anim.Reduced) flash = Mathf.Max(flash, 1.3f * Mathf.Exp(-(Anim.Now - struck) / 0.11f));
            flash = Mathf.Min(flash, 1);
            // The art's own frame, slid down behind the card by what has not risen yet, and room round it for the glow.
            const float Side = 0.22f, Top = 0.55f, Foot = 0.30f;
            float sink = (1 - rise) * r.height, side = transform.up.y < 0 ? -1 : 1;
            var tint = new Color(heat, gold, flash, dim * there * color.a * Mathf.Clamp01(rise * 3));
            for (int i = 0; i < 4; i++)
            {
                float u = i < 2 ? -Side : 1 + Side, v = i == 0 || i == 3 ? -Foot : 1 + Top;
                FxQuad.Vertex(mesh, new Vector2(r.xMin + u * r.width, r.yMin + v * r.height - sink), tint, new Vector4(u, v, 0, side));
            }
            mesh.AddTriangle(0, 1, 2);
            mesh.AddTriangle(0, 2, 3);
        }
    }
}
