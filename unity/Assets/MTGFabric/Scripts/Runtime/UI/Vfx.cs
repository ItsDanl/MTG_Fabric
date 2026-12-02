using TMPro;
using UnityEngine;

namespace MTGFabric.UI
{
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
            if (Time.unscaledTime < next) return;
            next = Time.unscaledTime + 0.6f + Random.value * 0.4f;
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
                age += Time.unscaledDeltaTime;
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
        public Color Tint = new Color(1f, 0.85f, 0.55f, 0.35f);
        RectTransform[] motes;
        Vector2[] speed;
        float[] phase, size;
        RectTransform area;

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
            float dt = Time.unscaledDeltaTime, t = Time.unscaledTime;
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
            float t = Time.unscaledTime;
            float zoom = 1 - 0.08f * (0.5f + 0.5f * Mathf.Sin(t * 0.05f));
            var size = new Vector2(Base.width * zoom, Base.height * zoom);
            var centre = Base.center + new Vector2(Mathf.Sin(t * 0.031f), Mathf.Cos(t * 0.023f)) * 0.03f;
            image.uvRect = new Rect(centre - size / 2, size);
        }
    }

    /// <summary>A band of light sweeps across the element every few seconds (the gold buttons).</summary>
    public sealed class Shine : MonoBehaviour
    {
        RectTransform band;
        float next;

        void Start()
        {
            gameObject.AddComponent<UnityEngine.UI.RectMask2D>();
            var img = Ui.Panel(transform, "Shine", new Color(1, 0.96f, 0.85f, 0.35f), false);
            img.sprite = Theme.Soft;
            img.type = UnityEngine.UI.Image.Type.Sliced;
            band = img.rectTransform;
            band.anchorMin = new Vector2(0, 0);
            band.anchorMax = new Vector2(0, 1);
            band.sizeDelta = new Vector2(46, 30);
            band.localRotation = Quaternion.Euler(0, 0, -18);
            band.anchoredPosition = new Vector2(-80, 0);
            next = Time.unscaledTime + Random.Range(1f, 3f);
        }

        void Update()
        {
            if (band == null) return;
            float w = ((RectTransform)transform).rect.width;
            float k = (Time.unscaledTime - next) / 0.7f;
            if (k < 0) return;
            band.anchoredPosition = new Vector2(Mathf.Lerp(-80, w + 80, k), 0);
            if (k >= 1) next = Time.unscaledTime + Random.Range(3.5f, 6f);
        }
    }

    /// <summary>A card hit the table: a gold ring bursts out under it and fades (after <see cref="Delay"/>).</summary>
    public sealed class ImpactRing : MonoBehaviour
    {
        public float Delay, Size = 160;
        /// <summary>Ring colour (alpha is animated); gold by default.</summary>
        public Color Tint = new Color(1f, 0.85f, 0.5f, 1);
        UnityEngine.UI.Image img;
        float age;

        public static void Spawn(RectTransform layer, Vector3 world, float size, float delay)
        {
            var i = Ui.Panel(layer, "Impact", new Color(1f, 0.85f, 0.5f, 0), false);
            i.sprite = Theme.Ring;
            i.transform.position = world;
            var r = i.gameObject.AddComponent<ImpactRing>();
            r.Size = size;
            r.Delay = delay;
            r.img = i;
            i.rectTransform.sizeDelta = Vector2.zero;
        }

        void Update()
        {
            if (img == null) img = GetComponent<UnityEngine.UI.Image>();
            age += Time.unscaledDeltaTime;
            float k = (age - Delay) / 0.45f;
            if (k < 0) return;
            if (k >= 1) { Destroy(gameObject); return; }
            float e = 1 - (1 - k) * (1 - k);
            img.rectTransform.sizeDelta = Vector2.one * Size * (0.4f + 0.9f * e);
            var c = Tint; c.a = 0.85f * (1 - k); img.color = c;
        }
    }

    /// <summary>
    /// "This is where it comes from": rings keep pulsing out of a permanent while its ability waits on the stack.
    /// Follows the card if the table re-lays out; destroy the returned object to stop it.
    /// </summary>
    public sealed class SourceBeacon : MonoBehaviour
    {
        RectTransform target;
        Color tint;
        float next;

        public static GameObject Begin(RectTransform layer, RectTransform target, Color tint)
        {
            var go = Ui.Rect(layer, "Source Beacon").gameObject;
            var b = go.AddComponent<SourceBeacon>();
            b.target = target;
            b.tint = tint;
            return go;
        }

        void Update()
        {
            if (target == null) { Destroy(gameObject); return; }
            transform.position = target.position;
            if (Time.unscaledTime < next) return;
            next = Time.unscaledTime + 0.9f;
            var ring = Ui.Panel(transform, "Ring", new Color(tint.r, tint.g, tint.b, 0), false);
            ring.sprite = Theme.Ring;
            var r = ring.gameObject.AddComponent<ImpactRing>();
            r.Size = Mathf.Max(target.rect.width, target.rect.height, 80) * 1.5f;
            r.Tint = tint;
            ring.rectTransform.sizeDelta = Vector2.zero;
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
            t += Time.unscaledDeltaTime;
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
            float a0 = Time.unscaledTime * 0.9f;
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
            float age = Time.unscaledTime - shownAt;
            if (age > 5.5f)
            {
                index = (index + 1) % Tips.Length;
                text.text = "<color=#E8B85A>Tip</color>  " + Tips[index];
                shownAt = Time.unscaledTime;
                age = 0;
            }
            text.alpha = Mathf.Clamp01(Mathf.Min(age / 0.4f, (5.5f - age) / 0.4f));
        }
    }

}
