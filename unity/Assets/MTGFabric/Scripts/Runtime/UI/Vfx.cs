using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace MTGFabric.UI
{
    /// <summary>The three standard moments (something arrives, mends or is struck), each composed from TableFx shapes.</summary>
    public static class SpellPulse
    {
        public enum Style { Arrival, Restore, Strike }

        public static void Play(RectTransform layer, Vector3 point, Color tint, float radius, Style style)
        {
            var hot = Color.Lerp(tint, Color.white, 0.35f);
            switch (style)
            {
                case Style.Arrival:
                    FxQuad.Play(layer, FxShape.Shock, point, Vector2.one * radius * 3f, tint, 0.45f);
                    break;
                case Style.Restore:
                    FxQuad.Play(layer, FxShape.Rise, point, Vector2.one * radius * 3f, tint, 0.65f);
                    break;
                case Style.Strike:
                    FxQuad.Play(layer, FxShape.Shock, point, Vector2.one * radius * 3f, tint, 0.36f);
                    FxQuad.Play(layer, FxShape.Flare, point, Vector2.one * radius * 4.2f, hot, 0.22f);
                    break;
            }
        }
    }

    /// <summary>
    /// Summoning sickness: small "z"s rise from the card's top corner and fade, now and then, like a sleeping
    /// creature. Purely visual, never blocks the pointer.
    /// </summary>
    public sealed class SleepZ : MonoBehaviour
    {
        public float Size = 18;
        float next;

        void Update()
        {
            if (Anim.Now < next) return;
            next = Anim.Now + 0.6f + Random.value * 0.4f;
            var t = Ui.Text(transform, "z", Size * Random.Range(0.8f, 1.2f), new Color(0.82f, 0.9f, 1f, 1f), TextAlignmentOptions.Center, "z");
            t.raycastTarget = false;
            t.fontStyle = FontStyles.Bold | FontStyles.Italic;
            t.rectTransform.sizeDelta = new Vector2(Size, Size);
            t.gameObject.AddComponent<Drift>();
        }

        sealed class Drift : MonoBehaviour
        {
            float age;
            TextMeshProUGUI text;
            Vector2 start;

            void Start()
            {
                text = GetComponent<TextMeshProUGUI>();
                start = ((RectTransform)transform).anchoredPosition;
            }

            void Update()
            {
                age += Anim.Dt;
                const float life = 2.2f;
                if (age > life) { Destroy(gameObject); return; }
                float k = age / life;
                ((RectTransform)transform).anchoredPosition = start + new Vector2(Mathf.Sin(age * 3) * 6 + k * 14, k * 46);
                transform.localScale = Vector3.one * (0.6f + k * 0.7f);
                var c = text.color;
                c.a = k < 0.15f ? k / 0.15f : k < 0.6f ? 1 : 1 - (k - 0.6f) / 0.4f;
                text.color = c;
            }
        }
    }
}

namespace MTGFabric.UI
{
    /// <summary>
    /// Ambient motes: a few dozen faint, warm specks of light drifting upward and swaying, like dust in a beam of
    /// light. One component draws them all (no per-mote objects created after start), never blocks the pointer.
    /// </summary>
    public sealed class Motes : MonoBehaviour
    {
        public int Count = 40;
        public Color Tint = new Color(0.86f, 0.98f, 0.9f, 0.35f); // ECLIPSE: pale jade light
        RectTransform[] motes;
        Vector2[] speed;
        float[] phase, size;
        RectTransform area;
        bool hidden;

        void Start()
        {
            area = (RectTransform)transform;
            motes = new RectTransform[Count];
            speed = new Vector2[Count];
            phase = new float[Count];
            size = new float[Count];
            for (int i = 0; i < Count; i++)
            {
                var img = Ui.Panel(transform, "Mote", Tint, false);
                img.sprite = Theme.Dot;
                motes[i] = img.rectTransform;
                Respawn(i, true);
            }
        }

