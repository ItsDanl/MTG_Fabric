using System;
using System.Collections.Generic;
using MTGFabric.Protocol;
using UnityEngine;

namespace MTGFabric.UI
{
    /// <summary>
    /// Keeps one widget per card id across the whole table, so a card is the same object wherever it goes.
    /// Each refresh: <see cref="Begin"/> remembers where every card is drawn; <see cref="Get"/> hands out (and moves)
    /// widgets; <see cref="End"/> lays out, slides moved cards from their old position, flies cards that left the
    /// table to where they went, and brings new cards in from where they came from.
    /// </summary>
    public sealed class CardPool
    {
        readonly Dictionary<int, CardWidget> live = new Dictionary<int, CardWidget>();
        readonly Dictionary<int, Vector3> before = new Dictionary<int, Vector3>();
        readonly Dictionary<int, float> beforeHeight = new Dictionary<int, float>();
        readonly HashSet<int> used = new HashSet<int>();
        readonly RectTransform fxLayer;
        readonly Action<CardState> onHover, onClick;

        public CardPool(RectTransform fxLayer, Action<CardState> onHover, Action<CardState> onClick)
        {
            this.fxLayer = fxLayer;
            this.onHover = onHover;
            this.onClick = onClick;
        }

        public CardWidget Find(int id) => live.TryGetValue(id, out var w) ? w : null;

        /// <summary>Where the card was drawn before this refresh (world position, on-screen height), if it was shown.</summary>
        public bool WasAt(int id, out Vector3 position, out float height)
        {
            height = 0;
            return before.TryGetValue(id, out position) && beforeHeight.TryGetValue(id, out height);
        }

        public void Begin()
        {
            before.Clear();
            beforeHeight.Clear();
            used.Clear();
            foreach (var kv in live)
                if (kv.Value != null)
                {
                    before[kv.Key] = kv.Value.Motion.position;
                    beforeHeight[kv.Key] = kv.Value.CardHeight * kv.Value.Motion.lossyScale.y;
                }
        }

        /// <summary>The widget for this card, placed at the end of <paramref name="parent"/>.</summary>
        public CardWidget Get(int id, Transform parent)
        {
            used.Add(id);
            if (!live.TryGetValue(id, out var w) || w == null)
                live[id] = w = CardWidget.CreateEmpty(parent, id, onHover, onClick);
            if (w.transform.parent != parent) w.transform.SetParent(parent, false);
            w.transform.SetAsLastSibling();
            w.gameObject.SetActive(true);
            return w;
        }

        /// <param name="exitTarget">Where a card that left the table went (e.g. its owner's graveyard button), or null.</param>
        /// <param name="entrySource">Where a newly shown card comes from (e.g. its owner's library), or null.</param>
        /// <param name="entered">Called for each new card once its flight is set up (e.g. a draw turns it face down).</param>
        /// <param name="exitStyle">How a card that left the table goes (dies to the graveyard, exiled, warped away...).</param>
        public void End(Func<int, RectTransform> exitTarget, Func<int, RectTransform> entrySource, Action<int> moved = null,
            Action<CardWidget> entered = null, Func<int, FlyingCard.Style> exitStyle = null)
        {
            Canvas.ForceUpdateCanvases(); // lay out first, then compare positions
            var gone = new List<int>();
            int entering = 0, leaving = 0;
            foreach (var kv in live)
            {
                var w = kv.Value;
                if (w == null) { gone.Add(kv.Key); continue; }
                if (!used.Contains(kv.Key))
                {
                    var target = exitTarget(kv.Key);
                    if (target != null)
                    {
                        var ghost = FlyingCard.Launch(fxLayer, w, target, leaving++ * Anim.Stagger);
                        if (ghost != null && exitStyle != null) ghost.Mode = exitStyle(kv.Key);
                        if (ghost != null) Anim.Mark("leave-" + ghost.Mode);
                    }
                    UnityEngine.Object.Destroy(w.gameObject);
                    gone.Add(kv.Key);
                    continue;
                }
                if (before.TryGetValue(kv.Key, out var old))
                {
                    if ((w.transform.position - old).sqrMagnitude > 1f)
                    {
                        w.SlideFrom(old);
                        moved?.Invoke(kv.Key);
                    }
                }
                else
                {
                    var from = entrySource(kv.Key);
                    if (from != null)
                    {
                        // Starts at the size of what it comes from (a small library pile, a player portrait...).
                        float fromHeight = from.rect.height * from.lossyScale.y;
                        float myHeight = w.CardHeight * w.transform.lossyScale.y;
                        float scale = myHeight > 1 ? Mathf.Clamp(fromHeight / myHeight, 0.3f, 2.6f) : 1f;
                        w.SlideFrom(from.TransformPoint(from.rect.center), scale, entering++ * Anim.Stagger);
                        entered?.Invoke(w);
                    }
                    moved?.Invoke(kv.Key); // e.g. the landing slam, timed to the end of the flight
                }
            }
            foreach (int id in gone) live.Remove(id);
        }

