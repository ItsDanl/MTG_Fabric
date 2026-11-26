using System.Collections.Generic;
using TMPro;
using UnityEngine;

namespace MTGFabric.UI
{
    /// <summary>
    /// Short sound effects: CC0 recordings in <c>Resources/Audio/&lt;name&gt;/</c> (a random one each time, so repeats
    /// don't sound mechanical; licences in its LICENSES.md), else a tone generated at startup. Quiet by design.
    /// </summary>
    public static class Sfx
    {
        static AudioSource source;
        static readonly Dictionary<string, AudioClip> clips = new Dictionary<string, AudioClip>();
        static readonly Dictionary<string, AudioClip[]> recorded = new Dictionary<string, AudioClip[]>();
        public static float Volume = 0.35f;

        /// <summary>Per-sound loudness relative to <see cref="Volume"/> (UI ticks must stay in the background).</summary>
        static float Gain(string name) => name == "hover" ? 0.25f : name == "click" ? 0.6f : 1f;

        public static void Play(string name)
        {
            if (Volume <= 0) return;
            if (source == null)
            {
                var go = new GameObject("Sfx");
                Object.DontDestroyOnLoad(go);
                source = go.AddComponent<AudioSource>();
                if (Object.FindAnyObjectByType<AudioListener>() == null) go.AddComponent<AudioListener>();
            }
            if (!recorded.TryGetValue(name, out var takes)) recorded[name] = takes = Resources.LoadAll<AudioClip>("Audio/" + name);
            if (takes.Length > 0) { source.PlayOneShot(takes[Random.Range(0, takes.Length)], Volume * Gain(name)); return; }
            if (!clips.TryGetValue(name, out var clip)) clips[name] = clip = Make(name);
            if (clip != null) source.PlayOneShot(clip, Volume);
        }

        static AudioClip Make(string name)
        {
            const int rate = 44100;
            float length; System.Func<float, float> wave;
            var rng = new System.Random(name.GetHashCode());
            switch (name)
            {
                case "play":   length = 0.16f; wave = t => Mathf.Sin(2 * Mathf.PI * (110 - 220 * t) * t) * Env(t, 0.16f, 0.005f); break;
                case "draw":   length = 0.14f; wave = t => ((float)rng.NextDouble() * 2 - 1) * 0.35f * Mathf.Sin(Mathf.PI * t / 0.14f); break;
                case "hover":  length = 0.025f; wave = t => Mathf.Sin(2 * Mathf.PI * 2400 * t) * Env(t, 0.025f, 0.002f) * 0.12f; break;
                case "click":  length = 0.07f; wave = t => (Mathf.Sin(2 * Mathf.PI * (520 - 1800 * t) * t) * 0.6f + ((float)rng.NextDouble() - 0.5f) * 0.15f) * Env(t, 0.07f, 0.002f); break;
                case "whoosh": length = 0.22f; wave = t => ((float)rng.NextDouble() * 2 - 1) * 0.22f * Mathf.Sin(Mathf.PI * t / 0.22f); break;
                case "tap":    length = 0.05f; wave = t => Mathf.Sin(2 * Mathf.PI * 1600 * t) * Env(t, 0.05f, 0.002f) * 0.5f; break;
                case "spell":  length = 0.35f; wave = t => (Mathf.Sin(2 * Mathf.PI * 660 * t) + 0.5f * Mathf.Sin(2 * Mathf.PI * 990 * t)) * 0.4f * Env(t, 0.35f, 0.01f); break;
                case "damage": length = 0.2f;  wave = t => (Mathf.Sin(2 * Mathf.PI * 70 * t) + ((float)rng.NextDouble() - 0.5f) * 0.6f) * Env(t, 0.2f, 0.003f); break;
                case "error":  length = 0.12f; wave = t => Mathf.Sign(Mathf.Sin(2 * Mathf.PI * 180 * t)) * 0.25f * Env(t, 0.12f, 0.005f); break;
                default: return null;
            }
            int n = (int)(rate * length);
            var data = new float[n];
            for (int i = 0; i < n; i++) data[i] = Mathf.Clamp(wave(i / (float)rate), -1, 1);
            var clip = AudioClip.Create(name, n, 1, rate, false);
            clip.SetData(data, 0);
            return clip;
        }

        /// <summary>Fast attack, smooth decay.</summary>
        static float Env(float t, float length, float attack) => t < attack ? t / attack : Mathf.Pow(1 - (t - attack) / (length - attack), 2);
    }

    /// <summary>A soft breathing glow (keyword effects).</summary>
    public sealed class Pulse : MonoBehaviour
    {
        UnityEngine.UI.Image image;
        float baseAlpha, phase;

        void Start()
        {
            image = GetComponent<UnityEngine.UI.Image>();
            baseAlpha = image.color.a;
            phase = Random.value * 6f;
        }

        void Update()
        {
            var c = image.color;
            c.a = baseAlpha * (0.65f + 0.35f * Mathf.Sin(Time.unscaledTime * 2.2f + phase));
            image.color = c;
        }
    }

    /// <summary>Fades a UI element out and removes it (turn banner).</summary>
    public sealed class FadeOut : MonoBehaviour
    {
        public float Duration = 1f;
        float age;
        CanvasGroup group;

        void Start() => group = Ui.GetOrAdd<CanvasGroup>(gameObject);

        void Update()
        {
            age += Time.unscaledDeltaTime;
            float t = age / Duration;
            if (group != null) group.alpha = t < 0.6f ? 1 : 1 - (t - 0.6f) / 0.4f;
            transform.localScale = Vector3.one * (1 + 0.04f * t);
            if (t >= 1) Destroy(gameObject);
        }
    }

    /// <summary>A number that floats up and fades (life lost or gained).</summary>
    public sealed class FloatingNumber : MonoBehaviour
    {
        float age;

        public static void Spawn(RectTransform layer, Vector3 worldPosition, int delta)
        {
            var t = Ui.Text(layer, (delta > 0 ? "+" : "") + delta, 34, delta < 0 ? new Color(1f, 0.38f, 0.38f) : new Color(0.45f, 0.9f, 0.55f), TextAlignmentOptions.Center, "Life change");
            t.fontStyle = FontStyles.Bold;
            t.rectTransform.sizeDelta = new Vector2(120, 50);
            t.transform.position = worldPosition;
            t.gameObject.AddComponent<FloatingNumber>();
        }

        void Update()
        {
            age += Time.unscaledDeltaTime;
            transform.position += Vector3.up * 40 * Time.unscaledDeltaTime * transform.lossyScale.y;
            GetComponent<TextMeshProUGUI>().alpha = 1 - age / 1.4f;
            if (age > 1.4f) Destroy(gameObject);
        }
    }
}