        void Respawn(int i, bool anywhere)
        {
            var r = area.rect;
            size[i] = Random.Range(3f, 9f);
            motes[i].sizeDelta = new Vector2(size[i], size[i]) * 2.5f;
            motes[i].anchoredPosition = new Vector2(Random.Range(r.xMin, r.xMax), anywhere ? Random.Range(r.yMin, r.yMax) : r.yMin - 10);
            speed[i] = new Vector2(Random.Range(-4f, 4f), Random.Range(6f, 18f));
            phase[i] = Random.value * 10;
            var img = motes[i].GetComponent<UnityEngine.UI.Image>();
            var c = Tint; c.a *= Random.Range(0.4f, 1f);
            img.color = c;
        }

        void Update()
        {
            if (motes == null) return;
            if (hidden != Anim.Reduced)
            {
                hidden = Anim.Reduced;
                foreach (var m in motes) m.gameObject.SetActive(!hidden);
            }
            if (hidden) return;
            float dt = Anim.Dt, t = Anim.Now;
            float top = area.rect.yMax + 10;
            for (int i = 0; i < motes.Length; i++)
            {
                var p = motes[i].anchoredPosition;
                p += new Vector2(speed[i].x + Mathf.Sin(t * 0.7f + phase[i]) * 8, speed[i].y) * dt;
                motes[i].anchoredPosition = p;
                if (p.y > top) Respawn(i, false);
            }
        }
    }

    /// <summary>Slow drift and zoom over a picture (the "Ken Burns" effect): the menu backdrop is never still.</summary>
    public sealed class KenBurns : MonoBehaviour
    {
        public Rect Base = new Rect(0.1f, 0.5f, 0.8f, 0.34f);
        UnityEngine.UI.RawImage image;

        void Awake() => image = GetComponent<UnityEngine.UI.RawImage>();

        void Update()
        {
            float t = Anim.Reduced ? 0 : Anim.Now;
            float zoom = 1 - 0.08f * (0.5f + 0.5f * Mathf.Sin(t * 0.05f));
            var size = new Vector2(Base.width * zoom, Base.height * zoom);
            var centre = Base.center + new Vector2(Mathf.Sin(t * 0.031f), Mathf.Cos(t * 0.023f)) * 0.03f;
            image.uvRect = new Rect(centre - size / 2, size);
        }
    }

    /// <summary>A short shockwave: something landed or was hit here. Size is the visible width at its largest.</summary>
    public static class ImpactRing
    {
        static readonly Color Jade = new Color(0.44f, 0.86f, 0.66f, 1);

        public static void Spawn(RectTransform layer, Vector3 world, float size, float delay) => Spawn(layer, world, size, delay, Jade);

        public static void Spawn(RectTransform layer, Vector3 world, float size, float delay, Color tint) =>
            FxQuad.Play(layer, FxShape.Shock, world, Vector2.one * size * 1.5f, tint, 0.36f, delay);
    }

    /// <summary>
    /// "This is where it comes from": rings keep pulsing out of a permanent while its ability waits on the stack.
    /// Follows the card if the table re-lays out; destroy the returned object to stop it.
    /// </summary>
    public sealed class SourceBeacon : MonoBehaviour
    {
        const float Reach = 26;
        RectTransform target;
        CardWidget card;
        Image light;
        Color tint;

        /// <summary>Its card's own edge lights up and breathes, for as long as its ability is the one being read.</summary>
        public static GameObject Begin(RectTransform layer, RectTransform target, Color tint)
        {
            var light = EdgeLight.On(Ui.Panel(layer, "Source Beacon", Color.clear, false), 6, Reach, 3);
            var b = light.gameObject.AddComponent<SourceBeacon>();
            b.target = target;
            b.light = light;
            b.tint = Color.Lerp(tint, Color.white, 0.15f);
            b.Update();
            return light.gameObject;
        }

