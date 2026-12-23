using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace MTGFabric.UI
{
    /// <summary>
    /// Small motions that make the UI feel alive: buttons that lean in on hover and squash on press, panels that
    /// fade and settle in, numbers that pop when they change, rows that flash when something lands. All are
    /// unscaled-time, allocation-free after setup, and never block the pointer.
    /// </summary>
    public static class Juice
    {
        /// <summary>A quick pop (e.g. a count that changed).</summary>
        public static void Punch(Transform t, float amount = 0.3f) => Ui.GetOrAdd<PunchScale>(t.gameObject).Play(amount);

        /// <summary>A warm flash that fades back to the image's own colour (e.g. a row that was just added to).</summary>
        public static void Flash(Image img) => Ui.GetOrAdd<FlashColor>(img.gameObject).Play();

        /// <summary>Grows a little while the pointer is on it.</summary>
        public static void HoverGrow(GameObject go, float scale = 1.05f) => Ui.GetOrAdd<HoverScale>(go).Target = scale;

        /// <summary>Fades and settles in every time it is shown (pages, popups, overlays).</summary>
        public static void Appear(GameObject go, float from = 0.96f) => Ui.GetOrAdd<AppearOnEnable>(go).FromScale = from;

        /// <summary>A whole page: whenever it is shown it slides in as one solid thing and settles. Call it once the page is in its place.</summary>
        public static void Page(GameObject go) => Ui.GetOrAdd<PageOnEnable>(go);

        /// <summary>A page with its own ground: the ground is there at once, and what lies on it comes up out of it. The page before
        /// can't be read through it.</summary>
        public static void Uncover(RectTransform page, Sprite ground)
        {
            var cover = Ui.Panel(page, "Cover", Color.white, false);
            cover.sprite = ground;
            Ui.Stretch(cover.rectTransform);
            page.gameObject.AddComponent<UncoverOnEnable>().Cover = cover;
        }
    }

    /// <summary>Every button: leans in on hover, squashes on press, clicks.</summary>
    public sealed class ButtonJuice : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, IPointerDownHandler, IPointerUpHandler
    {
        Button button;
        bool over, down;
        float scale = 1, sentUntil;
        /// <summary>Its size under the pointer; 1 for buttons that share a frame, which would burst it.</summary>
        public float Grow = 1.045f;
        CanvasGroup sentGroup;

        /// <summary>
        /// Instant feedback for an answer sent to Forge: the button stays pressed in and dimmed until Forge's reply
        /// arrives (<see cref="Answered"/>), at most <paramref name="max"/> seconds. It never claims the action worked:
        /// it only shows the click was taken.
        /// </summary>
        public void Sent(float max = 1.2f)
        {
            sentUntil = Anim.Now + max;
            if (sentGroup == null) sentGroup = Ui.GetOrAdd<CanvasGroup>(gameObject);
            sentGroup.alpha = 0.78f;
        }

        /// <summary>Sent and not answered yet: a second click now would answer Forge's next question unseen.</summary>
        public bool Waiting => sentUntil > 0;

        /// <summary>Forge answered: the button comes back up.</summary>
        public void Answered()
        {
            if (sentUntil <= 0) return;
            sentUntil = 0;
            if (sentGroup != null) sentGroup.alpha = 1f;
        }

        void Awake() => button = GetComponent<Button>();

        public void OnPointerEnter(PointerEventData e)
        {
            over = true;
        }

        public void OnPointerExit(PointerEventData e) { over = false; down = false; }

        public void OnPointerDown(PointerEventData e)
        {
            if (button != null && !button.interactable) return;
            down = true;
            Sfx.Play("click");
        }

        public void OnPointerUp(PointerEventData e) => down = false;

        void OnDisable() { over = down = false; scale = 1; transform.localScale = Vector3.one; Answered(); }

        void Update()
        {
            if (sentUntil > 0 && Anim.Now >= sentUntil) Answered();
            bool live = button == null || button.interactable;
            float target = sentUntil > 0 ? 0.95f : !live ? 1 : down ? 0.95f : over ? Grow : 1;
            if (Mathf.Abs(scale - target) < 0.001f) return;
            scale = Mathf.Lerp(scale, target, 1 - Mathf.Exp(-22 * Anim.Dt));
            transform.localScale = new Vector3(scale, scale, 1);
        }
    }

    public sealed class HoverScale : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
    {
        public float Target = 1.05f;
        bool over;
        float scale = 1;

        public void OnPointerEnter(PointerEventData e) => over = true;
        public void OnPointerExit(PointerEventData e) => over = false;
        void OnDisable() { over = false; scale = 1; transform.localScale = Vector3.one; }

        void Update()
        {
            float target = over ? Target : 1;
            if (Mathf.Abs(scale - target) < 0.001f) return;
            scale = Anim.Reduced ? target : Mathf.Lerp(scale, target, 1 - Mathf.Exp(-18 * Anim.Dt));
            transform.localScale = new Vector3(scale, scale, 1);
        }
    }

    public sealed class PunchScale : MonoBehaviour
    {
        float age = -1, amount;

        public void Play(float a) { if (Anim.Reduced) return; amount = a; age = 0; }

        void Update()
        {
            if (age < 0) return;
            if (Anim.Reduced) { transform.localScale = Vector3.one; age = -1; return; }
            age += Anim.Dt;
            const float length = 0.3f;
            float k = Mathf.Clamp01(age / length);
            // A damped overshoot: up fast, back with one small bounce.
            float s = 1 + amount * Mathf.Exp(-6 * k) * Mathf.Cos(k * 9);
            transform.localScale = new Vector3(s, s, 1);
            if (k >= 1) { transform.localScale = Vector3.one; age = -1; }
        }
    }

    public sealed class FlashColor : MonoBehaviour
    {
        Image img;
        Color baseColor;
        float age = -1;

        public void Play()
        {
            if (img == null) { img = GetComponent<Image>(); baseColor = img.color; }
            age = 0;
        }

        void Update()
        {
            if (age < 0) return;
            age += Anim.Dt;
            float k = Mathf.Clamp01(age / 0.7f);
            img.color = Color.Lerp(new Color(Theme.Gold.r, Theme.Gold.g, Theme.Gold.b, 0.55f), baseColor, k * k);
            if (k >= 1) age = -1;
        }
    }

    /// <summary>Fade in and settle from a slightly smaller scale whenever the object is shown.</summary>
    public sealed class AppearOnEnable : MonoBehaviour
    {
        public float FromScale = 0.96f;
        CanvasGroup group;
        float age;

        void OnEnable() => Play();

        /// <summary>Plays the entrance again (e.g. a panel that stays shown but gets new content).</summary>
        public void Play() => Play(0f);

        /// <summary>Plays the entrance after <paramref name="delay"/> seconds (hidden until then).</summary>
        public void Play(float delay)
        {
            group = Ui.GetOrAdd<CanvasGroup>(gameObject);
            age = -delay / 0.2f;
            group.alpha = 0;
            transform.localScale = new Vector3(FromScale, FromScale, 1);
        }

        void Update()
        {
            if (age >= 1) return;
            age = Mathf.Min(1, age + Anim.Dt / 0.2f);
            if (age < 0) { group.alpha = 0; return; }
            float e = 1 - (1 - age) * (1 - age) * (1 - age); // ease out
            group.alpha = e;
            float s = Anim.Reduced ? 1f : Mathf.Lerp(FromScale, 1, e); // Reduced Motion: a fade only, no growing
            transform.localScale = new Vector3(s, s, 1);
        }
    }

    /// <summary>See <see cref="Juice.Page"/>.</summary>
    public sealed class PageOnEnable : MonoBehaviour
    {
        const float Pause = .065f, Slide = 18, Come = .15f; // the page before is gone first
        CanvasGroup group;
        float age, off;

        void OnEnable()
        {
            group = Ui.GetOrAdd<CanvasGroup>(gameObject);
            age = -Pause;
            group.alpha = 0;
            Shift(Anim.Reduced ? 0 : Slide);
        }

        void OnDisable() => Shift(0);

        void Shift(float to)
        {
            ((RectTransform)transform).anchoredPosition += new Vector2(to - off, 0);
            off = to;
        }

        void Update()
        {
            if (off == 0 && group.alpha >= 1) return;
            age += Anim.Dt;
            float t = Mathf.Max(0, age);
            group.alpha = Mathf.Clamp01(t / (Anim.Reduced ? .16f : .03f));
            float rest = 1 - Mathf.Clamp01(t / Come), left = Slide * rest * rest * rest;
            Shift(Anim.Reduced || left < .3f ? 0 : left);
        }
    }

    /// <summary>See <see cref="Juice.Uncover"/>.</summary>
    public sealed class UncoverOnEnable : MonoBehaviour
    {
        public UnityEngine.UI.Image Cover;
        float age;
        void OnEnable() { age = 0; }
        void LateUpdate()
        {
            if (age >= 1) return;
            if (age == 0) Cover.transform.SetAsLastSibling();
            age = Mathf.Min(1, age + Anim.Dt / .24f);
            float t = Mathf.Clamp01(age * 1.4f - .4f);
            Cover.color = new Color(1, 1, 1, 1 - t * t * (3 - 2 * t));
            Cover.enabled = age < 1;
        }
    }
}
