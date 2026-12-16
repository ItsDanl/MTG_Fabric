using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace MTGFabric.UI
{
    /// <summary>Straight arrows drawn on an overlay layer (targets, attacks, blocks). Purely visual: no raycasts.</summary>
    public sealed class Arrows
    {
        readonly RectTransform layer, dragLayer, labels, pointer;
        readonly Dictionary<string, (ArrowGraphic glow, ArrowGraphic line)> ribbons = new Dictionary<string, (ArrowGraphic, ArrowGraphic)>();

        public Arrows(RectTransform layer)
        {
            this.layer = Ui.Stretch(Ui.Rect(layer, "State"));
            labels = Ui.Stretch(Ui.Rect(layer, "Labels"));
            dragLayer = Ui.Stretch(Ui.Rect(layer, "Drag"));
            pointer = Ui.Rect(dragLayer, "Pointer");
            pointer.anchorMin = pointer.anchorMax = new Vector2(.5f, .5f);
            pointer.sizeDelta = Vector2.zero;
        }

        // When each arrow (by its ends and colour) first appeared, so an arrow grows out once when it is new and
        // simply stays when the table is redrawn. Arrows no longer drawn are forgotten at the next clear.
        readonly Dictionary<string, float> born = new Dictionary<string, float>();
        readonly HashSet<string> drawn = new HashSet<string>();
        float pendingBorn = -1;

        readonly Dictionary<string, float> lastDrawn = new Dictionary<string, float>();

        public void Clear()
        {
            // An arrow missing from one redraw (a passing state, a rebuilt card) is not new when it comes straight
            // back: it is only forgotten after a moment away, so it never flickers out and grows again.
            var gone = new List<string>();
            foreach (var k in born.Keys)
                if (drawn.Contains(k)) lastDrawn[k] = Anim.Now;
                else if (!lastDrawn.TryGetValue(k, out float seen) || Anim.Now - seen > 0.6f) gone.Add(k);
            foreach (var k in gone)
            {
                born.Remove(k);
                lastDrawn.Remove(k);
                if (!ribbons.TryGetValue(k, out var pair)) continue;
                Object.Destroy(pair.glow.gameObject);
                Object.Destroy(pair.line.gameObject);
                ribbons.Remove(k);
            }
            foreach (var key in drawn) Hide(key);
            drawn.Clear();
            Ui.Clear(labels);
        }

        void Hide(string key)
        {
            if (!ribbons.TryGetValue(key, out var pair)) return;
            pair.glow.enabled = pair.line.enabled = false;
        }

        /// <summary>The arrow that follows the pointer while dragging a card.</summary>
        public void DrawDrag(RectTransform from, Vector2 screenPoint, Camera cam)
        {
            ClearDrag();
            RectTransformUtility.ScreenPointToLocalPointInRectangle(dragLayer, screenPoint, cam, out var local);
            pointer.anchoredPosition = local;
            Draw(from, pointer, new Color(1f, 0.85f, 0.3f, 0.95f), dragLayer, "pointer");
        }

        public void ClearDrag() { if (dragLayer) Hide("pointer"); }

        /// <summary>
        /// Draws an arrow between two UI elements (from their centres, stopping short of the target).
        /// <paramref name="bend"/>: how far the curve bows (negative = the other way, so several arrows don't overlap);
        /// <paramref name="flow"/>: light runs along it toward the target (attacks and blocks).
        /// </summary>
        /// <paramref name="delay"/>: a new arrow waits this long before growing out (e.g. until the spell has
        /// arrived in the spotlight, so cause comes before effect).
        /// <paramref name="animateEntry"/>: false for a geometry-only reroute; preserves the age of any existing arrow.
        public void Draw(RectTransform from, RectTransform to, Color color, float bend = 0.16f, bool flow = false,
            float delay = 0, string id = null, Vector2 headShift = default, bool animateEntry = true)
        {
            if (from == null || to == null) return;
            // By what it means (attacker > defender) when the caller says so: widgets can be rebuilt between states.
            string key = (id ?? from.GetInstanceID() + ">" + to.GetInstanceID()) + ":" + ColorUtility.ToHtmlStringRGB(color);
            drawn.Add(key);
            if (!born.TryGetValue(key, out float t))
            {
                float now = Anim.Now;
                born[key] = t = animateEntry ? now + delay : -1f;
                lastDrawn[key] = now;
            }
            pendingBorn = t;
            pendingShift = headShift;
            Draw(from, to, color, layer, key, bend, flow);
            pendingBorn = -1;
            pendingShift = Vector2.zero;
        }

        Vector2 pendingShift;

        /// <summary>A small label pill on the arrow layer next to an element (cleared with the arrows).</summary>
        public RectTransform Label(RectTransform near, string text, Color fill, Vector2 offset)
        {
            if (near == null) return null;
            var pill = Ui.Round(Ui.Panel(labels, "Label", fill, false));
            pill.rectTransform.anchorMin = pill.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
            pill.rectTransform.pivot = new Vector2(0, 0.5f);
            pill.rectTransform.anchoredPosition = (Vector2)layer.InverseTransformPoint(near.TransformPoint(near.rect.center)) + offset;
            var t = Ui.Text(pill.transform, text, 18, Color.white, TMPro.TextAlignmentOptions.Center);
            t.fontStyle = TMPro.FontStyles.Bold;
            t.textWrappingMode = TMPro.TextWrappingModes.NoWrap;
            t.overflowMode = TMPro.TextOverflowModes.Overflow;
            t.raycastTarget = false;
            pill.rectTransform.sizeDelta = new Vector2(t.GetPreferredValues(text).x + 26, 34);
            Ui.Stretch(t.rectTransform);
            var o = pill.gameObject.AddComponent<Outline>();
            o.effectColor = new Color(1, 1, 1, 0.35f);
            pill.gameObject.AddComponent<Pulse>();
            return pill.rectTransform;
        }

        void Draw(RectTransform from, RectTransform to, Color color, RectTransform layer, string key, float bend = 0.16f, bool flow = false)
        {
            if (from == null || to == null) return;
            Vector2 a = layer.InverseTransformPoint(from.TransformPoint(from.rect.center));
            Vector2 b = layer.InverseTransformPoint(to.TransformPoint(to.rect.center));
            if ((b - a).magnitude < 30) return;
            // Several arrows at one target (attackers at a player) land side by side, so they can be counted.
            // (sideways to the arrow, so they spread across the target however the arrows come in)
            if (pendingShift.x != 0) { var d = (b - a).normalized; b += new Vector2(-d.y, d.x) * pendingShift.x; }
            // Stop at the target's edge, not its middle: the head never covers what it points at (a life total,
            // the card's art). Pointer targets (dragging) have no size and keep their point.
            float k = to.lossyScale.x / Mathf.Max(0.0001f, layer.lossyScale.x);
            float radius = Mathf.Min(to.rect.width, to.rect.height) * 0.5f * k;
            // The head lands on the target itself (just inside its edge), so it is never ambiguous which card is meant.
            if (radius > 1 && (b - a).magnitude > radius + 40) b -= (b - a).normalized * (radius * 0.45f);
            // A wide faint pass for the glow, then the ribbon itself (with a big head).
            ribbons.TryGetValue(key, out var previous);
            var glow = Ribbon(previous.glow, layer, a, b, new Color(color.r, color.g, color.b, color.a * 0.22f), 18, 46, bend, false);
            var line = Ribbon(previous.line, layer, a, b, color, 6, 18, bend, flow);
            ribbons[key] = (glow, line);
            glow.Born = line.Born = pendingBorn;
        }

        static ArrowGraphic Ribbon(ArrowGraphic g, RectTransform layer, Vector2 a, Vector2 b, Color color, float startWidth, float endWidth, float bend, bool flow)
        {
            if (g == null)
            {
                var go = Ui.Rect(layer, "Arrow").gameObject;
                go.AddComponent<CanvasRenderer>();
                g = go.AddComponent<ArrowGraphic>();
                Ui.Stretch(g.rectTransform);
                g.raycastTarget = false;
            }
            else g.enabled = true;
            g.color = color;
            g.Bend = bend;
            g.Flow = flow;
            g.Set(a, b, startWidth, endWidth);
            return g;
        }
    }

    /// <summary>A curved arrow mesh: a bezier ribbon widening toward a big head, fading in from its source.</summary>
    public sealed class ArrowGraphic : MaskableGraphic
    {
        Vector2 from, to;
        float startWidth, endWidth, phase;
        /// <summary>How far the curve bows, as a share of its length (sign = side).</summary>
        public float Bend = 0.16f;
        /// <summary>Bands of light run along the arrow toward its head.</summary>
        public bool Flow;
        /// <summary>When the arrow starts growing out from its source (negative: shown at once).</summary>
        public float Born = -1;
        const float Grow = 0.2f;

        float Grown => Born < 0 ? 1 : Anim.OutCubic(Mathf.Clamp01((Anim.Now - Born) / Grow));

        void Update()
        {
            if (Born >= 0 && Anim.Now - Born < Grow + 0.05f) { SetVerticesDirty(); }
            if (!Flow) return;
            phase += Anim.Dt * 1.4f;
            SetVerticesDirty();
        }

        public void Set(Vector2 a, Vector2 b, float w0, float w1)
        {
            from = a; to = b; startWidth = w0; endWidth = w1;
            SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            float grown = Grown;
            if (grown <= 0.01f) return;
            Vector2 fullTo = to;
            to = Vector2.Lerp(from, fullTo, grown); // growing out toward the target
            Populate(vh);
            to = fullTo;
        }

        void Populate(VertexHelper vh)
        {
            Vector2 d = to - from;
            float length = d.magnitude;
            if (length < 1) return;
            Vector2 normal = new Vector2(-d.y, d.x) / length;
            Vector2 control = (from + to) / 2 + normal * length * Bend;
            float headLength = Mathf.Min(endWidth * 2.4f, length * 0.35f);
            float tEnd = 1 - headLength / length;
            const int segments = 28;
            for (int i = 0; i <= segments; i++)
            {
                float t = tEnd * i / segments, k = i / (float)segments;
                Vector2 p = Point(t, control), side = Perp(Tangent(t, control));
                float half = Mathf.Lerp(startWidth, endWidth, k) / 2;
                var c = color;
                c.a *= Mathf.Lerp(0.25f, 1f, Mathf.SmoothStep(0, 1, k));
                if (Flow) c.a *= 0.62f + 0.38f * (0.5f + 0.5f * Mathf.Sin((k * 5f - phase) * Mathf.PI * 2));
                vh.AddVert(p + side * half, c, Vector2.zero);
                vh.AddVert(p - side * half, c, Vector2.zero);
                if (i > 0)
                {
                    int v = i * 2;
                    vh.AddTriangle(v - 2, v - 1, v);
                    vh.AddTriangle(v - 1, v + 1, v);
                }
            }
            Vector2 baseCentre = Point(tEnd, control), dir = (to - baseCentre).normalized, across = Perp(dir);
            int h = vh.currentVertCount;
            vh.AddVert(baseCentre + across * endWidth * 1.45f, color, Vector2.zero);
            vh.AddVert(baseCentre - across * endWidth * 1.45f, color, Vector2.zero);
            vh.AddVert(to, color, Vector2.zero);
            vh.AddTriangle(h, h + 1, h + 2);
        }

        Vector2 Point(float t, Vector2 c) => (1 - t) * (1 - t) * from + 2 * (1 - t) * t * c + t * t * to;
        Vector2 Tangent(float t, Vector2 c) => (2 * (1 - t) * (c - from) + 2 * t * (to - c)).normalized;
        static Vector2 Perp(Vector2 v) => new Vector2(-v.y, v.x);
    }
}