        void Update()
        {
            if (target == null) { Destroy(gameObject); return; }
            if (card == null) card = target.GetComponentInParent<CardWidget>() ?? target.GetComponentInChildren<CardWidget>();
            if (card == null) { light.color = Color.clear; return; }
            var face = card.Turn != null ? card.Turn : (RectTransform)card.transform;
            transform.SetPositionAndRotation(face.position, face.rotation);
            float high = card.CardHeight * face.lossyScale.y / Mathf.Max(0.0001f, transform.parent.lossyScale.y);
            light.rectTransform.sizeDelta = new Vector2(high * CardWidget.BaseWidth / CardWidget.BaseHeight, high) + Vector2.one * (2 * Reach);
            var c = tint;
            c.a = Anim.Reduced ? 0.9f : 0.78f + 0.22f * Mathf.Sin(Anim.Now * 5);
            light.color = c;
        }
    }
    /// <summary>
    /// A tossed coin: it rises and falls while spinning (a flat disc seen edge-on in between, so its width follows
    /// |cos|), slows down, and lands showing face A or face B. <see cref="Landed"/> runs once when it stops.
    /// </summary>
    public sealed class CoinFlip : MonoBehaviour
    {
        public RectTransform Coin, FaceA, FaceB;
        public bool LandOnA = true;
        public float Duration = 1.9f, Height = 110;
        public System.Action Landed;
        float t;
        bool done;

        void Update()
        {
            if (done || Coin == null) return;
            t += Anim.Reduced ? Duration : Anim.Dt; // reduced motion: the result at once, Landed still runs
            float k = Mathf.Clamp01(t / Duration);
            float e = 1 - Mathf.Pow(1 - k, 3);                 // spins fast, then settles
            int halfTurns = LandOnA ? 10 : 11;                  // even: face A up at the end; odd: face B
            float angle = e * halfTurns * Mathf.PI;
            float c = Mathf.Cos(angle);
            bool showA = c >= 0;
            FaceA.gameObject.SetActive(showA);
            FaceB.gameObject.SetActive(!showA);
            float lift = Mathf.Sin(Mathf.Min(1, k * 1.15f) * Mathf.PI); // up and back down, a little before the end
            Coin.localScale = new Vector3(Mathf.Max(0.04f, Mathf.Abs(c)), 1, 1) * (1 + 0.22f * lift);
            Coin.anchoredPosition = new Vector2(0, Height * lift);
            if (k >= 1)
            {
                done = true;
                Coin.localScale = Vector3.one;
                Coin.anchoredPosition = Vector2.zero;
                Juice.Punch(Coin, 0.18f);
                Landed?.Invoke();
            }
        }
    }

    /// <summary>Waiting: a soft gold ring with the five mana symbols slowly circling it (the loading screen).</summary>
    public sealed class LoadingOrbit : MonoBehaviour
    {
        RectTransform[] symbols;
        float radius;

        public static RectTransform Create(Transform parent, float size)
        {
            var root = Ui.Rect(parent, "Loading Orbit");
            root.sizeDelta = new Vector2(size, size);
            var ring = Ui.Panel(root, "Ring", new Color(Theme.Gold.r, Theme.Gold.g, Theme.Gold.b, 0.55f), false);
            ring.sprite = Theme.Ring;
            Ui.Stretch(ring.rectTransform);
            var inner = Ui.Panel(root, "Inner Ring", new Color(Theme.Gold.r, Theme.Gold.g, Theme.Gold.b, 0.25f), false);
            inner.sprite = Theme.Ring;
            Ui.Stretch(inner.rectTransform, size * 0.22f, size * 0.22f, size * 0.22f, size * 0.22f);
            var o = root.gameObject.AddComponent<LoadingOrbit>();
            o.radius = size * 0.41f;
            var colours = new[] { "W", "U", "B", "R", "G" };
            o.symbols = new RectTransform[colours.Length];
            for (int i = 0; i < colours.Length; i++)
            {
                var t = Ui.Text(root, Icons.ManaCost("{" + colours[i] + "}"), size * 0.17f, Color.white, TextAlignmentOptions.Center, "Mana " + colours[i]);
                t.rectTransform.sizeDelta = new Vector2(size * 0.24f, size * 0.24f);
                t.textWrappingMode = TextWrappingModes.NoWrap;
                t.overflowMode = TextOverflowModes.Overflow;
                o.symbols[i] = t.rectTransform;
            }
            return root;
        }

        void Update()
        {
            float a0 = Anim.Now * 0.9f;
            for (int i = 0; i < symbols.Length; i++)
            {
                float a = a0 + i * Mathf.PI * 2 / symbols.Length;
                symbols[i].anchoredPosition = new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * radius;
                // Each symbol swells as it passes the top, so the eye follows the circle.
                float s = 1 + 0.25f * Mathf.Max(0, Mathf.Sin(a));
                symbols[i].localScale = new Vector3(s, s, 1);
            }
        }
    }

