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
        readonly Dictionary<int, Vector3> seenAt = new Dictionary<int, Vector3>();
        readonly Dictionary<int, float> beforeHeight = new Dictionary<int, float>();
        readonly HashSet<int> used = new HashSet<int>();
        readonly Dictionary<Transform, int> nextGridSlot = new Dictionary<Transform, int>();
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

        readonly System.Collections.Generic.Dictionary<int, Vector3> beforeSlot = new System.Collections.Generic.Dictionary<int, Vector3>();

        // The same board can be fitted to a new viewport without taking another before/after animation snapshot.
        internal void ResetGridSlots() => nextGridSlot.Clear();

        public void Begin(Func<RectTransform, RectTransform> visibleAnchor = null)
        {
            before.Clear();
            seenAt.Clear();
            beforeSlot.Clear();
            beforeHeight.Clear();
            used.Clear();
            ResetGridSlots();
            foreach (var kv in live)
                if (kv.Value != null)
                {
                    // Capture before rows change. A departing visual leaves the mask and
                    // must start at the page control, never over another player's seat.
                    var slot = (RectTransform)kv.Value.transform;
                    var anchor = visibleAnchor?.Invoke(slot);
                    bool paged = anchor != null && anchor != slot;
                    before[kv.Key] = paged ? anchor.position : kv.Value.FlightPosition;
                    seenAt[kv.Key] = paged ? anchor.position : kv.Value.Motion.position + kv.Value.HeldOffset;
                    beforeSlot[kv.Key] = kv.Value.transform.position; // where its slot is (a flying card is elsewhere)
                    beforeHeight[kv.Key] = kv.Value.CardHeight * kv.Value.Motion.lossyScale.y * kv.Value.HeldScale;
                }
        }

        /// <summary>The widget for this card, placed at the end of <paramref name="parent"/>.</summary>
        public CardWidget Get(int id, Transform parent)
        {
            used.Add(id);
            if (!live.TryGetValue(id, out var w) || w == null)
                live[id] = w = CardWidget.CreateEmpty(parent, id, onHover, onClick);
            if (w.transform.parent != parent)
            {
                // Off-page battlefield cards must be visible again in their new zone.
                if (w.transform.parent.TryGetComponent<UnityEngine.UI.GridLayoutGroup>(out _) &&
                    w.TryGetComponent<CanvasGroup>(out var group))
                {
                    group.alpha = 1;
                    group.blocksRaycasts = true;
                }
                w.transform.SetParent(parent, false);
            }
            if (parent.TryGetComponent<UnityEngine.UI.GridLayoutGroup>(out _))
            {
                nextGridSlot.TryGetValue(parent, out int slot);
                nextGridSlot[parent] = slot + 1;
                if (w.transform.GetSiblingIndex() != slot) w.transform.SetSiblingIndex(slot);
            }
            else w.transform.SetAsLastSibling();
            w.gameObject.SetActive(true);
            return w;
        }

        /// <param name="exitTarget">Where a card that left the table went (e.g. its owner's graveyard button), or null.</param>
        /// <param name="entrySource">Where a newly shown card comes from (e.g. its owner's library), or null.</param>
        /// <param name="entered">Called for each new card once its flight is set up (e.g. a draw turns it face down).</param>
        /// <param name="exitStyle">How a card that left the table goes (dies to the graveyard, exiled, warped away...).</param>
        /// <summary>Set by the table for one state: leaving cards wait this long (the spotlight clears first).</summary>
        public float LeaveDelay;

        public void End(Func<int, RectTransform> exitTarget, Func<int, RectTransform> entrySource, Action<int> moved = null,
            Action<CardWidget> entered = null, Func<int, FlyingCard.Style> exitStyle = null)
        {
            // A card that left must not hold its place in the row's layout while it is being flown away: it was
            // destroyed only at the end of the frame, so the row was laid out with it, and every card in the row
            // jumped a frame later, past any hold (a neighbour slid over a dying card at once).
            foreach (var kv in live)
                if (kv.Value != null && !used.Contains(kv.Key))
                    Ui.GetOrAdd<UnityEngine.UI.LayoutElement>(kv.Value.gameObject).ignoreLayout = true;
            Canvas.ForceUpdateCanvases(); // lay out first, then compare positions
            var gone = new List<int>();
            int entering = 0, leaving = 0;
            // While a card dies or is exiled where it stands, its row keeps the gap: the others close in after.
            float reflowWait = 0f;
            if (exitStyle != null)
                foreach (var kv in live)
                    if (kv.Value != null && !used.Contains(kv.Key))
                        reflowWait = Mathf.Max(reflowWait, LeaveDelay + FlyingCard.SlotHold(exitStyle(kv.Key)));
            foreach (var kv in live)
            {
                var w = kv.Value;
                if (w == null) { gone.Add(kv.Key); continue; }
                if (!used.Contains(kv.Key))
                {
                    var target = exitTarget(kv.Key);
                    if (target != null)
                    {
                        // Leaves from where it was seen: the row has just been laid out again without it, and its
                        // widget (still in the row) may already sit in another card's place.
                        if (seenAt.TryGetValue(kv.Key, out var seen)) w.Motion.position = seen;
                        var ghost = FlyingCard.Launch(fxLayer, w, target, LeaveDelay + leaving++ * Anim.Stagger);
                        if (ghost != null && exitStyle != null) ghost.Mode = exitStyle(kv.Key);
                        if (ghost != null) Anim.Mark("leave-" + ghost.Mode);
                    }
                    UnityEngine.Object.Destroy(w.gameObject);
                    gone.Add(kv.Key);
                    continue;
                }
                if (before.TryGetValue(kv.Key, out var old))
                {
                    // Only a card whose place changed moves. One already on its way to the same place keeps flying:
                    // restarting it from where it was drawn froze it while states came in every frame (a row did not
                    // make room for a new card until the game went quiet).
                    bool placeChanged = beforeSlot.TryGetValue(kv.Key, out var slot)
                        ? (w.transform.position - slot).sqrMagnitude > 1f
                        : (w.transform.position - old).sqrMagnitude > 1f;
                    if (placeChanged && (w.transform.position - old).sqrMagnitude > 1f)
                    {
                        if (w.LongFlight) { if (beforeSlot.ContainsKey(kv.Key)) w.Reslot(slot); } // on its way: retarget it
                        else w.SlideFrom(old, 1f, reflowWait);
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
            ghost.TapAngle = w.ShownTapAngle;
            Anim.Busy(delay + 0.7f); // prelude + flight: the next big moment waits for it
            return ghost;
        }

        public RectTransform Target;
        public float Delay, FromHeight, TapAngle;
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
        float Prelude => Mode == Style.Dies ? 0.2f : 0f;

        /// <summary>Exile and warp play where the card was, no travel: each has its own look (a column of light, a
        /// portal it sinks into), about 0.6 s, long enough to read.</summary>
        public const float InPlace = 0.6f;

        /// <summary>How long the card's slot stays taken (the row closes the gap after this).</summary>
        public static float SlotHold(Style mode) => mode == Style.Dies ? 0.4f : mode == Style.Exiled || mode == Style.Warped ? 0.5f : 0f;

        UnityEngine.UI.Image shaft;
        bool flared, sentSpark, ashed;

        void Start()
        {
            group = Ui.GetOrAdd<CanvasGroup>(gameObject); // a dimmed hand card already has one
            group.blocksRaycasts = false;
            // Drawn above the board (and cards lifted for their own flights): the card leaving is the hero.
            var c = Ui.GetOrAdd<Canvas>(gameObject);
            c.overrideSorting = true;
            c.sortingOrder = 27;
            from = transform.position;
            baseScale = transform.localScale;
            startTilt = transform.localEulerAngles.z;
            if (Target != null)
            {
                lastTo = Target.TransformPoint(Target.rect.center);
                endHeight = Target.rect.height * Target.lossyScale.y;
            }
            if (Target != null && FromHeight > 1)
                endScale = Mathf.Clamp(endHeight / FromHeight, 0.15f, 1f);
            if (Mode != Style.Plain)
            {
                // A veil over the card that colours it: dark for a death, white light for exile, violet for warp.
                veil = Ui.Panel(transform, "Veil", new Color(0, 0, 0, 0), false);
                Ui.Round(veil);
                veil.rectTransform.sizeDelta = size;
                veil.rectTransform.localRotation = Quaternion.Euler(0, 0, TapAngle); // over the card as it lies (tapped too)
                veil.raycastTarget = false;
                veil.transform.SetAsLastSibling();
            }
        }

        void Update()
        {
            age += Anim.Dt;
            // The pile it flies to may be rebuilt meanwhile (the table redraws): keep going to where it was.
            if (Target != null) lastTo = Target.TransformPoint(Target.rect.center);
            float local = age - Delay;
            if (local < 0) return;
            if (!started)
            {
                started = true;
                if (Mode == Style.Exiled) { Sfx.Play("play"); LightShaft(); }
                if (Mode == Style.Warped) { Sfx.Play("play"); Portal(); }
                if (Mode == Style.Dies)
                {
                    Sfx.Play("damage");
                    // The death blow: a dark red burst under the card where it falls.
                    if (fxLayer != null) ImpactRing.Spawn(fxLayer, from, Mathf.Max(size.x, size.y) * transform.lossyScale.y / Mathf.Max(0.0001f, fxLayer.lossyScale.y) * 1.5f, 0f, new Color(0.85f, 0.12f, 0.1f, 1f));
                }
            }
            if (Mode == Style.Exiled || Mode == Style.Warped || Mode == Style.Dies) { InPlaceStep(local); return; }
            if (Anim.Reduced)
            {
                // Reduced Motion: it fades where it stood instead of flying away (its new zone's count says where).
                group.alpha = 1f - Mathf.Clamp01(local / 0.25f);
                if (local >= 0.25f) Destroy(gameObject);
                return;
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
                        // A blood-dark hit, then the life drains out: darker and duller, the art still showing.
                        SetVeil(k < 0.27f
                            ? new Color(0.6f, 0.04f, 0.04f, 0.7f * (1 - 0.5f * k / 0.27f))
                            : Color.Lerp(new Color(0.6f, 0.04f, 0.04f, 0.35f), new Color(0.04f, 0.03f, 0.04f, 0.58f), Anim.OutCubic((k - 0.27f) / 0.73f)));
                        transform.position = from + (Anim.Reduced ? Vector3.zero : new Vector3(Mathf.Sin(local * 80f) * 6f * (1 - k), 0, 0) * transform.lossyScale.x);
                        transform.localScale = Scaled(Vector3.one * (1f - 0.05f * Anim.OutCubic(k)));
                        break;
                    case Style.Exiled:
                        // Bathed in white light, it lifts off the table and turns pale before being pulled away.
                        SetVeil(new Color(ExileLight.r, ExileLight.g, ExileLight.b, 0.8f * Anim.OutCubic(k)));
                        transform.localScale = Scaled(Vector3.one * (1f + 0.08f * Anim.OutCubic(k)));
                        transform.position = from + Vector3.up * 18f * Anim.OutCubic(k) * transform.lossyScale.y;
                        if (group != null) group.alpha = 1f - 0.25f * k;
                        break;
                    case Style.Warped:
                        SetVeil(new Color(WarpViolet.r, WarpViolet.g, WarpViolet.b, 0.6f * k));
                        transform.localRotation = Quaternion.Euler(0, 0, startTilt + 25f * Anim.InQuad(k));
                        transform.localScale = Scaled(new Vector3(1f - 0.25f * k, 1f + 0.08f * k, 1));
                        break;
                }
                return;
            }
            Vector3 to = lastTo;
            if (control == Vector3.zero && Mode == Style.Exiled) from = transform.position; // continue from the lift
            if (control == Vector3.zero) control = Anim.ArcControl(from, to, Mode == Style.Exiled ? 0.05f : 0.15f);
            float t = Mathf.Clamp01((local - pre) / (Mode == Style.Exiled || Mode == Style.Warped ? Anim.Flight * 0.85f : Anim.Flight));
            float e = Mode == Style.Dies ? Anim.InOutCubic(t) : Anim.InOutCubic(t);
            transform.position = Anim.Arc(from, control, to, e);
            float lift = Mode == Style.Plain ? 1f + 0.06f * Anim.Bump(Mathf.Min(1, t * 1.6f)) : 1f;
            // A dying card stays big and readable most of the way, then shrinks into the graveyard at the end.
            float sizeE = Mode == Style.Dies ? Anim.InCubic(e) : e;
            float s = Mathf.Lerp(Mode == Style.Exiled ? 1.06f : Mode == Style.Dies ? 0.95f : 1f, endScale, sizeE) * lift;
            if (Mode == Style.Warped)
            {
                // Twisting away into the rift: spins and narrows as it goes.
                transform.localRotation = Quaternion.Euler(0, 0, startTilt + 25f + 300f * Anim.InCubic(t));
                transform.localScale = Scaled(new Vector3(s * Mathf.Lerp(0.75f, 0.2f, e), s * 1.08f, 1));
            }
            else
            {
                transform.localScale = Scaled(Vector3.one * s);
                transform.localRotation = Quaternion.Euler(0, 0, Mathf.LerpAngle(startTilt, 0, e) + Mathf.Sin(t * Mathf.PI) * -6f);
            }
            if (Mode == Style.Dies) SetVeil(new Color(0.04f, 0.03f, 0.04f, 0.58f));
            if (Mode == Style.Exiled) SetVeil(new Color(ExileLight.r, ExileLight.g, ExileLight.b, Mathf.Lerp(0.8f, 1f, t)));
            float fadeStart = Mode == Style.Dies ? 0.75f : 0.75f;
            if (group != null) group.alpha = t < fadeStart ? 1f : 1f - (t - fadeStart) / (1f - fadeStart);
            if (Mode == Style.Dies && !ashed && t >= 0.02f && fxLayer != null)
            {
                // The body crumbles: grey ash specks drift up off the card as it fades.
                ashed = true;
                Sparks.Burst(fxLayer, transform.position, new Color(0.62f, 0.58f, 0.55f, 0.95f), 14, 34f, 90f, 12f);
                Sparks.Burst(fxLayer, transform.position, new Color(1f, 0.45f, 0.15f, 1f), 6, 30f, 110f, 10f);
            }
            if (t >= 1f)
            {
                if (Mode != Style.Plain) ImpactRing.Spawn(fxLayer, to, endHeight * 1.6f, 0f,
                    Mode == Style.Exiled ? ExileLight : Mode == Style.Warped ? WarpViolet : new Color(0.75f, 0.7f, 0.65f));
                Destroy(gameObject);
            }
        }

        /// <summary>Exile: lifted into a column of white light, bleached, and gone upward. Warp: a violet portal
        /// opens under it, it twists and sinks into it, the portal snaps shut.</summary>
        void InPlaceStep(float local)
        {
            float k = Mathf.Clamp01(local / InPlace);
            float up = transform.lossyScale.y;
            if (Mode == Style.Dies)
            {
                DieStep(local);
                return;
            }
            if (Mode == Style.Exiled)
            {
                float lift = Anim.OutCubic(Mathf.Clamp01(local / 0.15f));
                float bleach = Mathf.Clamp01((local - 0.1f) / 0.18f);
                float fade = Mathf.Clamp01((local - 0.3f) / 0.3f);
                SetVeil(new Color(ExileLight.r, ExileLight.g, ExileLight.b, Mathf.Lerp(0.4f * lift, 0.82f, bleach))); // pale, never a blank slab
                transform.position = from + Vector3.up * (12f * lift + 44f * Anim.InCubic(fade)) * up;
                float sx = 1f + 0.05f * lift - 0.35f * Anim.InCubic(fade);
                transform.localScale = Scaled(new Vector3(sx, 1f + 0.05f * lift + 0.12f * fade, 1));
                transform.localRotation = Quaternion.Euler(0, 0, Mathf.LerpAngle(startTilt, 0, lift));
                if (group != null) group.alpha = 1f - fade;
                if (!flared && local >= 0.1f)
                {
                    // Exile's signature: a white-gold flare as the light takes it (death is dark red, warp violet).
                    flared = true;
                    ImpactRing.Spawn(fxLayer, from, FromHeight * 1.5f / Mathf.Max(0.0001f, fxLayer.lossyScale.y), 0f, new Color(1f, 0.9f, 0.6f));
                    ImpactRing.Spawn(fxLayer, from, FromHeight * 0.9f / Mathf.Max(0.0001f, fxLayer.lossyScale.y), 0.06f, Color.white);
                    ImpactRing.Spawn(fxLayer, from, FromHeight * 2.1f / Mathf.Max(0.0001f, fxLayer.lossyScale.y), 0.12f, new Color(1f, 0.82f, 0.4f));
                    // Gold motes rise into the light with it.
                    Sparks.Burst(fxLayer, from, new Color(1f, 0.85f, 0.4f, 1f), 18, 40f, 150f, 12f);
                }
                if (!sentSpark && local >= 0.32f && Target != null)
                {
                    // ...and where it went: a bright spark streaks to the exile pile.
                    sentSpark = true;
                    ManaOrb.Spawn(fxLayer, transform.position, Target, new Color(1f, 0.95f, 0.8f), 0f, 34);
                }
                if (shaft != null)
                {
                    float sh = Mathf.Clamp01(local / 0.12f) * (1f - Anim.InQuad(Mathf.Clamp01((local - 0.35f) / 0.25f)));
                    shaft.color = new Color(0.8f, 0.95f, 1f, 0.75f * sh);
                    shaft.rectTransform.sizeDelta = new Vector2(FromHeight * 0.9f, FromHeight * (2.6f + 0.8f * k)) / Mathf.Max(0.0001f, shaft.transform.parent.lossyScale.y);
                }
            }
            else
            {
                float tint = Mathf.Clamp01(local / 0.15f);
                float sink = Anim.InCubic(Mathf.Clamp01((local - 0.12f) / 0.33f));
                SetVeil(new Color(WarpViolet.r, WarpViolet.g, WarpViolet.b, 0.3f * tint)); // tinted, the art still reads
                if (portal != null)
                {
                    float open = Anim.OutBack(Mathf.Clamp01(local / 0.15f), 1.4f);
                    float shut = Anim.InCubic(Mathf.Clamp01((local - 0.45f) / 0.15f));
                    float d = FromHeight * 1.7f * Mathf.Max(0f, open) * (1f - shut) / Mathf.Max(0.0001f, portal.transform.parent.lossyScale.y);
                    portal.rectTransform.sizeDelta = new Vector2(d, d * 0.42f); // an ellipse lying on the table
                    portal.color = new Color(0.55f, 0.36f, 0.96f, 0.95f * (1f - shut));
                    portalGlow.rectTransform.sizeDelta = portal.rectTransform.sizeDelta * 1.5f;
                    portalGlow.color = new Color(0.55f, 0.36f, 0.96f, 0.55f * (1f - shut));
                }
                transform.localRotation = Quaternion.Euler(0, 0, startTilt + 8f * tint + 90f * sink);
                transform.localScale = Scaled(new Vector3(Mathf.Lerp(1f, 0.08f, sink), Mathf.Lerp(1f, 0.08f, sink), 1));
                transform.position = from + Vector3.down * FromHeight * 0.18f * sink;
                if (group != null) group.alpha = 1f - Mathf.Clamp01((sink - 0.7f) / 0.3f);
                if (!closed && local >= 0.45f)
                {
                    closed = true; // the portal snaps shut: a small, bright inward ring
                    ImpactRing.Spawn(fxLayer, from, FromHeight * 0.6f, 0f, new Color(0.85f, 0.7f, 1f));
                }
            }
            if (local >= InPlace)
            {
                Destroy(gameObject);
            }
        }

        bool closed;
        int ashWaves;

        /// <summary>
        /// Death, where it stands: a blood-dark hit and a shudder, the colour drains to ash, then the card crumbles
        /// away in waves of ash and embers (it never slides whole to the graveyard); only a dim ember goes there.
        /// </summary>
        void DieStep(float local)
        {
            const float Hit = 0.08f, Drain = 0.12f, Crumble = 0.24f, Length = Hit + Drain + Crumble;
            float scaleK = Mathf.Max(0.0001f, fxLayer != null ? fxLayer.lossyScale.y : 1f);
            float w = size.x * transform.lossyScale.x, h = size.y * transform.lossyScale.y;
            if (local < Hit)
            {
                float k = local / Hit;
                SetVeil(new Color(0.6f, 0.04f, 0.04f, 0.42f * (1 - 0.4f * k)));
                transform.position = from + (Anim.Reduced ? Vector3.zero : new Vector3(Mathf.Sin(local * 80f) * 6f * (1 - k), 0, 0) * transform.lossyScale.x);
                return;
            }
            float drain = Anim.OutCubic(Mathf.Clamp01((local - Hit) / Drain));
            float crumble = Mathf.Clamp01((local - Hit - Drain) / Crumble);
            SetVeil(Color.Lerp(new Color(0.6f, 0.04f, 0.04f, 0.25f), new Color(0.1f, 0.08f, 0.08f, 0.62f), drain));
            transform.position = from + Vector3.down * 10f * drain * transform.lossyScale.y;
            transform.localScale = Scaled(Vector3.one * (1f - 0.05f * drain - 0.12f * Anim.InQuad(crumble)));
            if (group != null) group.alpha = 1f - Anim.InQuad(crumble);
            // Ash breaks off in three waves, from the top of the card down, as it crumbles.
            while (fxLayer != null && ashWaves < 3 && crumble >= ashWaves / 3f + (local > Hit + Drain ? 0f : 1f))
            {
                float y = Mathf.Lerp(0.35f, -0.35f, ashWaves / 2f) * h;
                for (int i = 0; i < 3; i++)
                {
                    var at = transform.position + new Vector3(Mathf.Lerp(-0.35f, 0.35f, i / 2f) * w, y, 0);
                    Sparks.Burst(fxLayer, at, new Color(0.55f, 0.52f, 0.5f, 0.95f), 5, 18f, 120f, 12f);
                    if (i == 1) Sparks.Burst(fxLayer, at, new Color(1f, 0.42f, 0.12f, 1f), 3, 14f, 140f, 9f);
                }
                ashWaves++;
            }
            if (!sentSpark && crumble >= 0.5f && Target != null && fxLayer != null)
            {
                sentSpark = true; // what is left of it: a dim ember drifts to the graveyard
                ManaOrb.Spawn(fxLayer, transform.position, Target, new Color(0.75f, 0.25f, 0.15f), 0f, 26);
            }
            if (local >= Length) Destroy(gameObject);
        }

        void LightShaft()
        {
            // A soft vertical column of light behind the card (an elongated radial glow), on the effects layer.
            shaft = Ui.Panel(fxLayer, "Exile Light", new Color(0.8f, 0.95f, 1f, 0f), false);
            shaft.sprite = Theme.Dot;
            shaft.raycastTarget = false;
            shaft.transform.position = from + Vector3.up * FromHeight * 0.5f;
            shaft.rectTransform.sizeDelta = Vector2.zero;
            shaft.transform.SetSiblingIndex(Mathf.Max(0, transform.GetSiblingIndex()));
        }

        void OnDestroy()
        {
            if (shaft != null) Destroy(shaft.gameObject);
            if (portal != null) Destroy(portal.gameObject);
            if (portalGlow != null) Destroy(portalGlow.gameObject);
        }

        UnityEngine.UI.Image portal, portalGlow;

        void Portal()
        {
            // A violet rift opening on the table under the card (a soft glow and a bright ring), behind it.
            Vector3 at = from + Vector3.down * FromHeight * 0.18f;
            portalGlow = Ui.Panel(fxLayer, "Warp Glow", new Color(0, 0, 0, 0), false);
            portalGlow.sprite = Theme.Dot;
            portal = Ui.Panel(fxLayer, "Warp Portal", new Color(0, 0, 0, 0), false);
            portal.sprite = Theme.Ring;
            foreach (var i in new[] { portalGlow, portal })
            {
                i.raycastTarget = false;
                i.transform.position = at;
                i.rectTransform.sizeDelta = Vector2.zero;
                i.transform.SetSiblingIndex(Mathf.Max(0, transform.GetSiblingIndex()));
            }
        }

        /// <summary>Its scale as it was when it left (a spotlight card is drawn smaller), times this.</summary>
        Vector3 Scaled(Vector3 k) => new Vector3(k.x * baseScale.x, k.y * baseScale.y, 1);
        Vector3 baseScale = Vector3.one, lastTo;
        float endHeight = 80f;

        void SetVeil(Color c)
        {
            if (veil != null) veil.color = c;
        }
    }
}
