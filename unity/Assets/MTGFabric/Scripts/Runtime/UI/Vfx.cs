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
            age += Time.unscaledDeltaTime;
            float k = (age - Delay) / 0.45f;
            if (k < 0) return;
            if (k >= 1) { Destroy(gameObject); return; }
            float e = 1 - (1 - k) * (1 - k);
            img.rectTransform.sizeDelta = Vector2.one * Size * (0.4f + 0.9f * e);
            var c = img.color; c.a = 0.85f * (1 - k); img.color = c;
        }
    }
}
