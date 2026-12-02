using System.Collections.Generic;
using TMPro;
using UnityEngine;

namespace MTGFabric.UI
{
    /// <summary>
    /// Short sound effects: CC0 recordings in <c>Resources/Audio/&lt;name&gt;/</c> (a random take each time, so repeats
    /// don't sound mechanical; licences in its LICENSES.md). A name without recordings is silent. Quiet by design.
    /// </summary>
    public static class Sfx
    {
        static AudioSource source;
        static readonly Dictionary<string, AudioClip[]> recorded = new Dictionary<string, AudioClip[]>();
        public static float Volume = 0.35f;

        /// <summary>Per-sound loudness relative to <see cref="Volume"/> (UI clicks stay in the background).</summary>
        static float Gain(string name) => name == "click" ? 0.6f : 1f;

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
            if (takes.Length > 0) source.PlayOneShot(takes[Random.Range(0, takes.Length)], Volume * Gain(name));
        }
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
    /// <summary>Keeps this rect over another one (same parent), grown by <see cref="Padding"/> on each side.</summary>
    public sealed class FollowRect : MonoBehaviour
    {
        public RectTransform Target;
        public Vector2 Padding, Offset;

        void LateUpdate()
        {
            if (Target == null) return;
            var rt = (RectTransform)transform;
            rt.anchorMin = Target.anchorMin;
            rt.anchorMax = Target.anchorMax;
            rt.pivot = Target.pivot;
            rt.anchoredPosition = Target.anchoredPosition + Offset;
            rt.sizeDelta = Target.sizeDelta + Padding * 2;
        }
    }

}
