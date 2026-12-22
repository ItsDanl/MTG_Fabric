using UnityEngine;
using UnityEngine.UI;

namespace MTGFabric.UI
{
    /// <summary>A card's part in combat. The shape says the role, the colour how far it is.</summary>
    public enum CombatMark { None, CanAttack, Attacking, Blocked, CanBlock, Blocking }

    /// <summary>
    /// The one combat sign of a card, on the edge that faces the enemy: a point for an attacker, a crescent for a
    /// blocker. Jade = can, ember = attacking and unanswered, gold = paired. Points up from its base line; turned over
    /// for the side across the table.
    /// </summary>
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class EdgeMark : MaskableGraphic
    {
        public static readonly Color Gold = new Color(1f, 0.863f, 0.486f), Ember = new Color(0.98f, 0.45f, 0.16f);
        static readonly Color Jade = new Color(0.498f, 0.914f, 0.714f), Ash = new Color(0.36f, 0.39f, 0.38f);
        const float Change = 0.16f;

        CombatMark mark;
        Color from, to;
        float age;
        bool fresh;

        static Color ColorOf(CombatMark m) =>
            m == CombatMark.CanAttack || m == CombatMark.CanBlock ? Jade : m == CombatMark.Attacking ? Ember : Gold;

        /// <summary>Shows <paramref name="now"/>, changing from what the card showed before (none: it grows out).</summary>
        public void Show(CombatMark before, CombatMark now)
        {
            mark = now;
            to = ColorOf(now);
            from = before == CombatMark.None ? to : ColorOf(before);
            fresh = before == CombatMark.None;
            age = before == now || Anim.Reduced ? Change : 0;
            SetVerticesDirty();
        }

        /// <summary>Greyed out: not a choice for the blocker being held.</summary>
        public void Quiet(bool quiet)
        {
            var want = quiet ? Ash : ColorOf(mark);
            if (want == to) return;
            from = Now;
            to = want;
            fresh = false;
            age = Anim.Reduced ? Change : 0;
            SetVerticesDirty();
        }

        Color Now => Color.Lerp(from, to, age / Change);

        void Update()
        {
            if (age >= Change) return;
            age += Anim.Dt;
            SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            if (mark == CombatMark.None) return;
            var r = rectTransform.rect;
            float w = r.width, h = r.height * (fresh ? Anim.OutCubic(Mathf.Clamp01(age / Change)) : 1);
            var c = Now;
            // One solid colour on a thin dark edge that holds it on pale stone and dark mat alike.
            bool shard = mark == CombatMark.CanAttack || mark == CombatMark.Attacking || mark == CombatMark.Blocked;
            System.Func<float, float> top = shard ? x => 1 - Mathf.Abs(x) : x => 1 - x * x, bottom = shard ? _ => 0 : x => 0.36f * (1 - x * x);
            int steps = shard ? 2 : 20;
            Band(vh, r, w + 6, h + 3, -1, 1, steps, top, bottom, new Color(0.03f, 0.045f, 0.04f));
            Band(vh, r, w, h, -1, 1, steps, top, bottom, c);
        }

        /// <summary>The area between two curves (x from -1 to 1, y as a share of the height).</summary>
        static void Band(VertexHelper vh, Rect r, float w, float h, float x0, float x1, int steps,
            System.Func<float, float> top, System.Func<float, float> bottom, Color colour)
        {
            int first = vh.currentVertCount;
            for (int i = 0; i <= steps; i++)
            {
                float t = Mathf.Lerp(x0, x1, i / (float)steps), x = r.center.x + t * w / 2;
                vh.AddVert(new Vector3(x, r.yMin + bottom(t) * h), colour, Vector2.zero);
                vh.AddVert(new Vector3(x, r.yMin + top(t) * h), colour, Vector2.zero);
                if (i == 0) continue;
                int b = first + i * 2, a = b - 2;
                vh.AddTriangle(a, a + 1, b + 1);
                vh.AddTriangle(a, b + 1, b);
            }
        }
    }
}