    /// <summary>A line of tips that changes every few seconds (fading out and in), for waiting screens.</summary>
    public sealed class TipCycler : MonoBehaviour
    {
        static readonly string[] Tips =
        {
            "Space passes. Enter passes the turn but stops if an opponent acts; Shift+Enter passes no matter what.",
            "Hold Ctrl for full control: you get every chance to act while it is held.",
            "Point at any card to read it. Double-faced cards show their other side too.",
            "Drag a creature onto a player or planeswalker to choose whom it attacks.",
            "Z undoes what the rules allow. Esc cancels, or opens the menu.",
            "Import a deck in Decks: paste Moxfield's text export.",
            "Click a step on the phase ladder to stop there (top half: their turns, bottom half: yours).",
            "Click your portrait to send an emote.",
        };
        TextMeshProUGUI text;
        int index = -1;
        float shownAt = -99;

        void Awake() => text = GetComponent<TextMeshProUGUI>();

        void OnEnable() { shownAt = -99; }

        void Update()
        {
            float age = Anim.Now - shownAt;
            if (age > 5.5f)
            {
                index = (index + 1) % Tips.Length;
                text.text = "<color=#6FDCA8>Tip</color>  " + Tips[index];
                shownAt = Anim.Now;
                age = 0;
            }
            text.alpha = Mathf.Clamp01(Mathf.Min(age / 0.4f, (5.5f - age) / 0.4f));
        }
    }

}

namespace MTGFabric.UI
{
    /// <summary>
    /// Mana travelling: a glowing orb in the mana's colour pops out of the land (or creature) that was tapped,
    /// leaves a streaming tail, and is pulled into what it pays for (the spell being cast, the stack spotlight, or the
    /// player's mana pool), where it flashes. Never blocks clicks.
    /// </summary>
    public sealed class ManaOrb : MonoBehaviour
    {
        public static readonly Color White = new Color(1f, 0.96f, 0.78f), Blue = new Color(0.35f, 0.66f, 1f),
            Black = new Color(0.72f, 0.5f, 0.86f), Red = new Color(1f, 0.42f, 0.28f), Green = new Color(0.4f, 0.9f, 0.42f),
            Colorless = new Color(0.86f, 0.84f, 0.8f);

        public static Color ColorOf(char mana)
        {
            switch (char.ToUpperInvariant(mana))
            {
                case 'W': return White;
                case 'U': return Blue;
                case 'B': return Black;
                case 'R': return Red;
                case 'G': return Green;
                default: return Colorless;
            }
        }

        public static void Spawn(RectTransform layer, Vector3 from, RectTransform target, Color color, float delay, float size, System.Action onHit = null, System.Action onLand = null, string symbol = null)
        {
            if (layer == null || target == null) return;
            var rt = Ui.Rect(layer, "Mana Orb");
            rt.position = from;
            rt.sizeDelta = Vector2.zero;
            var orb = rt.gameObject.AddComponent<ManaOrb>();
            orb.layer = layer;
            orb.target = target;
            orb.color = color;
            orb.delay = delay;
            orb.size = size;
            orb.from = from;
            orb.lastTo = target.TransformPoint(target.rect.center);
            orb.onHit = onHit;
            orb.onLand = onLand;
            orb.flight = onHit != null ? Anim.Strike : Anim.ManaFlight;
            orb.symbol = symbol;
            // Above flying cards and lifted hand cards: an orb is never hidden behind what it flies over.
            var c = rt.gameObject.AddComponent<Canvas>();
            c.overrideSorting = true;
            c.sortingOrder = 35;
            c.additionalShaderChannels = AdditionalCanvasShaderChannels.TexCoord1 | AdditionalCanvasShaderChannels.Normal | AdditionalCanvasShaderChannels.Tangent;
        }

        System.Action onHit, onLand;
        float flight;

        RectTransform layer, target;
        Color color;
        string symbol;
        TMPro.TextMeshProUGUI mark;
        float delay, size, age;
        FxRibbon ribbon;
        Vector3 from, control;
        FxQuad bead;

