using System.Collections.Generic;
using System;
using System.Linq;
using System.Text;
using MTGFabric.Cards;
using MTGFabric.Game;
using MTGFabric.Protocol;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace MTGFabric.UI
{
    /// <summary>
    /// One card on screen, kept for as long as the card is shown (see <see cref="CardPool"/>) and re-bound in place.
    /// Layers: the cell (placed by the layout) → Motion (slides the card from where it was) → Highlight + Frame
    /// (card visuals; the hand fans them, tapping turns them).
    /// The Forge highlight (blue playable / amber auto-tap / rose selectable / white chosen) comes with an icon badge,
    /// so colour is never the only signal. Hover shows the card in the inspector; click sends selectCard.
    /// </summary>
    public sealed class CardWidget : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, IPointerClickHandler
    {
        public const float BaseWidth = 100, BaseHeight = 140;
        /// <summary>Every card this widget stands for (a pile of identical cards), set by the table.</summary>
        public List<int> PileIds = new List<int>();
        const float Ease = 14f;

        CardState card;
        public int CardId => card.id;
        public CardState Card => card;
        Action<CardState> onHover;
        Action<CardState> onClick;
        RectTransform motion;
        string boundKey;
        float tapAngle, shownTapAngle;
        Vector2 motionOffset;
        RectTransform badges; // upright layer around the card: counters, keywords, P/T (never turned when tapped)
        /// <summary>The card's body (shadow, glows, highlight, frame, keyword effects): turned as one when tapped, so no
        /// glow is left upright behind a tapped card. The medallions stay upright on the shown card's edges.</summary>
        RectTransform turn, shadowLayer, combatMedal, pickMedal;
        Vector2 cardSize;
        Image castShadow;
        Vector2 restingShadow;
        float restingAlpha, hoverHeight, lastHeight;
        bool overCard, onBoard;
        float shakeAge = -1;

        /// <summary>Extra offset of the visuals (e.g. a hovered card rising out of a row).</summary>
        public Vector2 Lift;
        /// <summary>Where the card leans to (eased): attackers lean toward the opponent they attack.</summary>
        public Vector2 Lean;
        Vector2 leanNow, leanVel;

        /// <summary>A short sideways shake (e.g. Forge refused the click).</summary>
        public void Shake() => shakeAge = 0;

        Vector2 strikeTo;
        float strikeAge = -1, strikeDelay;

        /// <summary>
        /// A combat swing: after <paramref name="delay"/>, the card draws back a little, lunges toward
        /// <paramref name="towards"/> (an offset in its own space) and settles back.
        /// </summary>
        public void Strike(Vector2 towards, float delay) => Strike(towards, delay, Vector2.zero);

        Vector2 strikeBack;

        /// <summary>A swing with its own wind-up (<paramref name="windBack"/>, an offset away from the target): when the
        /// lunge itself must stay short (the phase strip is right in front), a big draw-back still gives it a throw.</summary>
        public void Strike(Vector2 towards, float delay, Vector2 windBack, bool sound = true)
        {
            strikeBack = windBack;
            strikeTo = towards;
            strikeDelay = delay;
            strikeAge = 0;
            swingPending = sound;
        }

        bool swingPending;

        /// <summary>Length of a <see cref="Strike"/> (without its delay); the hit lands at <see cref="StrikeHit"/>.</summary>
        public const float StrikeLength = 0.58f, StrikeHit = 0.25f, HitStop = 0.055f;

        Vector2 StrikeOffset()
        {
            if (strikeAge < 0) return Vector2.zero;
            strikeAge += Anim.Dt;
            float t = strikeAge - strikeDelay;
            if (t <= 0) return Vector2.zero;
            if (t >= StrikeLength) { strikeAge = -1; return Vector2.zero; }
            const float wind = .145f;
            if (t >= wind && swingPending) { swingPending = false; Sfx.Play("swing"); }
            Vector2 back = strikeBack != Vector2.zero ? strikeBack : -.15f * strikeTo;
            if (t < wind) return back * Mathf.SmoothStep(0, 1, t / wind);
            if (t < StrikeHit)
            {
                float speed = (t - wind) / (StrikeHit - wind);
                return Vector2.Lerp(back, strikeTo, speed * speed);
            }
            if (t < StrikeHit + HitStop) return strikeTo;
            float recoil = (t - StrikeHit - HitStop) / (StrikeLength - StrikeHit - HitStop);
            // Pull past rest, then damp the last few pixels without moving the grid slot.
            return strikeTo * Mathf.Pow(1 - recoil, 3) +
                back * (.55f * Mathf.Sin(recoil * Mathf.PI) * (1 - recoil));
        }

        /// <summary>The layer that moves the card's visuals (for animations and hand poses).</summary>
        public RectTransform Motion => motion;

        Vector2 poseOffset;

        /// <summary>
        /// Where the card is on its way (its flight), without its pose on top (attack lean, hover lift, a swing, a
        /// shake). A move between two states starts from here: starting from the drawn position baked the lean into
        /// the flight, and every state added it again (an attacker crept a card height forward over a few states).
        /// </summary>
        public Vector3 FlightPosition => motion.position - (motion.parent != null ? motion.parent.TransformVector(poseOffset) : (Vector3)poseOffset)
            + HeldOffset;

        /// <summary>
        /// How far a hand card being played stands from its slot (held where it was dropped or lifted when clicked:
        /// HandCard moves the visuals inside Motion). It leaves the hand from there, not from its slot.
        /// </summary>
        public Vector3 HeldOffset
        {
            get
            {
                var h = GetComponent<HandCard>();
                if (h == null || !h.PlayHeld) return Vector3.zero;
                foreach (RectTransform v in motion)
                    if (v.gameObject.activeSelf) return v.position - motion.position;
                return Vector3.zero;
            }
        }

        /// <summary>The scale of a hand card's visuals (a hovered card is shown bigger), else 1.</summary>
        public float HeldScale
        {
            get
            {
                var h = GetComponent<HandCard>();
                if (h == null || !h.PlayHeld) return 1f;
                foreach (RectTransform v in motion)
                    if (v.gameObject.activeSelf) return v.localScale.y;
                return 1f;
            }
        }
        RectTransform ptPlate;
        /// <summary>The power/toughness box pops (damage just changed it: the new toughness is already in red).</summary>
        public void PopPowerToughness()
        {
            if (ptPlate == null) return;
            Juice.Punch(ptPlate, 0.45f);
        }
        /// <summary>The card's body, which lifts on hover and turns when tapped: things drawn on the card belong here.</summary>
        public RectTransform Turn => turn;

        /// <summary>Creates and binds a card (for one-off use, e.g. in popups).</summary>
        public static CardWidget Create(Transform parent, CardState card, CardHighlight highlight, float scale,
            Action<CardState> onHover, Action<CardState> onClick, int stackCount = 1, string combatNote = null)
        {
            var w = CreateEmpty(parent, card.id, onHover, onClick);
            w.Bind(card, highlight, scale, stackCount, combatNote);
            return w;
        }

        public static CardWidget CreateEmpty(Transform parent, int id, Action<CardState> onHover, Action<CardState> onClick)
        {
            var cell = Ui.Rect(parent, "Card " + id);
            var hit = cell.gameObject.AddComponent<Image>(); // raycast target for hover/click covering the whole cell
            hit.color = new Color(0, 0, 0, 0);
            var w = cell.gameObject.AddComponent<CardWidget>();
            w.motion = Ui.Rect(cell, "Motion");
            w.onHover = onHover;
            w.onClick = onClick;
            return w;
        }

        public void SetHandlers(Action<CardState> hover, Action<CardState> click)
        {
            onHover = hover;
            onClick = click;
        }

        /// <summary>Shows this card state; rebuilds the visuals only if something visible changed.</summary>
        /// <param name="battlefield">True only for permanents on the battlefield: keyword effects that lift the card
        /// (flying) show there, never in the hand, command zone or popups.</param>
        /// <param name="commanderSeats">The table's multiplayer Commander presentation gate.</param>
        public void Bind(CardState c, CardHighlight highlight, float scale, int stackCount = 1, string combatNote = null,
            bool battlefield = false, bool commanderSeats = false, bool commandDock = false)
        {
            card = c;
            name = "Card " + c.id;
            string key = string.Join("|", c.name, c.setCode, Cards.PreferredPrintings.Version, c.faceDown, c.power, c.toughness, c.damage, c.summoningSick,
                c.keywords == null ? "" : string.Join(",", c.keywords),
                c.counters == null ? "" : string.Join(",", c.counters.Select(k => k.Key + k.Value)), highlight, scale, stackCount, combatNote, battlefield, commanderSeats, commandDock,
                highlight == CardHighlight.Selectable || highlight == CardHighlight.Playable ? SelectableIcon : null);
            // A copy or effect can change the public face without changing the name or ID.
            if (!TitleLayers(battlefield, c.faceDown, BaseWidth * scale, commanderSeats).inner)
                key += $"|{c.typeLine}|{c.token}|{c.manaCost}|{string.IsNullOrEmpty(c.text)}";
            bool wasTapped = tapAngle != 0;
            tapAngle = c.tapped ? -90 : 0;
            if (boundKey != null && c.tapped && !wasTapped) Sfx.Play("tap");
            if (key == boundKey) return;
            boundKey = key;
            Ui.Clear(motion);
            Build(c, highlight, scale, stackCount, combatNote, battlefield, commanderSeats, commandDock);
        }

        // ------------------------------------------------------------------
        //  Flight: the card's visuals travel from where the card was to where the layout puts it.
        // ------------------------------------------------------------------

        Vector2 flyFrom, flyControl;
        float flyStart = -1, flyLength, flyScaleFrom = 1, flyLift;
        Vector2 lastFlyPos;
        float tilt;
        System.Action onArrive;

        /// <summary>The card's height as drawn (in its own units), for flights that start or end at another size.</summary>
        public float CardHeight => cardSize.y > 0 ? cardSize.y : BaseHeight;

        /// <summary>The card is still travelling to its place.</summary>
        public bool Flying => flyStart >= 0;
        /// <summary>How far the card is turned right now (tapped = -90).</summary>
        public float ShownTapAngle => shownTapAngle;
        /// <summary>A long flight (drawn, played, revealed), not a short hop within its row.</summary>
        public bool LongFlight => Flying && (flyLift > 0 || revealing);

        /// <summary>Seconds until this card is at rest in its slot (0 when it is not moving).</summary>
        public float FlightLeft => !Flying ? 0f : Mathf.Max(0f, flyStart + flyLength - Anim.Now) + (revealing ? revealHold + revealSettle : 0f);

        /// <summary>
        /// Starts the card's visuals at a world position; they fly into place. Short hops (a row making room) are a
        /// quick slide; real trips across the table arc, lift off the felt, lean into the turn and land.
        /// </summary>
        /// <param name="scaleFrom">Size at the start, relative to the card's size here (e.g. a small library pile).</param>
        /// <param name="delay">Wait before leaving (cards in a sequence ripple one after another).</param>
        public void SlideFrom(Vector3 worldPosition, float scaleFrom = 1f, float delay = 0f)
        {
            Vector2 here = ((RectTransform)transform.parent).InverseTransformPoint(transform.position);
            Vector2 there = ((RectTransform)transform.parent).InverseTransformPoint(worldPosition);
            flyFrom = there - here; // a card already in flight restarts from where it is drawn now
            revealing = false;
            dropping = false;
            float dist = flyFrom.magnitude;
            if (dist < 2f) { flyStart = -1; return; }
            float canvasScale = Mathf.Max(0.01f, transform.lossyScale.x);
            bool hop = dist * canvasScale < 140f * Mathf.Max(0.5f, Screen.height / 1080f) && Mathf.Approximately(scaleFrom, 1f);
            flyLength = hop ? Anim.Reflow : Anim.Flight + Mathf.Clamp(dist / 4000f, 0f, 0.08f);
            flyControl = hop ? flyFrom * 0.5f : (Vector2)Anim.ArcControl(flyFrom, Vector2.zero, 0.12f);
            flyLift = hop ? 0f : 0.07f;
            flyScaleFrom = Mathf.Clamp(scaleFrom, 0.25f, 2f);
            flyStart = Anim.Now + delay;
            lastFlyPos = flyFrom;
            motionOffset = flyFrom;
            motion.anchoredPosition = flyFrom;
            if (!hop) Ui.GetOrAdd<DrawOnTop>(gameObject).For(delay + flyLength + 0.05f);
        }

        Image flipBack;
        bool flipping;

        /// <summary>The coming flight starts face down and turns face up on the way (a card drawn from the library).</summary>
        public void FlipOnTheWay()
        {
            if (!Flying) return;
            if (flipBack == null)
            {
                flipBack = Ui.Panel(motion, "Flip Back", Color.white, false);
                flipBack.sprite = TableArt.CardBack;
                flipBack.raycastTarget = false;
            }
            flipBack.rectTransform.sizeDelta = cardSize.y > 0 ? cardSize : new Vector2(BaseWidth, BaseHeight);
            flipBack.transform.SetAsLastSibling();
            flipBack.gameObject.SetActive(true);
            flipping = true;
        }

        /// <summary>Width factor of a card turning over (1 = flat, 0 = edge on) and whether the back shows.</summary>
        float FlipWidth(float e)
        {
            if (!flipping) return 1f;
            // Turns over during the middle of the trip: back until 35%, edge-on at 50%, face from there.
            // A reveal turns over as it arrives at the top, where you are looking (a visible half-second turn).
            float k = revealing ? Mathf.InverseLerp(0.55f, 0.98f, e) : Mathf.InverseLerp(0.2f, 0.65f, e);
            bool back = k < 0.5f;
            if (flipBack != null) flipBack.gameObject.SetActive(back);
            return Mathf.Max(0.03f, Mathf.Abs(Mathf.Cos(k * Mathf.PI)));
        }

        void EndFlip()
        {
            flipping = false;
            if (flipBack != null) flipBack.gameObject.SetActive(false);
        }

        Image hitFlash;
        float hitAge = -1;

        /// <summary>A hit: the card flashes red-white and fades back (with <see cref="Shake"/> and the damage number).</summary>
        public void HitFlash() => HitFlash(null);

        Color? flashTint;

        /// <summary>A flash in a colour (mana merging into the spell glows in the mana's colour, more softly).</summary>
        public void HitFlash(Color? tint)
        {
            flashTint = tint;
            if (hitFlash == null)
            {
                hitFlash = Ui.Round(Ui.Panel(motion, "Hit Flash", new Color(1, 0.4f, 0.35f, 0), false)); // the card's own rounded shape
                hitFlash.raycastTarget = false;
            }
            hitFlash.rectTransform.sizeDelta = cardSize.y > 0 ? cardSize : new Vector2(BaseWidth, BaseHeight);
            hitFlash.transform.SetAsLastSibling();
            hitAge = 0;
        }

        void HitStep()
        {
            if (hitAge < 0 || hitFlash == null) return;
            hitAge += Anim.Dt;
            float k = hitAge / 0.28f;
            if (k >= 1) { hitAge = -1; hitFlash.color = new Color(1, 0.4f, 0.35f, 0); return; }
            hitFlash.transform.localRotation = turn != null ? turn.localRotation : Quaternion.identity;
            if (flashTint.HasValue) { var c = flashTint.Value; hitFlash.color = new Color(c.r, c.g, c.b, 0.5f * (1 - k) * (1 - k)); return; }
            hitFlash.color = new Color(1, Mathf.Lerp(0.95f, 0.35f, k), Mathf.Lerp(0.9f, 0.3f, k), 0.55f * (1 - k) * (1 - k));
        }

        float slamAge = -1;

        /// <summary>The landing of a permanent: it comes down a touch big, presses into the felt and settles.</summary>
        public void Slam() => slamAge = 0;

        bool dropping;

        /// <summary>The coming flight ends in a drop onto the table: it travels a little raised (1.15x), then
        /// falls into place, faster at the end, so the contact frame is the impact (a permanent entering).</summary>
        public void DropOnArrival()
        {
            if (Flying && !revealing) dropping = true;
        }

        /// <summary>The squash on contact: wider and flatter for ~60 ms, back to rest by ~180 ms.</summary>
        Vector2 SlamScale()
        {
            if (slamAge < 0) return Vector2.one;
            slamAge += Anim.Dt;
            const float length = 0.18f;
            float t = slamAge / length;
            if (t >= 1f) { slamAge = -1; return Vector2.one; }
            float k = t < 0.33f ? Anim.OutQuad(t / 0.33f) : 1f - Anim.OutCubic((t - 0.33f) / 0.67f);
            return new Vector2(1f + 0.05f * k, 1f - 0.07f * k);
        }

        // A reveal on the way: the card stops big at a point (a draw shown to you), holds, then settles into place.
        Vector2 revealAt;
        float revealScale = 1f, revealHold, revealSettle;
        bool revealing;

        /// <summary>
        /// The card's slot moved (the row re-laid out) while it is in flight: keep the flight going from where it is
        /// and just aim it at the new slot. (Restarting it from the old slot made cards jump, and dropped a reveal.)
        /// </summary>
        public void Reslot(Vector3 oldSlotWorld)
        {
            var parent = (RectTransform)transform.parent;
            Vector2 delta = (Vector2)parent.InverseTransformPoint(oldSlotWorld) - (Vector2)parent.InverseTransformPoint(transform.position);
            flyFrom += delta;
            flyControl += delta;
            if (revealing) revealAt += delta;
            lastFlyPos += delta;
            motionOffset += delta;
        }

        /// <summary>The coming flight stops at <paramref name="world"/> at <paramref name="scale"/> times its size,
        /// holds there to be read, then settles into its slot (a drawn card).</summary>
        public void RevealOnTheWay(Vector3 world, float scale, float hold = 0.28f, float settle = 0.22f)
        {
            if (!Flying) { Anim.Mark("reveal-skipped " + CardId); return; }
            Anim.Mark("reveal " + CardId);
            var parent = (RectTransform)transform.parent;
            revealAt = (Vector2)parent.InverseTransformPoint(world) - (Vector2)parent.InverseTransformPoint(transform.position);
            revealScale = scale;
            revealHold = hold;
            revealSettle = settle;
            revealing = true;
            flyControl = Anim.ArcControl(flyFrom, revealAt, 0.1f);
            Ui.GetOrAdd<DrawOnTop>(gameObject).For(flyStart - Anim.Now + flyLength + hold + settle + 0.05f);
        }

        /// <summary>Holds the coming flight back a moment (e.g. a draw waiting for the turn banner).</summary>
        public void DelayFlight(float seconds)
        {
            if (Flying) flyStart += seconds;
        }

        /// <summary>Uses a longer flight than the default (e.g. a draw, which should be followed by eye).</summary>
        public void FlightLength(float seconds)
        {
            if (Flying) flyLength = seconds;
        }

        /// <summary>Runs once when the current flight lands (e.g. the slam of a permanent arriving). Right away if not flying.</summary>
        public void OnArrive(System.Action action)
        {
            if (!Flying) { action?.Invoke(); return; }
            onArrive += action;
        }

        /// <summary>Where the flight puts the visuals this frame (offset from home), and their scale and lean.</summary>
        float flipWidth = 1f;

        void FlightStep(out float scale, out float lean)
        {
            scale = 1f;
            lean = 0f;
            flipWidth = 1f;
            if (!Flying) { motionOffset = Vector2.zero; return; }
            float t = (Anim.Now - flyStart) / flyLength;
            if (t < 0) { motionOffset = flyFrom; scale = flyScaleFrom; flipWidth = FlipWidth(0); return; }
            // Reduced Motion: no travel. The card is shown where it is going (a drawn card's reading spot, else its
            // slot) for the same time, so everything timed on its arrival still happens.
            if (Anim.Reduced && t < 1f)
            {
                EndFlip();
                motionOffset = revealing ? revealAt : Vector2.zero;
                scale = revealing ? revealScale : 1f;
                tilt = 0;
                return;
            }
            if (revealing && t >= 1f)
            {
                // Held big where it can be read, then a smooth settle into the slot.
                float after = Anim.Now - flyStart - flyLength;
                EndFlip();
                if (after < revealHold) { motionOffset = revealAt; scale = revealScale; lean = tilt = Mathf.Lerp(tilt, 0, Anim.Smooth(20f)); return; }
                float k = (after - revealHold) / revealSettle;
                if (k < 1f && !Anim.Reduced) // (Reduced Motion: straight into its slot)
                {
                    float e2 = Anim.InOutCubic(k);
                    motionOffset = Vector2.Lerp(revealAt, Vector2.zero, e2);
                    scale = Mathf.Lerp(revealScale, 1f, e2);
                    return;
                }
                revealing = false;
            }
            if (t >= 1f)
            {
                EndFlip();
                dropping = false;
                flyStart = -1;
                motionOffset = Vector2.zero;
                tilt = 0;
                var arrive = onArrive;
                onArrive = null;
                arrive?.Invoke();
                return;
            }
            // Launch briskly, settle softly: you see it travel, and it eases into place.
            float e = flyLift > 0 ? 0.55f * Anim.OutCubic(t) + 0.45f * Anim.InOutCubic(t) : Anim.OutCubic(t);
            if (revealing) e = Anim.OutCubic(t);
            if (dropping) e = Anim.OutCubic(Mathf.Min(1f, t / 0.75f)); // there by 75%, then it falls // to the reveal point: quick out, soft stop
            Vector2 pos = Anim.Arc(flyFrom, flyControl, revealing ? revealAt : Vector2.zero, e);
            // Lean into the direction of travel (like a card flicked across a table), easing upright as it lands.
            float vx = (pos.x - lastFlyPos.x) / Mathf.Max(0.001f, Anim.Dt);
            lastFlyPos = pos;
            float want = Mathf.Clamp(-vx * 0.004f, -9f, 9f) * (1 - e) * (revealing ? 0.4f * (1 - t) : 1f); // a reveal arrives upright
            tilt = Mathf.Lerp(tilt, want, Anim.Smooth(30f));
            lean = tilt;
            scale = Mathf.Lerp(flyScaleFrom, revealing ? revealScale : 1f, Anim.OutCubic(t)) * (1f + flyLift * Anim.Bump(Mathf.Min(1, t * 1.3f)));
            if (dropping)
            {
                float held = Mathf.Lerp(flyScaleFrom, 1.15f, Anim.OutCubic(Mathf.Min(1f, t / 0.7f)));
                scale = t < 0.7f ? held : Mathf.Lerp(1.15f, 1f, Anim.InQuad((t - 0.7f) / 0.3f));
            }
            flipWidth = FlipWidth(e);
            motionOffset = pos;
        }

        void Update()
        {
            float t = Anim.Smooth(Ease);
            FlightStep(out float flyScale, out float flyLean);
            Vector2 slam = SlamScale();
            HitStep();
            ApplyDepth(flyScale, flyLean, slam);
            float shake = 0;
            if (shakeAge >= 0)
            {
                shakeAge += Anim.Dt;
                shake = shakeAge > 0.3f ? 0 : Mathf.Sin(shakeAge * 60) * 10 * (1 - shakeAge / 0.3f);
                if (shakeAge > 0.3f) shakeAge = -1;
            }
            // A springy step (attacking, blocking): quick, overshoots a hair and settles, so it reads as a deliberate move.
            float dt = Anim.Dt;
            for (int i = 0; i < 2; i++) // two half steps keep the spring steady on slow frames
            {
                leanVel += ((Lean - leanNow) * 260f - leanVel * 26f) * (dt * 0.5f);
                leanNow += leanVel * (dt * 0.5f);
            }
            if ((Lean - leanNow).sqrMagnitude < 0.04f && leanVel.sqrMagnitude < 1f) { leanNow = Lean; leanVel = Vector2.zero; }
            // Flyers used to bob up and down (a 3 px sine). On screen that read as jitter: a few pixels moving every
            // frame snap from pixel to pixel, and a card that moves under a resting pointer flickers its hover.
            // Flying is shown by the deep, offset shadow alone: the card sits still, "lifted" off the table.
            poseOffset = new Vector2(shake, 0) + Lift + leanNow + StrikeOffset();
            motion.anchoredPosition = motionOffset + poseOffset;
            if (!Mathf.Approximately(shownTapAngle, tapAngle))
            {
                // Tapping is a crisp quarter turn (about 0.16 s), not a long slow tail.
                shownTapAngle = Mathf.MoveTowards(Mathf.Lerp(shownTapAngle, tapAngle, Anim.Smooth(18f)), tapAngle, 240f * Anim.Dt);
                if (Mathf.Abs(shownTapAngle - tapAngle) < 0.5f) shownTapAngle = tapAngle;
                if (GetComponent<HandCard>() == null && turn != null)
                {
                    turn.localRotation = Quaternion.Euler(0, 0, shownTapAngle);
                    foreach (Transform sh in shadowLayer) sh.localRotation = turn.localRotation;
                }
                FitBadges();
            }
        }

        // Tilt only Motion. The grid slot, input surface, tap angle and arrow anchor
        // stay on the table plane. A reveal is flat throughout its reading pause.
        void ApplyDepth(float scale, float lean, Vector2 slam)
        {
            bool reduced = Anim.Reduced;
            float want = !reduced && onBoard && overCard && !Flying ? 1 : 0;
            hoverHeight = reduced ? 0 : Mathf.MoveTowards(hoverHeight, want, Anim.Dt * 9);
            float flight = 0;
            if (!reduced && LongFlight && flyLength > 0)
            {
                float t = Mathf.Clamp01((Anim.Now - flyStart) / flyLength);
                flight = dropping ? Mathf.SmoothStep(0, 1, t * 3) * (1 - Mathf.InverseLerp(.7f, 1, t)) : Anim.Bump(t);
            }
            float swing = reduced || strikeAge < 0 ? 0 : Anim.Bump((strikeAge - strikeDelay) / StrikeLength);
            float height = Mathf.Max(flight, Mathf.Max(.53f * swing, .4f * hoverHeight));
            float pitch = 13 * flight + 6 * swing;
            float yaw = Mathf.Clamp(lean * 1.8f, -15, 15) * flight;
            scale *= 1 + .035f * hoverHeight;
            motion.localScale = new Vector3(scale * slam.x * flipWidth, scale * slam.y, 1);
            motion.localRotation = Quaternion.Euler(pitch, yaw, lean);
            if (castShadow == null || Mathf.Approximately(height, lastHeight)) return;
            lastHeight = height;
            var shadow = castShadow.rectTransform;
            shadow.anchoredPosition = restingShadow + new Vector2(10, -19) * (height * CardHeight / BaseHeight);
            shadow.localScale = Vector3.one * (1 + .12f * height);
            castShadow.color = new Color(0, 0, 0, restingAlpha * (1 - .42f * height));
        }

        Image blockTarget;

        // Independent of the ordinary view binding: beginning a drag must not rebuild a card.
        public void BlockTarget(bool visible, bool assigned = false)
        {
            if (!visible)
            {
                if (blockTarget) blockTarget.enabled = false;
                return;
            }
            if (!blockTarget)
            {
                var frame = (RectTransform)turn.Find("Frame");
                blockTarget = Ui.Round(Ui.Panel(turn, "Block target", Color.white, false));
                blockTarget.rectTransform.sizeDelta = frame.sizeDelta + Vector2.one * 12;
                blockTarget.transform.SetSiblingIndex(frame.GetSiblingIndex());
            }
            blockTarget.color = assigned ? Theme.Gold : Theme.Accent;
            blockTarget.enabled = true;
        }

        Image targetRing, responseEdge;

        /// <summary>Static, non-interactive rim for the single emphasized hand response.</summary>
        internal void SetResponseEdge(bool visible)
        {
            if (!visible)
            {
                if (responseEdge) responseEdge.enabled = false;
                return;
            }
            if (!responseEdge)
            {
                var frame = turn != null ? turn.Find("Frame")?.GetComponent<Image>() : null;
                if (frame == null) return;
                var mint = Tokens.Main(UiState.Playable);
                mint.a = 0.9f;
                responseEdge = Ui.Round(Ui.Panel(turn, "Response edge", mint, false));
                responseEdge.pixelsPerUnitMultiplier = frame.pixelsPerUnitMultiplier;
                responseEdge.rectTransform.sizeDelta = frame.rectTransform.sizeDelta + Vector2.one * 6f;
                responseEdge.transform.SetSiblingIndex(frame.transform.GetSiblingIndex());
            }
            responseEdge.enabled = true;
        }

        /// <summary>A soft ring in the targeting colour: "the stack object you are looking at points here" (hovering
        /// a stack entry). Purely visual, like <see cref="BlockTarget"/>, and independent of the view binding.</summary>
        public void TargetRing(bool visible, Color color)
        {
            if (!visible)
            {
                if (targetRing) targetRing.enabled = false;
                return;
            }
            if (!targetRing)
            {
                var frame = (RectTransform)turn.Find("Frame");
                targetRing = Ui.Panel(turn, "Target ring", Color.white, false);
                targetRing.sprite = Theme.Soft;
                targetRing.type = Image.Type.Sliced;
                targetRing.raycastTarget = false;
                targetRing.rectTransform.sizeDelta = frame.sizeDelta + Vector2.one * 26;
                targetRing.transform.SetSiblingIndex(frame.GetSiblingIndex());
            }
            targetRing.color = color;
            targetRing.enabled = true;
        }

        // The plate survives art swaps. Do not draw a second, wrapping title under its translucent band.
        static (bool plate, bool inner) TitleLayers(bool battlefield, bool faceDown, float width, bool commanderSeats)
        {
            bool plate = battlefield && !faceDown && width < 160;
            return (plate, !plate || !commanderSeats);
        }

        // Only the text fallback of a plated Commander permanent uses the center of the face.
        // Keep the existing rows for rules and mana, and never borrow the pile badge or token sash area.
        static (float bottom, float top, float maxSize) CompactTypeBand(float scale, bool busyTop, bool hasRules)
        {
            float bottom = hasRules ? .42f : .28f;
            float top = busyTop ? .58f : .68f;
            float innerHeight = (BaseHeight - 8) * scale; // 4-unit inset on each side
            float line = (top - bottom) * innerHeight;
            return (bottom, top, Math.Min(Tokens.Type.Lead, Math.Min(BaseWidth * scale * .23f, line * .82f)));
        }

        RectTransform quantityFrame;
        TextMeshProUGUI quantityText;

        // Deck-editor counts are a single corner label, never a reason to fetch the same image,
        // destroy the card face or detach the hovered toolbar. Table binding keeps its normal rules.
        internal void SetDeckQuantity(int count, float scale) => PaintQuantity(count, scale, false, 0);

        void PaintQuantity(int count, float scale, bool token, float plate)
        {
            if (count <= 1)
            {
                if (quantityText != null) quantityText.transform.parent.gameObject.SetActive(false);
                return;
            }
            RectTransform rt;
            if (quantityText == null)
            {
                var badge = Ui.Round(Ui.Panel(quantityFrame, "Count", new Color(0.05f, 0.06f, 0.08f, 0.9f), false));
                rt = badge.rectTransform;
                var corner = token ? new Vector2(0, 1) : new Vector2(1, 1);
                rt.anchorMin = rt.anchorMax = rt.pivot = corner;
                rt.anchoredPosition = new Vector2(token ? 4 : -4, -4 - plate);
                quantityText = Ui.Text(rt, "", Mathf.Max(9, 12 * scale), Color.white, TextAlignmentOptions.Center);
                quantityText.raycastTarget = false;
                quantityText.textWrappingMode = TextWrappingModes.NoWrap;
                Ui.Stretch(quantityText.rectTransform);
            }
            else
            {
                rt = (RectTransform)quantityText.transform.parent;
                rt.gameObject.SetActive(true);
            }
            string label = "×" + count;
            quantityText.text = label;
            rt.sizeDelta = new Vector2(quantityText.GetPreferredValues(label).x + 10 * scale + 6, 18 * scale + 4);
        }

        void Build(CardState card, CardHighlight highlight, float scale, int stackCount, string combatNote,
            bool battlefield, bool commanderSeats, bool commandDock)
        {
            blockTarget = null;
            targetRing = null;
            responseEdge = null;
            float w = BaseWidth * scale, h = BaseHeight * scale;
            Ui.Size((RectTransform)transform, h, h); // square cell: fits the card upright or tapped
            // The shadow stays below the card when it taps (light from above): its shape turns, its offset doesn't.
            var shadowHolder = Ui.Rect(motion, "Shadow Layer");
            shadowLayer = shadowHolder;
            turn = Ui.Rect(motion, "Turn");
            combatMedal = pickMedal = null;
            Transform cell = turn;

            // Depth: a soft shadow under every card (deeper for flyers, which hover above the table).
            // Only on the battlefield: a flyer in the hand or a popup lies flat like any other card.
            bool flying = battlefield && card.HasKeyword("Flying") && !card.faceDown;
            onBoard = battlefield;
            hoverHeight = lastHeight = 0;
            var shadow = Ui.Panel(shadowHolder, "Shadow", new Color(0, 0, 0, flying ? 0.5f : 0.6f), false);
            shadow.sprite = Theme.Soft;
            shadow.type = Image.Type.Sliced;
            shadow.rectTransform.sizeDelta = new Vector2(w + 14 * scale, h + 14 * scale);
            shadow.rectTransform.anchoredPosition = flying ? new Vector2(9, -14) * scale : new Vector2(2, -5) * scale;

            castShadow = shadow;
            restingShadow = shadow.rectTransform.anchoredPosition;
            restingAlpha = shadow.color.a;

            KeywordEffects(cell, card, w, h);
            CombatGlow(cell, combatNote, w, h);

            // Highlight: a glow around the card (behind the frame), never a hard border.
            var border = Ui.Panel(cell, "Highlight", HighlightColor(highlight), false);
            border.sprite = Theme.Soft;
            border.type = Image.Type.Sliced;
            border.rectTransform.sizeDelta = new Vector2(w + 26, h + 26);
            border.enabled = highlight != CardHighlight.None;
            if (border.enabled) border.gameObject.AddComponent<Pulse>();
            // The occupied pedestal follows the card inside Turn, never its stationary square layout slot.
            if (commandDock && !card.faceDown) CommanderDockContour.Add(cell, w, h, highlight);
            // A legal target or a chosen card also gets a crisp ring at its edge: the soft glow alone was lost on a
            // dark mat at table size.
            if (highlight == CardHighlight.Selectable || highlight == CardHighlight.Chosen)
            {
                var ring = Ui.Round(Ui.Panel(cell, "Ring", HighlightColor(highlight), false));
                ring.pixelsPerUnitMultiplier = Mathf.Max(0.2f, 12f / Mathf.Max(1f, (w + 8) * 0.045f));
                ring.rectTransform.sizeDelta = new Vector2(w + 7, h + 7);
            }

            // A thin physical edge beneath the face, independent of the soft shadow.
            if (battlefield)
            {
                var edge = Ui.Round(Ui.Panel(cell, "Card edge", Theme.Background, false));
                edge.pixelsPerUnitMultiplier = Mathf.Max(.2f, 12f / Mathf.Max(1f, w * .045f));
                edge.rectTransform.sizeDelta = new Vector2(w + 1, h + 1);
                edge.rectTransform.anchoredPosition = new Vector2(.6f, -2.2f) * scale;
            }
            var frame = Ui.Panel(cell, "Frame", FrameColor(card));
            Ui.Round(frame);
            // A printed card's corners: a radius of about 4.5% of its width (the rounded sprite's corner is 12 px).
            frame.pixelsPerUnitMultiplier = Mathf.Max(0.2f, 12f / Mathf.Max(1f, w * 0.045f));
            frame.rectTransform.sizeDelta = new Vector2(w, h);
            frame.gameObject.AddComponent<Mask>(); // rounded corners for the art too
            turn.localRotation = Quaternion.Euler(0, 0, GetComponent<HandCard>() == null ? shownTapAngle : 0);
            shadow.rectTransform.localRotation = turn.localRotation;

            var art = Ui.Rect(frame.transform, "Art").gameObject.AddComponent<RawImage>();
            Ui.Stretch(art.rectTransform, 0, 0, 0, 0);
            art.raycastTarget = false;
            art.enabled = false;

            // Text face, shown until the card image is available.
            var inner = Ui.Panel(frame.transform, "Inner", new Color(0.074f, 0.084f, 0.078f, 0.82f), false);
            Ui.Stretch(inner.rectTransform, 4 * scale, 4 * scale, 4 * scale, 4 * scale);

            float fs = Mathf.Max(9, 12 * scale);
            var titles = TitleLayers(battlefield, card.faceDown, w, commanderSeats);
            if (titles.inner)
            {
                var name = Ui.Text(inner.transform, card.faceDown ? "Face-down" : card.name, fs, Theme.Text, TextAlignmentOptions.TopLeft, "Name");
                Ui.Stretch(name.rectTransform, 4, 0, 4, 3);
                name.fontStyle = FontStyles.Bold;
            }

            if (!card.faceDown)
            {
                var type = Ui.Text(inner.transform, ShortType(card.typeLine), fs * 0.8f, Theme.TextDim, TextAlignmentOptions.MidlineLeft, "Type");
                Ui.Stretch(type.rectTransform, 4, 0, 4, 0);
                type.textWrappingMode = TextWrappingModes.NoWrap;
                bool hasCost = !string.IsNullOrEmpty(card.manaCost) && card.manaCost != "no cost";
                float bottom = .42f, top = .58f;
                if (!titles.inner)
                {
                    var band = CompactTypeBand(scale, hasCost || stackCount > 1 || card.token,
                        !string.IsNullOrEmpty(card.text));
                    bottom = band.bottom;
                    top = band.top;
                    type.richText = false;
                    type.alignment = TextAlignmentOptions.Midline;
                    type.color = Theme.Text;
                    type.fontSizeMin = fs * .8f;
                    type.fontSizeMax = Mathf.Max(type.fontSizeMin, band.maxSize);
                    type.fontSize = type.fontSizeMax;
                    type.enableAutoSizing = true;
                }
                type.rectTransform.anchorMin = new Vector2(0, bottom);
                type.rectTransform.anchorMax = new Vector2(1, top);

                // What it does (rules text, power/toughness), so a card reads before its picture arrives.
                if (!string.IsNullOrEmpty(card.text))
                {
                    var rules = Ui.Text(inner.transform, Icons.Symbols(card.text), fs * 0.72f, Theme.Text, TextAlignmentOptions.TopLeft, "Rules");
                    rules.rectTransform.anchorMin = new Vector2(0, 0.06f);
                    rules.rectTransform.anchorMax = new Vector2(1, 0.42f);
                    rules.rectTransform.offsetMin = new Vector2(4, 0);
                    rules.rectTransform.offsetMax = new Vector2(-4, 0);
                    rules.enableAutoSizing = true;
                    rules.fontSizeMin = Mathf.Max(5, fs * 0.45f);
                    rules.fontSizeMax = fs * 0.72f;
                    rules.overflowMode = TextOverflowModes.Ellipsis;
                    rules.raycastTarget = false;
                }
                if (card.power.HasValue && card.toughness.HasValue)
                {
                    var pt = Ui.Text(inner.transform, card.power + "/" + card.toughness, fs, Theme.Text, TextAlignmentOptions.BottomRight, "PT");
                    Ui.Stretch(pt.rectTransform, 4, 2, 4, 0);
                    pt.fontStyle = FontStyles.Bold;
                    pt.raycastTarget = false;
                }
                if (hasCost)
                {
                    var cost = Ui.Text(inner.transform, Icons.ManaCost(card.manaCost), fs * 0.85f, Theme.TextDim, TextAlignmentOptions.TopRight, "Cost");
                    Ui.Stretch(cost.rectTransform, 4, 0, 4, 0);
                    cost.rectTransform.anchorMin = new Vector2(0, 0.58f);
                    cost.rectTransform.anchorMax = new Vector2(1, 0.74f);
                }
            }

            if (!card.faceDown)
            {
                CardImages.Instance.Get(card.name, card.Printing, tex =>
                {
                    if (art == null) return; // widget was redrawn meanwhile
                    art.texture = tex;
                    art.enabled = true;
                    inner.gameObject.SetActive(false);
                    frame.color = new Color(0.04f, 0.04f, 0.05f); // the printed card has its own border
                });
            }

            if (card.faceDown)
            {
                // Face down: the card's back, as a real face-down card looks (not a text box).
                art.texture = TableArt.CardBack.texture;
                art.enabled = true;
                inner.gameObject.SetActive(false);
                frame.color = new Color(0.04f, 0.04f, 0.05f);
            }

            if (card.token && !card.faceDown) TokenSash(frame.rectTransform, w, h);

            // On the battlefield a printed title is a few pixels tall: lay a readable name plate over it.
            float plate = titles.plate ? NamePlate(frame.rectTransform, card, w, h) : 0;

            quantityFrame = frame.rectTransform;
            quantityText = null;
            PaintQuantity(stackCount, scale, card.token, plate);

            Badges(motion, card, w, h, scale);

            if (combatNote != null)
            {
                // A round medallion standing on the card's top edge: sword (attacking), shield (blocking), both
                // (blocked). Mostly above the card, so the name under the top edge stays readable.
                bool attack = combatNote != "BLOCKING";
                float d = Mathf.Max(22, 30 * scale);
                var medal = Ui.Panel(motion, "Combat", Tokens.Main(attack ? UiState.Attacking : UiState.Blocking), false);
                combatMedal = medal.rectTransform;
                medal.sprite = Theme.Circle;
                medal.rectTransform.sizeDelta = new Vector2(d, d);
                medal.rectTransform.anchoredPosition = new Vector2(0, h / 2 + d * 0.4f);
                var ring = medal.gameObject.AddComponent<Outline>();
                ring.effectColor = new Color(0, 0, 0, 0.7f);
                ring.effectDistance = new Vector2(1.5f, -1.5f);
                var t = Ui.Text(medal.transform, CombatIcon(combatNote), d * 0.5f, Theme.OnGold, TextAlignmentOptions.Center);
                Ui.Stretch(t.rectTransform);
                t.textWrappingMode = TextWrappingModes.NoWrap;
            }

            string badgeText = HighlightBadge(highlight);
            if (badgeText != null)
            {
                // Outside the frame's rounded mask: a medallion centred on the card's bottom edge.
                float d = Mathf.Max(22, 26 * scale);
                var hb = Ui.Panel(motion, "Badge", HighlightColor(highlight), false);
                pickMedal = hb.rectTransform;
                hb.sprite = Theme.Circle;
                hb.rectTransform.sizeDelta = new Vector2(d, d);
                hb.rectTransform.anchoredPosition = new Vector2(0, -h / 2 + 2);
                var t = Ui.Text(hb.transform, badgeText, d * 0.55f, highlight == CardHighlight.Chosen ? Theme.Hex("#06120D") : Color.black, TextAlignmentOptions.Center);
                t.overflowMode = TextOverflowModes.Overflow;
                Ui.Stretch(t.rectTransform);
                t.fontStyle = FontStyles.Bold;
            }
            FitBadges(); // the medallions onto the edges of the card as shown (upright or tapped)
        }

        /// <summary>Any card under the pointer (for the floating preview), and when it leaves.</summary>
        public static event Action<CardWidget> HoverStarted;
        public static event Action<CardWidget> HoverEnded;

        public void OnPointerEnter(PointerEventData e)
        {
            overCard = true;
            onHover?.Invoke(card);
            HoverStarted?.Invoke(this);
        }

        public void OnPointerExit(PointerEventData e)
        {
            overCard = false;
            HoverEnded?.Invoke(this);
        }

        void OnDisable() => overCard = false;
        /// <summary>A card was right-clicked: the table opens <see cref="CardDetails"/> for it.</summary>
        public static event Action<CardState> DetailsRequested;

        /// <summary>Opens the details as a right-click would (the capture rig's autopilot).</summary>
        public static void RequestDetails(CardState card) { if (card != null && !card.faceDown) DetailsRequested?.Invoke(card); }

        public void OnPointerClick(PointerEventData e)
        {
            // Unity still sends the click at the end of a drag; the drag handler decides that gesture.
            if (e.button == PointerEventData.InputButton.Left && !e.dragging) onClick?.Invoke(card);
            // Right-click: the card's full details and rulings (any card you can see; never a face-down one).
            else if (e.button == PointerEventData.InputButton.Right && card != null && !card.faceDown) DetailsRequested?.Invoke(card);
        }

        /// <summary>
        /// Keyword effects behind/around the card (design doc): flying = lifted with a shadow, deathtouch = green glow,
        /// lifelink = gold glow, hexproof = blue, shroud = grey, indestructible = gold outline, menace = red at the base,
        /// haste = speed streaks. Every keyword also gets an icon (added in Build), so colour is never the only signal.
        /// </summary>
        /// <summary>
        /// A dark band across the top of a small battlefield card with its name in type that reads at table size
        /// (the printed title bar is a few pixels tall there). Inside the frame's mask, so it turns with the card.
        /// </summary>
        static float NamePlate(RectTransform frame, CardState card, float w, float h)
        {
            float band = Mathf.Clamp(h * 0.13f, 15, 22);
            var plate = Ui.Panel(frame, "Name Plate", new Color(0.036f, 0.042f, 0.039f, 0.86f), false).rectTransform;
            plate.anchorMin = new Vector2(0, 1);
            plate.anchorMax = new Vector2(1, 1);
            plate.pivot = new Vector2(0.5f, 1);
            plate.sizeDelta = new Vector2(0, band);
            plate.anchoredPosition = Vector2.zero;
            var rule = Ui.Panel(plate, "Rule", new Color(1, 1, 1, 0.12f), false).rectTransform;
            rule.anchorMin = Vector2.zero;
            rule.anchorMax = new Vector2(1, 0);
            rule.pivot = new Vector2(0.5f, 0);
            rule.sizeDelta = new Vector2(0, 1);
            var t = Ui.Text(plate, card.name, band * 0.66f, Theme.Text, TextAlignmentOptions.MidlineLeft, "Name");
            Ui.Stretch(t.rectTransform, Mathf.Max(3, w * 0.05f), 0, card.token ? w * 0.22f : 3, 0);
            t.fontStyle = FontStyles.Bold;
            t.enableAutoSizing = true;
            t.fontSizeMin = 8;
            t.fontSizeMax = band * 0.66f;
            t.textWrappingMode = TextWrappingModes.NoWrap;
            t.overflowMode = TextOverflowModes.Ellipsis;
            t.raycastTarget = false;
            return band;
        }

        /// <summary>
        /// A "TOKEN" sash across the top-right corner (as EDHPlay does), so tokens read as tokens at a glance. Inside
        /// the frame's rounded mask, which trims the band's ends to the card's edges; it turns with the card.
        /// </summary>
        static void TokenSash(RectTransform frame, float w, float h)
        {
            float band = Mathf.Max(11, w * 0.13f), inset = w * 0.2f;
            var sash = Ui.Panel(frame, "Token Sash", Theme.Hex("#E9DFC4"), false).rectTransform;
            sash.anchorMin = sash.anchorMax = new Vector2(1, 1);
            sash.pivot = new Vector2(0.5f, 0.5f);
            sash.sizeDelta = new Vector2(w * 0.95f, band);
            sash.anchoredPosition = new Vector2(-inset, -inset);
            sash.localRotation = Quaternion.Euler(0, 0, -45);
            var edge = sash.gameObject.AddComponent<Shadow>();
            edge.effectColor = new Color(0, 0, 0, 0.55f);
            edge.effectDistance = new Vector2(0, -Mathf.Max(1, band * 0.12f));
            // Thin gold lines along both edges, like a ribbon's hem.
            foreach (float y in new[] { 0f, 1f })
            {
                var hem = Ui.Panel(sash, "Hem", Theme.GoldDeep, false).rectTransform;
                hem.anchorMin = new Vector2(0, y);
                hem.anchorMax = new Vector2(1, y);
                hem.pivot = new Vector2(0.5f, y);
                hem.sizeDelta = new Vector2(0, Mathf.Max(1, band * 0.1f));
            }
            var label = Ui.Text(sash, "TOKEN", band * 0.62f, Theme.Hex("#06120D"), TextAlignmentOptions.Center);
            Ui.Stretch(label.rectTransform);
            label.fontStyle = FontStyles.Bold;
            label.characterSpacing = 6;
            label.textWrappingMode = TextWrappingModes.NoWrap;
            label.raycastTarget = false;
        }

        static void KeywordEffects(Transform cell, CardState c, float w, float h)
        {
            if (c.keywords == null || c.faceDown) return;
            Color? glow = c.HasKeyword("Deathtouch") ? new Color(0.25f, 0.9f, 0.35f, 0.55f)
                : c.HasKeyword("Lifelink") ? new Color(1f, 0.82f, 0.3f, 0.5f)
                : c.HasKeyword("Hexproof") ? new Color(0.35f, 0.65f, 1f, 0.5f)
                : c.HasKeyword("Shroud") ? new Color(0.746f, 0.717f, 0.667f, 0.45f)
                : (Color?)null;
            if (glow != null)
            {
                var g = Ui.Panel(cell, "Glow", new Color(glow.Value.r, glow.Value.g, glow.Value.b, Mathf.Min(1, glow.Value.a * 1.5f)), false);
                g.sprite = Theme.Soft;
                g.type = Image.Type.Sliced;
                g.rectTransform.sizeDelta = new Vector2(w + 48, h + 48);
                g.gameObject.AddComponent<Pulse>();
            }
            if (c.HasKeyword("Indestructible"))
            {
                var o = Ui.Panel(cell, "Indestructible", new Color(0.95f, 0.78f, 0.3f, 0.95f), false);
                Ui.Round(o);
                o.rectTransform.sizeDelta = new Vector2(w + 6, h + 6);
            }
            if (c.HasKeyword("Menace"))
            {
                var m = Ui.Panel(cell, "Menace", new Color(0.9f, 0.12f, 0.12f, 0.85f), false);
                m.sprite = Theme.Soft;
                m.type = Image.Type.Sliced;
                m.rectTransform.sizeDelta = new Vector2(w + 40, h * 0.45f);
                m.rectTransform.anchoredPosition = new Vector2(0, -h * 0.45f);
                m.gameObject.AddComponent<Pulse>();
            }
            if (c.HasKeyword("Haste"))
                for (int i = 0; i < 3; i++)
                {
                    var streak = Ui.Panel(cell, "Haste", new Color(1, 1, 1, 0.35f - 0.08f * i), false);
                    streak.rectTransform.sizeDelta = new Vector2(16 + 6 * i, 2);
                    streak.rectTransform.anchoredPosition = new Vector2(-w / 2 - 12 - 4 * i, (i - 1) * h * 0.22f);
                }
        }

        /// <summary>Combat role as light on the table under the card: red-orange attacking, blue blocking.</summary>
        static void CombatGlow(Transform cell, string note, float w, float h)
        {
            if (note == null) return;
            var color = Tokens.Of(note == "BLOCKING" ? UiState.Blocking : UiState.Attacking).Glow;
            var g = Ui.Panel(cell, "Combat Glow", color, false);
            g.sprite = Theme.Soft;
            g.type = Image.Type.Sliced;
            g.rectTransform.sizeDelta = new Vector2(w + 34, h + 34);
            g.gameObject.AddComponent<Pulse>();
        }

        static string CombatIcon(string note)
        {
            switch (note)
            {
                case "ATTACKING": return Icons.Game(Icons.Sword);
                case "BLOCKING": return Icons.Game(Icons.Shield);
                case "BLOCKED": return Icons.Game(Icons.CrossedSwords);
                default: return note;
            }
        }

        public static Color HighlightColor(CardHighlight h)
        {
            switch (h)
            {
                case CardHighlight.Playable: return Tokens.Main(UiState.Playable);
                case CardHighlight.AutoTap: return Tokens.Main(UiState.AutoTap);
                case CardHighlight.Selectable: return Tokens.Main(UiState.LegalTarget);
                case CardHighlight.Chosen: return Tokens.Main(UiState.Selected);
                default: return Color.clear;
            }
        }

        static string HighlightBadge(CardHighlight h)
        {
            switch (h)
            {
                case CardHighlight.AutoTap: return Icons.Mana(Icons.Tap);
                case CardHighlight.Chosen: return Icons.Game(Icons.Target);
                case CardHighlight.Selectable:
                case CardHighlight.Playable: return SelectableIcon; // e.g. a sword while declaring attackers
                default: return null;
            }
        }

        public static Color FrameColor(CardState c)
        {
            if (c.faceDown) return Theme.CardColorless;
            string cost = c.manaCost ?? "";
            var colors = "WUBRG".Where(ch => cost.Contains(ch)).ToList();
            if (colors.Count == 0)
                return c.IsLand ? Theme.CardLand : Theme.CardColorless;
            if (colors.Count > 1) return Theme.CardGold;
            switch (colors[0])
            {
                case 'W': return Theme.CardWhite;
                case 'U': return Theme.CardBlue;
                case 'B': return Theme.CardBlack;
                case 'R': return Theme.CardRed;
                default: return Theme.CardGreen;
            }
        }

        static string ShortType(string typeLine)
        {
            if (string.IsNullOrEmpty(typeLine)) return "";
            int dash = typeLine.IndexOf(" - ", StringComparison.Ordinal);
            return dash > 0 ? typeLine.Substring(0, dash) : typeLine;
        }

        /// <summary>What clicking a highlighted card means right now (sword = attack, shield = block); null = no medallion.</summary>
        public static string SelectableIcon;

        /// <summary>Forge's label and colour per counter name (from the glossary message).</summary>
        public static Dictionary<string, CounterInfo> CounterStyles = new Dictionary<string, CounterInfo>();

        /// <summary>A power or toughness value, green when above the printed one, red when below.</summary>
        static string Changed(int? now, int? printed)
        {
            if (!now.HasValue) return "?";
            if (!printed.HasValue || now == printed) return now.Value.ToString();
            return (now > printed ? "<color=#6EE7A0>" : "<color=#F87171>") + now.Value + "</color>";
        }

        /// <summary>
        /// The upright layer: counters as circles off the top-right corner (×N when more than one), keyword icons off
        /// the left edge, summoning sickness under them, P/T on a plate over the printed box. Each explains itself on hover.
        /// </summary>
        void Badges(Transform cell, CardState card, float w, float h, float scale)
        {
            badges = Ui.Rect(cell, "Badges");
            cardSize = new Vector2(w, h);
            FitBadges();
            float d = Mathf.Max(20, 26 * scale);

            int i = 0;
            if (card.counters != null)
                foreach (var kv in card.counters)
                {
                    CounterStyles.TryGetValue(kv.Key, out var style);
                    var color = style != null ? Theme.Hex(style.color) : Color.white;
                    var fill = new Color(color.r * 0.45f, color.g * 0.45f, color.b * 0.45f, 0.96f);
                    var circle = Circle(badges, new Vector2(1, 1), new Vector2(d * 0.35f, -d * 0.15f - i * (d + 3)), d, fill, color);
                    // The counter's own symbol (Mana font, like MTGO) when there is one; Forge's short label otherwise.
                    string glyph = Icons.CounterGlyph(kv.Key);
                    string label = glyph != null ? Icons.Mana(glyph) : style?.label ?? kv.Key;
                    float size = glyph != null ? d * 0.62f : d * ((style?.label ?? kv.Key).Length <= 2 ? 0.45f : (style?.label ?? kv.Key).Length <= 5 ? 0.3f : 0.24f);
                    var t = Ui.Text(circle, label, size, glyph != null ? color : Color.white, TextAlignmentOptions.Center);
                    Ui.Stretch(t.rectTransform, 1, 0, 1, 0);
                    t.fontStyle = FontStyles.Bold;
                    t.textWrappingMode = TextWrappingModes.NoWrap;
                    t.raycastTarget = false;
                    // The number: always next to a symbol (a loyalty or charge count matters even at 1), only from 2 on a label.
                    if (kv.Value > 1 || glyph != null)
                    {
                        var n = Ui.Round(Ui.Panel(circle, "Amount", new Color(0.036f, 0.042f, 0.039f, 0.95f), false));
                        n.rectTransform.anchorMin = n.rectTransform.anchorMax = new Vector2(1, 0);
                        n.rectTransform.sizeDelta = new Vector2(d * 0.85f, d * 0.5f);
                        n.rectTransform.anchoredPosition = new Vector2(0, d * 0.05f);
                        var nt = Ui.Text(n.transform, (glyph != null ? "" : "×") + kv.Value, d * 0.34f, Color.white, TextAlignmentOptions.Center);
                        Ui.Stretch(nt.rectTransform);
                        nt.fontStyle = FontStyles.Bold;
                        nt.raycastTarget = false;
                    }
                    Tooltip.Attach(circle.GetComponent<Image>(), kv.Value + " " + kv.Key + (kv.Value == 1 ? " counter" : " counters"));
                    i++;
                }

            int j = 0;
            float k = d * 0.85f;
            if (card.keywords != null && !card.faceDown)
                foreach (string kw in card.keywords)
                {
                    if (!Icons.KeywordIcons.TryGetValue(kw, out var glyph)) continue;
                    var circle = Circle(badges, new Vector2(0, 1), new Vector2(-k * 0.3f, -k * 0.6f - j * (k + 3)), k, new Color(0.055f, 0.063f, 0.059f, 0.92f), new Color(1, 1, 1, 0.35f));
                    var t = Ui.Text(circle, Icons.Game(glyph), k * 0.55f, Color.white, TextAlignmentOptions.Center);
                    Ui.Stretch(t.rectTransform);
                    t.raycastTarget = false;
                    var rem = card.reminders?.Find(r => r.title.StartsWith(kw, StringComparison.OrdinalIgnoreCase));
                    Tooltip.Attach(circle.GetComponent<Image>(), "<b>" + (rem?.title ?? kw) + "</b>" + (rem != null ? "\n<color=#D6CEBF>" + rem.text + "</color>" : ""));
                    j++;
                }
            if (card.summoningSick && card.IsCreature && !card.faceDown)
            {
                var haze = Ui.Panel(badges, "Sick Haze", new Color(0.25f, 0.4f, 0.75f, 0.28f), false);
                Ui.Round(haze);
                Ui.Stretch(haze.rectTransform);
                haze.transform.SetAsFirstSibling();
                haze.gameObject.AddComponent<Pulse>();
                var zs = Ui.Rect(badges, "Sleep");
                zs.anchorMin = zs.anchorMax = new Vector2(0.75f, 0.85f);
                zs.sizeDelta = Vector2.zero;
                zs.gameObject.AddComponent<SleepZ>().Size = Mathf.Max(20, 28 * scale);
                var circle = Circle(badges, new Vector2(0, 1), new Vector2(-k * 0.3f, -k * 0.6f - j * (k + 3)), k, new Color(0.055f, 0.063f, 0.059f, 0.92f), new Color(1, 1, 1, 0.35f));
                var t = Ui.Text(circle, Icons.Game(Icons.Hourglass, "#D6CEBF"), k * 0.5f, Color.white, TextAlignmentOptions.Center);
                Ui.Stretch(t.rectTransform);
                t.raycastTarget = false;
                Tooltip.Attach(circle.GetComponent<Image>(), "<b>Summoning sick</b>\n<color=#D6CEBF>It can't attack or use abilities with {T} in the cost until its controller's next turn.</color>");
            }

            if (card.IsCreature && !card.faceDown)
            {
                // Over the printed P/T box: the real power/toughness, green where raised and red where lowered from the
                // printed values (Arena colours them too). Damage marked this turn shows as the toughness it has left, in
                // red (the user's choice: the box itself tells how close it is to dying).
                var plate = Ui.Round(Ui.Panel(badges, "PT", new Color(0.04f, 0.04f, 0.05f, 0.94f), false));
                ptPlate = plate.rectTransform;
                plate.rectTransform.anchorMin = plate.rectTransform.anchorMax = plate.rectTransform.pivot = new Vector2(1, 0);
                plate.rectTransform.sizeDelta = new Vector2(w * 0.36f, h * 0.11f);
                plate.rectTransform.anchoredPosition = new Vector2(-w * 0.03f, h * 0.025f);
                var o = plate.gameObject.AddComponent<Outline>();
                o.effectColor = new Color(1, 1, 1, 0.25f);
                string toughness = card.damage > 0 && card.toughness.HasValue
                    ? "<color=#F87171>" + (card.toughness.Value - card.damage) + "</color>"
                    : Changed(card.toughness, card.baseToughness);
                var pt = Ui.Text(plate.transform, Changed(card.power, card.basePower) + "/" + toughness, Mathf.Max(11, h * 0.08f), Color.white, TextAlignmentOptions.Center);
                Ui.Stretch(pt.rectTransform);
                pt.fontStyle = FontStyles.Bold;
                pt.textWrappingMode = TextWrappingModes.NoWrap;
                pt.overflowMode = TextOverflowModes.Overflow;
                pt.raycastTarget = false;
                if (card.damage > 0)
                {
                    // Damage marked this turn: the box's edge turns red too; hover it for the numbers.
                    o.effectColor = new Color(0.97f, 0.44f, 0.44f, 0.9f);
                    plate.raycastTarget = true;
                    Tooltip.Attach(plate, "<b>" + card.damage + " damage</b>\n<color=#D6CEBF>" + (card.toughness ?? 0) + " toughness, " +
                        (card.toughness.HasValue ? card.toughness.Value - card.damage : 0) + " left this turn. The damage wears off at the end of the turn.</color>");
                }
            }
        }

        static RectTransform Circle(RectTransform parent, Vector2 corner, Vector2 offset, float d, Color fill, Color ring)
        {
            var c = Ui.Panel(parent, "Badge", fill, false);
            c.sprite = Theme.Circle;
            var rt = c.rectTransform;
            rt.anchorMin = rt.anchorMax = corner;
            rt.sizeDelta = new Vector2(d, d);
            rt.anchoredPosition = offset;
            var o = c.gameObject.AddComponent<Outline>();
            o.effectColor = ring;
            o.effectDistance = new Vector2(1.2f, -1.2f);
            return rt;
        }

        /// <summary>The badge layer covers the card as it is shown now: upright, or turned sideways when tapped.</summary>
        void FitBadges()
        {
            if (badges == null) return;
            float a = Mathf.Abs(shownTapAngle) / 90f;
            badges.sizeDelta = Vector2.Lerp(cardSize, new Vector2(cardSize.y, cardSize.x), a);
            if (GetComponent<HandCard>() != null) return; // the hand moves its card's layers itself
            float shownHeight = Mathf.Lerp(cardSize.y, cardSize.x, a);
            if (combatMedal != null) combatMedal.anchoredPosition = new Vector2(0, shownHeight / 2 + combatMedal.sizeDelta.y * 0.4f);
            if (pickMedal != null) pickMedal.anchoredPosition = new Vector2(0, -shownHeight / 2 + 2);
        }
    }
}