        public void Clear()
        {
            foreach (var w in live.Values) if (w != null) UnityEngine.Object.Destroy(w.gameObject);
            live.Clear();
        }
    }

    /// <summary>
    /// Visual-only copy of a card on its way off the table: it lifts, arcs to the target (a graveyard or exile pile,
    /// the stack...), shrinks to the target's size and fades only at the very end, so you can follow where it went.
    /// How it goes says why (<see cref="Style"/>): a creature that dies darkens first, an exiled card flares white and
    /// is pulled away, a warped card twists out through a violet rift.
    /// </summary>
    public sealed class FlyingCard : MonoBehaviour
    {
        public enum Style { Plain, Dies, Exiled, Warped }

        /// <summary>Detaches the widget's visuals onto the effects layer and sends them to the target.</summary>
        public static FlyingCard Launch(RectTransform fxLayer, CardWidget w, RectTransform target, float delay = 0)
        {
            var visual = w.Motion;
            if (visual.childCount == 0 || target == null) return null;
            visual.SetParent(fxLayer, true);
            var ghost = visual.gameObject.AddComponent<FlyingCard>();
            ghost.Target = target;
            ghost.Delay = delay;
            ghost.fxLayer = fxLayer;
            ghost.size = new Vector2(w.CardHeight * 100f / 140f, w.CardHeight);
            ghost.FromHeight = w.CardHeight * visual.lossyScale.y;
            Anim.Busy(delay + 0.7f); // prelude + flight: the next big moment waits for it
            return ghost;
        }

        public RectTransform Target;
        public float Delay, FromHeight;
        public Style Mode;
        RectTransform fxLayer;
        Vector2 size;
        CanvasGroup group;
        UnityEngine.UI.Image veil;
        Vector3 from, control;
        float age, endScale = 0.4f, startTilt;
        bool started;

        static readonly Color ExileLight = new Color(0.85f, 0.95f, 1f), WarpViolet = new Color(0.62f, 0.38f, 1f);

        /// <summary>The beat before it leaves, so you see it happen where it was (a death, an exile flare).</summary>
        float Prelude => Mode == Style.Dies ? 0.26f : Mode == Style.Exiled ? 0.16f : Mode == Style.Warped ? 0.2f : 0f;

        void Start()
        {
            group = Ui.GetOrAdd<CanvasGroup>(gameObject); // a dimmed hand card already has one
            group.blocksRaycasts = false;
            // Drawn above the board (and cards lifted for their own flights): the card leaving is the hero.
            var c = Ui.GetOrAdd<Canvas>(gameObject);
            c.overrideSorting = true;
            c.sortingOrder = 27;
            from = transform.position;
            startTilt = transform.localEulerAngles.z;
            if (Target != null && FromHeight > 1)
                endScale = Mathf.Clamp(Target.rect.height * Target.lossyScale.y / FromHeight, 0.15f, 1f);
            if (Mode != Style.Plain)
            {
                // A veil over the card that colours it: dark for a death, white light for exile, violet for warp.
                veil = Ui.Panel(transform, "Veil", new Color(0, 0, 0, 0), false);
                Ui.Round(veil);
                veil.rectTransform.sizeDelta = size;
                veil.raycastTarget = false;
                veil.transform.SetAsLastSibling();
            }
        }