        void Start()
        {
            bead = FxQuad.Steady((RectTransform)transform, FxShape.Orb, Vector2.one * size * 2.5f, new Color(color.r, color.g, color.b, 0)); // unseen until it sets off
            if (!string.IsNullOrEmpty(symbol))
            {
                // The mana's own symbol on the orb (a white sun, a green tree...): which mana it is, at a glance.
                mark = Ui.Text(transform, Icons.Mana(symbol), size * 0.68f, new Color(0.1f, 0.08f, 0.06f, 0f), TMPro.TextAlignmentOptions.Center, "Symbol");
                mark.raycastTarget = false;
                mark.rectTransform.sizeDelta = Vector2.one * size;
            }
            control = Anim.ArcControl(from, Destination(), 0.22f);
        }

        Vector3 lastTo;

        /// <summary>Where it is going: the target while it is shown, else where it last was (the casting card may
        /// have moved on to the stack: the orb still arrives, it never just vanishes).</summary>
        Vector3 Destination()
        {
            if (target != null && target.gameObject.activeInHierarchy) lastTo = target.TransformPoint(target.rect.center);
            return lastTo;
        }

        void Update()
        {
            age += Anim.Dt;
            float local = age - delay;
            if (local < 0) return;
            const float pop = 0.06f;
            Vector3 to = Destination();
            float progress = Mathf.Clamp01((local - pop) / flight);
            float eased = Anim.InOutCubic(progress) * 0.6f + Anim.InCubic(progress) * 0.4f;
            if (Anim.Reduced)
            {
                // Keep the arrival callbacks on the same clock even when motion is suppressed.
                SetAlpha(0);
                if (local >= pop + flight) Land(to);
                return;
            }
            if (local < pop)
            {
                // Pops out of the source.
                float k = Anim.OutBack(local / pop, 2f);
                transform.localScale = Vector3.one * k;
                SetAlpha(1);
                return;
            }
            transform.position = Anim.Arc(from, control, to, eased);
            transform.localScale = Vector3.one * (Mathf.Lerp(1f, 0.8f, eased) + .18f * Anim.Bump(eased));
            SetAlpha(1);
            if (ribbon == null) ribbon = FxRibbon.Create(layer, color, size * 1.15f);
            if (ribbon != null) ribbon.Set(from, control, to, eased - 0.42f, eased);
            if (progress >= 1f) Land(to);
        }

        void Land(Vector3 to)
        {
            if (!Anim.Reduced && layer != null)
            {
                // A blow lands hard (shock and glint); mana is simply absorbed.
                if (onHit != null) SpellPulse.Play(layer, to, color, size * 1.7f, SpellPulse.Style.Strike);
                else FxQuad.Play(layer, FxShape.Flare, to, Vector2.one * size * 3.2f, color, 0.24f);
            }
            onHit?.Invoke();
            onLand?.Invoke();
            Destroy(gameObject);
        }

        void SetAlpha(float a)
        {
            if (bead != null) bead.color = new Color(color.r, color.g, color.b, a);
            if (mark != null) mark.alpha = 0.9f * a;
        }

        void OnDestroy() { if (ribbon != null) ribbon.Release(); }
    }
}

namespace MTGFabric.UI
{
    /// <summary>
    /// A combat blow travelling to a player: a long bright streak (a hot core inside a coloured glow) shoots from the
    /// attacker to the portrait in a blink, then calls <c>onHit</c> (the portrait shakes, the number pops).
    /// </summary>
    public sealed class Slash : MonoBehaviour
    {
        RectTransform target;
        Vector3 from, lastTo;
        Color color;
        float age, flight = 0.13f;
        System.Action onHit;
        FxRibbon ribbon;

        public static void Spawn(RectTransform layer, Vector3 from, RectTransform target, Color color, System.Action onHit)
        {
            if (layer == null || target == null) return;
            var rt = Ui.Rect(layer, "Slash");
            rt.position = from;
            rt.sizeDelta = Vector2.zero;
            var s = rt.gameObject.AddComponent<Slash>();
            s.from = from;
            s.target = target;
            s.color = color;
            s.onHit = onHit;
            s.lastTo = target.TransformPoint(target.rect.center);
            s.ribbon = FxRibbon.Create(layer, color, 46f);
            s.Step();
        }

        void Update()
        {
            age += Anim.Dt;
            Step();
        }

