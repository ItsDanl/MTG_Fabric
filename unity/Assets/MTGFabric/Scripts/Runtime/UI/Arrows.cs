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

        // The table opts in per view. Repaint retained arrows too: a style switch is not a new attack.
        bool useOrreryTracers;
        public bool UseOrreryTracers
        {
            get => useOrreryTracers;
            set
            {
                if (useOrreryTracers == value) return;
                useOrreryTracers = value;
                foreach (var pair in ribbons.Values)
                {
                    Paint(pair.glow, pair.line);
                    pair.glow.SetVerticesDirty();
                    pair.line.SetVerticesDirty();
                }
            }
        }

        void Paint(ArrowGraphic glow, ArrowGraphic line)
        {
            glow.Tracer = useOrreryTracers ? ArrowGraphic.TracerPass.Halo : ArrowGraphic.TracerPass.Off;
            line.Tracer = useOrreryTracers ? ArrowGraphic.TracerPass.Core : ArrowGraphic.TracerPass.Off;
        }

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

        /// <summary>
        /// An attack on its way to a player: a thin trail of embers from <paramref name="a"/> along the lane between the
        /// mats (<paramref name="lane"/>), up or down beside the target's mat (<paramref name="side"/>) and round into the
        /// rim of their portrait. World points. The lane part lies under the seam's words, the rest above the mats.
        /// </summary>
        public void Trail(RectTransform under, Vector3 a, float lane, float side, Vector3 b, Vector2 face, Color color, string id, float delay)
        {
            Vector2 Here(float x, float y) => layer.InverseTransformPoint(new Vector3(x, y, a.z));
            Vector2 end = Here(b.x, b.y), corner = Here(side, lane);
            var path = Round(new[] { Here(a.x, a.y), Here(a.x, lane), corner, end + face.normalized * 46, end }, out int turn);
            for (int part = 0; part < 2; part++)
            {
                string key = id + (part == 0 ? "" : "~");
                drawn.Add(key);
                if (!born.TryGetValue(key, out float t)) { born[key] = t = Anim.Now + delay; lastDrawn[key] = Anim.Now; }
                ribbons.TryGetValue(key, out var old);
                var line = Ribbon(old.line, part == 0 ? under : layer, path[0], path[path.Length - 1], color, 46, 46, 0, false);
                line.Plain = true;
                line.material = FxQuad.MaterialFor(FxShape.Stream);
                line.Born = t;
                line.Follow(path, part == 0 ? 0 : turn, part == 0 ? turn : path.Length - 1);
                ribbons[key] = (line, line);
            }
        }

        /// <summary>The points of a line with its corners rounded. <paramref name="turn"/>: where it leaves the second corner's lane.</summary>
        static Vector2[] Round(Vector2[] corners, out int turn)
        {
            var path = new List<Vector2> { corners[0] };
            turn = 0;
            for (int i = 1; i < corners.Length - 1; i++)
            {
                Vector2 into = corners[i] - corners[i - 1], away = corners[i + 1] - corners[i];
                float most = i == 1 ? 26 : i == 2 ? 90 : 46;
                float r = Mathf.Min(most, Mathf.Min(into.magnitude, away.magnitude) * 0.5f);
                Vector2 p = corners[i] - into.normalized * r, q = corners[i] + away.normalized * r;
                if (i == 2) turn = path.Count;
                for (int k = 0; k <= 10; k++)
                {
                    float t = k / 10f;
                    path.Add(Vector2.Lerp(Vector2.Lerp(p, corners[i], t), Vector2.Lerp(corners[i], q, t), t));
                }
            }
            path.Add(corners[corners.Length - 1]);
            return path.ToArray();
        }

        /// <summary>Between two points: twisted gold (<paramref name="braid"/>, two creatures joined in a fight).
        /// It leaves along <paramref name="leave"/> and swings round to come in against <paramref name="face"/>, the way the target's edge looks.</summary>
        public void Thread(RectTransform under, Vector3 a, Vector2 leave, Vector3 b, Vector2 face, Color color, string id, float delay)
        {
            drawn.Add(id);
            if (!born.TryGetValue(id, out float t)) { born[id] = t = Anim.Now + delay; lastDrawn[id] = Anim.Now; }
            ribbons.TryGetValue(id, out var old);
            Vector2 p = under.InverseTransformPoint(a), q = under.InverseTransformPoint(b);
            var line = Ribbon(old.line, under, p, q, color, 46, 46, 0, false);
            line.Plain = true;
            float far = (q - p).magnitude;
            // It bows a little even when its ends face each other.
            Vector2 bow = Perp(q - p) * 0.22f;
            line.Curve(p + leave.normalized * far * 0.4f + bow, q + face.normalized * far * 0.4f + bow);
            line.Braid = true;
            line.material = FxQuad.MaterialFor(FxShape.Stream);
            line.Born = t;
            ribbons[id] = (line, line);
        }

        static Vector2 Perp(Vector2 v) => new Vector2(-v.y, v.x);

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
            Draw(from, pointer, new Color(0.36f, 0.9f, 0.6f, 0.95f), dragLayer, "pointer");
        }

        public void ClearDrag() { if (dragLayer) Hide("pointer"); }

        /// <summary>
        /// Draws an arrow between two UI elements (from their centres, stopping short of the target).
        /// <paramref name="bend"/>: how far the curve bows (negative = the other way, so several arrows don't overlap);
        /// <paramref name="flow"/>: light runs along it toward the target (attacks and blocks).
        /// </summary>
        /// <paramref name="delay"/>: a new arrow waits this long before growing out (e.g. until the spell has
        /// arrived in the spotlight, so cause comes before effect).
        public void StackLink(RectTransform from, RectTransform to, RectTransform rail, Color color, float delay)
        {
            if (from == null || to == null || !rail.gameObject.activeInHierarchy) return;
            Draw(from, to, color, delay: delay, rail: rail);
        }

        public void Draw(RectTransform from, RectTransform to, Color color, float bend = 0.16f, bool flow = false, float delay = 0, string id = null, Vector2 headShift = default, bool portrait = false, bool dashed = false, RectTransform rail = null)
        {
            if (from == null || to == null) return;
            // By what it means (attacker > defender) when the caller says so: widgets can be rebuilt between states.
            string key = (id ?? from.GetInstanceID() + ">" + to.GetInstanceID()) + ":" + ColorUtility.ToHtmlStringRGB(color);
            drawn.Add(key);
            if (!born.TryGetValue(key, out float t)) { born[key] = t = Anim.Now + delay; lastDrawn[key] = Anim.Now; }
            pendingBorn = t;
            pendingShift = headShift;
            Draw(from, to, color, layer, key, bend, flow, portrait, dashed, rail);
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
            return pill.rectTransform;
        }

        void Draw(RectTransform from, RectTransform to, Color color, RectTransform layer, string key, float bend = 0.16f, bool flow = false, bool portrait = false, bool dashed = false, RectTransform rail = null)
        {
            if (from == null || to == null) return;
            Vector2 a = layer.InverseTransformPoint(from.TransformPoint(from.rect.center));
            Vector2 b = layer.InverseTransformPoint(to.TransformPoint(to.rect.center));
            if ((b - a).magnitude < 30) return;
            if (rail != null)
            {
                // Join stack objects in the left gutter. Never cross another entry's text.
                float edge = layer.InverseTransformPoint(rail.TransformPoint(rail.rect.min)).x;
                a.x = b.x = edge + 2;
                float dy = b.y - a.y;
                if (Mathf.Abs(dy) < 1) return;
                bend = 20 / dy;
            }
            else // Work in the target's own axes so tapped cards, scaled UI and portrait rings land on
            // their real visible edge. Zero-area pointer anchors are intentionally unchanged.
            if (useOrreryTracers && to.rect.width > 1 && to.rect.height > 1)
            {
                var d = (b - a).normalized;
                Vector2 shifted = b + new Vector2(-d.y, d.x) * pendingShift.x;
                Vector2 center = to.rect.center;
                Vector2 source = (Vector2)to.InverseTransformPoint(layer.TransformPoint(a)) - center;
                Vector2 fan = (Vector2)to.InverseTransformPoint(layer.TransformPoint(shifted)) - center;
                var land = OrreryTracer.Landing(source, to.rect.size * 0.5f, fan, portrait, out var inner);
                b = layer.InverseTransformPoint(to.TransformPoint(center + land));
                Vector2 aim = layer.InverseTransformPoint(to.TransformPoint(center + inner));
                // Leaves from the source's edge: a line never runs across the card it comes from.
                if (from.rect.width > 1 && from.rect.height > 1)
                {
                    Vector2 middle = from.rect.center;
                    var exit = OrreryTracer.Landing((Vector2)from.InverseTransformPoint(layer.TransformPoint(b)) - middle, from.rect.size * 0.5f, Vector2.zero, false);
                    Vector2 edge = layer.InverseTransformPoint(from.TransformPoint(middle + exit));
                    if (Vector2.Dot(b - edge, b - a) > 0) a = edge;
                }
                a = OrreryTracer.MarkerStart(a, b, aim);
            }
            else
            {
                // Several arrows at one target (attackers at a player) land side by side, so they can be counted.
                // (sideways to the arrow, so they spread across the target however the arrows come in)
                if (pendingShift.x != 0) { var d = (b - a).normalized; b += new Vector2(-d.y, d.x) * pendingShift.x; }
                // Stop at the target's edge, not its middle: the head never covers what it points at (a life total,
                // the card's art). Pointer targets (dragging) have no size and keep their point.
                float k = to.lossyScale.x / Mathf.Max(0.0001f, layer.lossyScale.x);
                float radius = Mathf.Min(to.rect.width, to.rect.height) * 0.5f * k;
                // The head lands on the target itself (just inside its edge), so it is never ambiguous which card is meant.
                if (radius > 1 && (b - a).magnitude > radius + 40) b -= (b - a).normalized * (radius * 0.45f);
            }
            if (flow && useOrreryTracers && !dashed && rail == null)
            {
                // The same living line an attack has, in this colour: its light runs to what is chosen.
                ribbons.TryGetValue(key, out var old);
                var stream = Ribbon(old.line, layer, a, b, color, 46, 46, 0, false);
                stream.Plain = stream.Braid = true; // one line, not many: the full strand
                Vector2 bow = (a + b) / 2 + Perp(b - a) * bend;
                stream.Curve(Vector2.Lerp(a, bow, 2 / 3f), Vector2.Lerp(b, bow, 2 / 3f));
                stream.material = FxQuad.MaterialFor(FxShape.Stream);
                stream.Born = pendingBorn;
                ribbons[key] = (stream, stream);
                return;
            }
            // The tracer has a narrow dark underlay for separation; legacy modes keep their existing glow.
            ribbons.TryGetValue(key, out var previous);
            var glow = Ribbon(previous.glow, layer, a, b, new Color(color.r, color.g, color.b, color.a * 0.22f), rail ? 4 : 18, rail ? 6 : 46, bend, false);
            var line = Ribbon(previous.line, layer, a, b, color, rail ? 2 : 6, rail ? 4 : 18, bend, flow);
            glow.Dashed = line.Dashed = dashed;
            Paint(glow, line);
            if (rail) glow.Tracer = line.Tracer = ArrowGraphic.TracerPass.Off;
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
        internal enum TracerPass { Off, Halo, Core }
        internal TracerPass Tracer;
        internal bool Dashed;
        internal bool Plain, Braid;
        Vector2 from, to, leaving, coming;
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
            if (Plain) FxQuad.Clock();
            if (!Flow) return;
            phase += Anim.Dt * 1.4f;
            SetVerticesDirty();
        }

        public void Set(Vector2 a, Vector2 b, float w0, float w1)
        {
            if (Plain && from == a && to == b) return;
            from = a; to = b; startWidth = w0; endWidth = w1;
            SetVerticesDirty();
        }

        /// <summary>The two handles of a Plain line's curve.</summary>
        internal void Curve(Vector2 first, Vector2 second)
        {
            if (leaving == first && coming == second) return;
            leaving = first; coming = second;
            SetVerticesDirty();
        }

        Vector2[] path;
        int first, last;

        /// <summary>Draws a stretch of a longer line, so that two layers can share one.</summary>
        internal void Follow(Vector2[] points, int from, int to)
        {
            if (path != null && first == from && last == to && System.Linq.Enumerable.SequenceEqual(path, points)) return;
            path = points; first = from; last = to;
            SetVerticesDirty();
        }

        // A stream along the curve (FxShape.Stream), measured along its length so the light runs at an even pace.
        void Stream(VertexHelper vh, float grown)
        {
            int steps = path != null ? path.Length - 1 : 14;
            Vector2 At(float t) { float u = 1 - t; return u * u * u * from + 3 * u * u * t * leaving + 3 * u * t * t * coming + t * t * t * to; }
            var points = path ?? new Vector2[steps + 1];
            var along = new float[steps + 1];
            for (int i = 0; i <= steps; i++)
            {
                if (path == null) points[i] = At(grown * i / steps);
                if (i > 0) along[i] = along[i - 1] + (points[i] - points[i - 1]).magnitude;
            }
            float length = Mathf.Max(1, along[steps]), seed = Braid ? 0 : from.x * 0.137f % 7;
            int from0 = path != null ? first : 0, to0 = path != null ? last : steps;
            for (int i = from0; i <= to0; i++)
            {
                if (path != null && along[i] > length * grown + 60) break; // growing out along its way
                Vector2 way = (points[Mathf.Min(i + 1, steps)] - points[Mathf.Max(i - 1, 0)]).normalized, side = Perp(way) * startWidth / 2;
                var uv = new Vector4(along[i] / length, 0, seed, Braid ? length : -length);
                FxQuad.Vertex(vh, points[i] - side, color, uv);
                uv.y = 1;
                FxQuad.Vertex(vh, points[i] + side, color, uv);
                if (i == from0) continue;
                int v = (i - from0) * 2;
                vh.AddTriangle(v - 2, v - 1, v + 1);
                vh.AddTriangle(v - 2, v + 1, v);
            }
        }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            float grown = Grown;
            if (grown <= 0.01f) return;
            if (Plain) { Stream(vh, grown); return; }
            if (Tracer != TracerPass.Off)
            {
                OrreryTracer.Append(vh, from, Vector2.Lerp(from, to, grown), Bend, color, Tracer == TracerPass.Halo, Flow, phase, Dashed);
                return;
            }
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

    /// <summary>
    /// Paint only. Both passes share the same centreline and swept point; the halo falls away at its
    /// outer edges instead of drawing another large, hard triangle. No textures or per-frame objects.
    /// </summary>
    public static class OrreryTracer
    {
        // Coordinates relative to the target centre. Compress fan offsets smoothly instead of piling
        // outer attackers onto one clamped point. The inset keeps the tip touching, not hovering short.
        public static Vector2 Landing(Vector2 source, Vector2 half, Vector2 fan, bool portrait) =>
            Landing(source, half, fan, portrait, out _);

        public static Vector2 Landing(Vector2 source, Vector2 half, Vector2 fan, bool portrait, out Vector2 inner)
        {
            inner = Vector2.zero;
            if (half.x <= 0 || half.y <= 0) return Vector2.zero;
            var p = new Vector2(source.x / half.x, source.y / half.y);
            if (p.sqrMagnitude < 0.000001f) return Vector2.zero;
            var f = new Vector2(fan.x / half.x, fan.y / half.y);
            // Keep the fan interior to the source even when the widgets overlap. Rays from a
            // just-inside source therefore pick the same side as from a just-outside source.
            float reach = portrait ? p.magnitude : Mathf.Max(Mathf.Abs(p.x), Mathf.Abs(p.y));
            var limit = Mathf.Min(0.84f, reach * 0.78f);
            f /= 1f + f.magnitude / limit;
            inner = Vector2.Scale(f, half);
            var v = p - f;
            float t;
            if (portrait)
            {
                float vv = Vector2.Dot(v, v), fv = Vector2.Dot(f, v);
                t = (1f - f.sqrMagnitude) / (Mathf.Sqrt(fv * fv + vv * (1f - f.sqrMagnitude)) + fv);
            }
            else
            {
                float tx = Mathf.Abs(v.x) < 0.00001f ? float.PositiveInfinity : ((v.x > 0 ? 1f : -1f) - f.x) / v.x;
                float ty = Mathf.Abs(v.y) < 0.00001f ? float.PositiveInfinity : ((v.y > 0 ? 1f : -1f) - f.y) / v.y;
                t = Mathf.Min(tx, ty);
            }
            return Vector2.Scale(f + v * (0.975f * t), half);
        }

        // A very close or overlapping attacker still has a short, inbound indicator. Never
        // extend more than this outside the rim; the endpoint and target identity cannot change.
        public static Vector2 MarkerStart(Vector2 source, Vector2 rim, Vector2 inner)
        {
            const float minimumRun = 24f;
            Vector2 outward = (rim - inner).normalized;
            if (outward.sqrMagnitude == 0f || Vector2.Dot(source - rim, outward) >= minimumRun) return source;
            return rim + outward * minimumRun;
        }

        public static void Append(VertexHelper mesh, Vector2 from, Vector2 to, float bend,
            Color color, bool halo, bool flow, float phase, bool dashed = false)
        {
            Vector2 d = to - from;
            float length = d.magnitude;
            if (length < 1f) return;
            // Equivalent quadratic Bezier to the regular ribbon, with a common shoulder for both layers.
            Vector2 bow = new Vector2(-d.y, d.x) * (2f * bend);
            float head = Mathf.Min(19f, length * 0.32f);
            float end = 1f - head / length;
            Vector2 neck = from + d * end + bow * (end * (1f - end));
            Vector2 dir = (to - neck).normalized;
            Vector2 across = Vector2.zero;
            float scale = Mathf.Min(1f, length / 24f);
            float shaftLength = length * end;
            void Slice(float x, bool connect)
            {
                float k = x / shaftLength, t = end * k;
                Vector2 p = from + d * t + bow * (t * (1f - t));
                Vector2 tangent = (d + bow * (1f - 2f * t)).normalized;
                across = new Vector2(-tangent.y, tangent.x);
                // Narrow the first few units to avoid a hard start cap. Add a dark, soft lip
                // so the semantic color holds its own against pale cards and beveled surfaces.
                float taper = Mathf.Lerp(0.18f, 1f, Mathf.SmoothStep(0, 1, Mathf.Clamp01(x / 8f)));
                float half = (Mathf.Lerp(2.25f, 2.7f, k) + (halo ? 2.35f : 0f)) * scale * taper;
                var c = halo ? new Color(0.034f, 0.038f, 0.049f, Mathf.Clamp01(color.a * 3.7f)) : color;
                c.a *= Mathf.Lerp(0.79f, 1f, Mathf.SmoothStep(0, 1, k));
                if (flow) c.a *= 0.9f + 0.1f * (0.5f + 0.5f * Mathf.Sin((k * 2.25f - phase) * Mathf.PI * 2));
                var edge = c;
                edge.a *= halo ? 0f : 0.92f;
                int v = mesh.currentVertCount;
                mesh.AddVert(p + across * half, edge, Vector2.zero);
                mesh.AddVert(p, c, Vector2.zero);
                mesh.AddVert(p - across * half, edge, Vector2.zero);
                if (!connect) return;
                for (int j = v; j < v + 2; j++)
                {
                    mesh.AddTriangle(j - 3, j - 2, j);
                    mesh.AddTriangle(j - 2, j + 1, j);
                }
            }

            // Spell targeting uses a broken stem as a second cue besides its rose tint. Draw
            // matched solid caps at both ends, and leave compact near-rim markers unbroken.
            if (dashed && shaftLength >= 88f)
            {
                const float step = 36f;
                int count = Mathf.Clamp(Mathf.FloorToInt((shaftLength - 20f) / step), 1, 57);
                for (int i = 0; i < count; i++)
                {
                    float a = i * step, b = a + step * 0.69f;
                    Slice(a, false); Slice((a + b) * 0.5f, true); Slice(b, true);
                }
                Slice(count * step, false); Slice(shaftLength - 8f, true); Slice(shaftLength, true);
            }
            else
            {
                const int segments = 28;
                // Sample the short taper independently; it would be undersampled on a long line.
                float start = Mathf.Min(8f, shaftLength * 0.35f);
                Slice(0, false); Slice(start * 0.5f, true);
                for (int i = 0; i <= segments; i++)
                    Slice(Mathf.Lerp(start, shaftLength, i / (float)segments), true);
            }

            // Reuse the three vertices at the neck. Only the very tip catches an ivory glint.
            int h = mesh.currentVertCount;
            Vector2 swept = neck - dir * (head * 0.14f);
            float wing = Mathf.Min(8.8f, head * 0.47f) * (halo ? 1.21f : 1f);
            var rim = color;
            if (halo) rim.a = 0;
            var tip = halo ? new Color(0.045f, 0.049f, 0.060f, color.a) : Color.Lerp(color, new Color(1f, 0.95f, 0.83f, color.a), 0.16f);
            mesh.AddVert(swept + across * wing, rim, Vector2.zero);
            mesh.AddVert(swept - across * wing, rim, Vector2.zero);
            mesh.AddVert(to, tip, Vector2.zero);
            mesh.AddTriangle(h, h - 3, h + 2);
            mesh.AddTriangle(h - 3, h - 2, h + 2);
            mesh.AddTriangle(h - 2, h - 1, h + 2);
            mesh.AddTriangle(h - 1, h + 1, h + 2);
        }
    }
}