        void Update()
        {
            age += Anim.Dt;
            if (Target == null) { Destroy(gameObject); return; }
            float local = age - Delay;
            if (local < 0) return;
            if (!started)
            {
                started = true;
                if (Mode == Style.Exiled) ImpactRing.Spawn(fxLayer, from, FromHeight * 1.2f, 0.05f, ExileLight);
                if (Mode == Style.Warped) ImpactRing.Spawn(fxLayer, from, FromHeight * 1.5f, 0f, WarpViolet);
                if (Mode == Style.Dies) Sfx.Play("damage");
            }
            float pre = Prelude;
            // The prelude: the card reacts where it is.
            if (local < pre)
            {
                float k = local / pre;
                switch (Mode)
                {
                    case Style.Dies:
                        // The killing blow flashes red, then the life drains out of it: it darkens and sags a little.
                        // A white impact flash, then the colour drains to ash (red is for targets, never for death).
                        SetVeil(k < 0.2f
                            ? new Color(1f, 1f, 1f, 0.75f * (1 - k / 0.2f))
                            : new Color(0.16f, 0.15f, 0.16f, 0.72f * Anim.OutCubic((k - 0.2f) / 0.8f)));
                        transform.position = from + new Vector3(Mathf.Sin(local * 80f) * 6f * (1 - k), 0, 0) * transform.lossyScale.x;
                        transform.localScale = Vector3.one * (1f - 0.05f * Anim.OutCubic(k));
                        break;
                    case Style.Exiled:
                        // Bathed in white light, it lifts off the table and turns pale before being pulled away.
                        SetVeil(new Color(ExileLight.r, ExileLight.g, ExileLight.b, 0.8f * Anim.OutCubic(k)));
                        transform.localScale = Vector3.one * (1f + 0.08f * Anim.OutCubic(k));
                        transform.position = from + Vector3.up * 18f * Anim.OutCubic(k) * transform.lossyScale.y;
                        if (group != null) group.alpha = 1f - 0.25f * k;
                        break;
                    case Style.Warped:
                        SetVeil(new Color(WarpViolet.r, WarpViolet.g, WarpViolet.b, 0.6f * k));
                        transform.localRotation = Quaternion.Euler(0, 0, startTilt + 25f * Anim.InQuad(k));
                        transform.localScale = new Vector3(1f - 0.25f * k, 1f + 0.08f * k, 1);
                        break;
                }
                return;
            }
            Vector3 to = Target.TransformPoint(Target.rect.center);
            if (control == Vector3.zero && Mode == Style.Exiled) from = transform.position; // continue from the lift
            if (control == Vector3.zero) control = Anim.ArcControl(from, to, Mode == Style.Exiled ? 0.05f : 0.15f);
            float t = Mathf.Clamp01((local - pre) / (Mode == Style.Exiled || Mode == Style.Warped ? Anim.Flight * 0.85f : Anim.Flight));
            float e = Mode == Style.Exiled || Mode == Style.Warped ? Anim.InCubic(t) * 0.5f + Anim.InOutCubic(t) * 0.5f : Anim.InOutCubic(t);
            transform.position = Anim.Arc(from, control, to, e);
            float lift = Mode == Style.Plain ? 1f + 0.06f * Anim.Bump(Mathf.Min(1, t * 1.6f)) : 1f;
            float s = Mathf.Lerp(Mode == Style.Exiled ? 1.06f : Mode == Style.Dies ? 0.95f : 1f, endScale, e) * lift;
            if (Mode == Style.Warped)
            {
                // Twisting away into the rift: spins and narrows as it goes.
                transform.localRotation = Quaternion.Euler(0, 0, startTilt + 25f + 300f * Anim.InCubic(t));
                transform.localScale = new Vector3(s * Mathf.Lerp(0.75f, 0.2f, e), s * 1.08f, 1);
            }
            else
            {
                transform.localScale = Vector3.one * s;
                transform.localRotation = Quaternion.Euler(0, 0, Mathf.LerpAngle(startTilt, 0, e) + Mathf.Sin(t * Mathf.PI) * -6f);
            }
            if (Mode == Style.Dies) SetVeil(new Color(0.16f, 0.15f, 0.16f, 0.72f));
            if (Mode == Style.Exiled) SetVeil(new Color(ExileLight.r, ExileLight.g, ExileLight.b, Mathf.Lerp(0.8f, 1f, t)));
            float fadeFrom = Mode == Style.Exiled ? 0.75f : 1f;
            if (group != null) group.alpha = fadeFrom * (t < 0.75f ? 1f : 1f - (t - 0.75f) / 0.25f);
            if (t >= 1f)
            {
                if (Mode != Style.Plain) ImpactRing.Spawn(fxLayer, to, Target.rect.height * Target.lossyScale.y * 1.6f, 0f,
                    Mode == Style.Exiled ? ExileLight : Mode == Style.Warped ? WarpViolet : new Color(0.75f, 0.7f, 0.65f));
                Destroy(gameObject);
            }
        }

        void SetVeil(Color c)
        {
            if (veil != null) veil.color = c;
        }
    }
}