        void Step()
        {
            if (target != null && target.gameObject.activeInHierarchy) lastTo = target.TransformPoint(target.rect.center);
            // One continuous cut from the attacker to the target: the head races there (accelerating into the hit),
            // the tail stays on the attacker until the head lands, then snaps after it and the streak is gone.
            float t = Mathf.Clamp01(age / flight);
            float head = Anim.InCubic(t) * 0.5f + t * 0.5f;
            float tail = Anim.InQuad(Mathf.Clamp01((age - flight * 0.6f) / (flight * 0.9f)));
            if (ribbon != null) ribbon.Set(from, (from + lastTo) * 0.5f, lastTo, tail, head);
            if (t >= 1f && onHit != null)
            {
                onHit.Invoke();
                onHit = null;
            }
            if (tail >= 1f) Destroy(gameObject);
        }

        void OnDestroy() { if (ribbon != null) ribbon.Release(); }
    }
}

namespace MTGFabric.UI
{
    /// <summary>One non-interactive canvas mesh per effects layer. Only decoration
    /// is recycled when many events arrive together. Orbs own their arrival callbacks.</summary>
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class Sparks : UnityEngine.UI.MaskableGraphic
    {
        const int Capacity = 320;
        const string LayerName = "Arc particles";

        struct Ember
        {
            public Vector2 Origin;
            public Vector3 Velocity;
            public float Born, Life, Radius, Rise;
            public Color Tint;
        }

        readonly Ember[] embers = new Ember[Capacity];
        readonly System.Random random = new System.Random(104729);
        int nextEmber, emberCount;
        public int LiveCount => emberCount;
        public override Texture mainTexture => Theme.Dot.texture;

        internal static Sparks For(RectTransform layer)
        {
            var existing = layer.Find(LayerName);
            if (existing != null) return existing.GetComponentInChildren<Sparks>(true);
            var host = Ui.Stretch(Ui.Rect(layer, LayerName));
            // Isolate the frequently changing mesh from the card layout and keep the
            // ribbon beneath the orb (35) and all decision layers (50+).
            var canvas = host.gameObject.AddComponent<Canvas>();
            canvas.overrideSorting = true;
            canvas.sortingOrder = 34;
            var mesh = Ui.Stretch(Ui.Rect(host, "Streaks")).gameObject.AddComponent<Sparks>();
            mesh.raycastTarget = false;
            return mesh;
        }

        float Unit() => (float)random.NextDouble();

        public static void Burst(RectTransform layer, Vector3 at, Color color, int count, float spread, float rise, float size = 12f)
        {
            if (!layer || Anim.Reduced || count <= 0) return;
            var mesh = For(layer);
            Vector2 centre = mesh.rectTransform.InverseTransformPoint(at);
            float start = mesh.Unit() * 2 * Mathf.PI;
            for (int i = 0; i < Mathf.Min(count, Capacity); i++)
            {
                // Even angular coverage with small jitter. A local generator keeps
                // decorative sampling out of Unity's shared random sequence.
                float angle = start + i * 2.399963f + .35f * mesh.Unit();
                var direction = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
                float speed = spread * Mathf.Lerp(5, 10, mesh.Unit());
                mesh.embers[mesh.nextEmber] = new Ember
                {
                    Origin = centre + direction * (mesh.Unit() * spread * .18f),
                    Velocity = new Vector3(direction.x, direction.y * .72f, mesh.Unit() * 1.5f - .55f) * speed,
                    Rise = rise * (.65f + .65f * mesh.Unit()),
                    Born = Anim.Now, Life = .28f + .31f * mesh.Unit(),
                    Radius = size * (.55f + mesh.Unit() * .65f), Tint = color
                };
                mesh.nextEmber = (mesh.nextEmber + 1) % Capacity;
                mesh.emberCount = Mathf.Min(Capacity, mesh.emberCount + 1);
            }
            mesh.SetVerticesDirty();
        }

        void LateUpdate()
        {
            if (emberCount == 0) return;
            float now = Anim.Now;
            if (Anim.Reduced) emberCount = 0;
            // Ember lifetimes differ. Compact only expired particles, with no allocations.
            int kept = 0;
            for (int i = 0; i < emberCount; i++)
            {
                var ember = embers[i];
                if (now - ember.Born < ember.Life) embers[kept++] = ember;
            }
            if (kept < emberCount) nextEmber = emberCount = kept;
            SetVerticesDirty();
        }

        // Damped motion with a third axis toward the viewer. Projection is relative
        // to the impact point so the illusion is identical at every seat and zoom.
        static Vector2 Project(Ember ember, float age, out float scale)
        {
            Vector3 travel = ember.Velocity * ((1 - Mathf.Exp(-6 * age)) / 6);
            scale = 320 / (320 - Mathf.Clamp(travel.z, -120, 96));
            float drift = ember.Rise * age - 45 * age * age;
            return ember.Origin + new Vector2(travel.x, travel.y + drift + travel.z * .28f) * scale;
        }

        protected override void OnPopulateMesh(UnityEngine.UI.VertexHelper mesh)
        {
            mesh.Clear();
            float now = Anim.Now;
            for (int i = 0; i < emberCount; i++)
            {
                var e = embers[i];
                float age = Mathf.Max(0, now - e.Born);
                float t = Mathf.Clamp01(age / e.Life);
                var point = Project(e, age, out float scale);
                var delta = Project(e, age + .038f, out _) - point;
                var axis = delta.sqrMagnitude > .001f ? delta.normalized : Vector2.up;
                float radius = e.Radius * scale * (.63f - .42f * t);
                var span = axis * (radius + Mathf.Min(radius * 4, delta.magnitude));
                var ink = e.Tint;
                ink.a *= 1 - t * t;
                Streak(mesh, point - span, point + span, radius, ink);
                var core = Color.Lerp(ink, Color.white, .86f - .56f * t);
                core.a = ink.a;
                Streak(mesh, point - span * .64f, point + span * .64f, radius * .34f, core);
            }
        }

        static void Streak(UnityEngine.UI.VertexHelper mesh, Vector2 a, Vector2 b, float half, Color tint)
        {
            var axis = (b - a).normalized;
            var n = Vector2.Perpendicular(axis) * half;
            int first = mesh.currentVertCount;
            mesh.AddVert(a - n, tint, new Vector2(0, 0));
            mesh.AddVert(a + n, tint, new Vector2(0, 1));
            mesh.AddVert(b + n, tint, new Vector2(1, 1));
            mesh.AddVert(b - n, tint, new Vector2(1, 0));
            mesh.AddTriangle(first, first + 1, first + 2);
            mesh.AddTriangle(first, first + 2, first + 3);
        }
    }

    /// <summary>A short shake of the whole table (a heavy hit): decays fast, never drifts.</summary>
    public sealed class ScreenShake : MonoBehaviour
    {
        RectTransform rt;
        Vector2 home;
        float age = -1, strength;

        public static void Play(RectTransform table, float pixels)
        {
            if (table == null || Anim.Reduced) return;
            var s = Ui.GetOrAdd<ScreenShake>(table.gameObject);
            if (s.age < 0) { s.rt = table; s.home = table.anchoredPosition; }
            s.age = 0;
            s.strength = Mathf.Max(s.strength * 0.5f, pixels);
        }

        void Update()
        {
            if (age < 0) return;
            age += Anim.Reduced ? 1f : Anim.Dt; // switched on mid-shake: settle home now
            const float length = 0.2f;
            if (age >= length) { rt.anchoredPosition = home; age = -1; strength = 0; return; }
            float d = strength * (1f - age / length);
            rt.anchoredPosition = home + new Vector2(Mathf.Sin(age * 90f) * d, Mathf.Cos(age * 73f) * d * 0.6f);
        }
    }

    /// <summary>The mark a heavy blow leaves on what it hits: one hot blade cut raked across it, with a glint of contact.</summary>
    public static class ClawMark
    {
        public static void Spawn(RectTransform layer, Vector3 world, Color color, float length = 150f, float angle = -35f)
        {
            FxQuad.Play(layer, FxShape.Slash, world, new Vector2(length * 2.3f, length * 1.5f), color, 0.34f, 0, angle, 37);
            FxQuad.Play(layer, FxShape.Flare, world, Vector2.one * length * 1.9f, Color.Lerp(color, Color.white, 0.5f), 0.2f, 0.03f, 0, 37);
        }
    }
}
