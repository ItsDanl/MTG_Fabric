using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace MTGFabric.UI
{
    /// <summary>
    /// Arena-style hand card: fanned; lifts and grows on hover; drag it up out of the hand to play it; drag it
    /// sideways and the other cards slide apart to show where it will go. Every movement eases toward its target.
    /// Only reports intentions; Forge's next state redraws the hand.
    /// </summary>
    public sealed class HandCard : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler,
        IPointerDownHandler, IPointerUpHandler, IBeginDragHandler, IDragHandler, IEndDragHandler
    {
        /// <summary>
        /// A hand card is pressed or being dragged: the hover preview stays hidden so it never covers the hand
        /// while you move a card (it comes back on the next hover).
        /// </summary>
        public static bool Held { get; private set; }

        /// <summary>How far a hovered hand card rises and how much it grows (the preview sits above it).</summary>
        public const float HoverLift = 40f, HoverScale = 1.4f; // 40: the hand now sits fully on screen, so a small rise is enough
        const float Ease = 18f;
        const float MaxFanDrop = 12f;
        /// <summary>How far above the hand a card must be dropped to count as "play it".</summary>
        const float PlayDistance = 60f;

        CardWidget widget;         // its Motion layer holds the visuals (the cell stays where the layout puts it)
        RectTransform handArea;
        Canvas sortCanvas;
        float fanAngle, restY, shiftX;
        bool hovered;
        Vector2? dragPos;
        Action onPlay;
        Action<int> onReorder;

        public static void Attach(CardWidget widget, RectTransform handArea, int index, int count,
            Action onPlay, Action<int> onReorder, bool playable = false, bool fitFan = false)
        {
            var h = widget.GetComponent<HandCard>();
            bool fresh = h == null;
            if (fresh) h = widget.gameObject.AddComponent<HandCard>();
            h.handArea = handArea;
            h.onPlay = onPlay;
            h.onReorder = onReorder;
            h.widget = widget;
            (h.fanAngle, h.restY) = RestPose(index, count, playable, fitFan);
            if (!fresh) return;
            // Own canvas so a lifted card draws above its neighbours without changing the layout order.
            h.sortCanvas = widget.gameObject.AddComponent<Canvas>();
            widget.gameObject.AddComponent<GraphicRaycaster>();
        }

        // Equal angle steps, parabolic dip. Change only the visuals, never the hit cells or drag thresholds.
        static (float angle, float y) RestPose(int index, int count, bool playable, bool fitFan)
        {
            float k = index - (count - 1) / 2f;
            float kMax = Mathf.Max(1, (count - 1) / 2f);
            // The three-card arc is the last one whose rotated outer corners clear the bottom.
            // Keep that span in Commander Focus; leave room for the playable lift below the local board.
            if (fitFan)
            {
                float t = k / kMax;
                return (-4f * t, (playable ? 9f : 0) - 3.2f * t * t);
            }

            float step = Mathf.Min(4f, 28f / Mathf.Max(1, count));
            float drop = (k / kMax) * (k / kMax) * Mathf.Min(MaxFanDrop, kMax * kMax * step * 0.8f);
            return (-k * step, (playable ? 16f : 0) - drop);
        }

        /// <summary>The card left the hand: remove the hand behaviour and put the visuals back to neutral.</summary>
        public static void Detach(CardWidget widget)
        {
            var h = widget.GetComponent<HandCard>();
            if (h == null) return;
            DestroyImmediate(widget.GetComponent<GraphicRaycaster>());
            DestroyImmediate(h.sortCanvas);
            DestroyImmediate(h);
            foreach (RectTransform v in widget.Motion) { v.anchoredPosition = Vector2.zero; v.localScale = Vector3.one; }
        }

        bool Lifted => hovered || dragPos != null || PlayHeld;

        // ------------------------------------------------------------------
        //  Played: the card stays where you let go of it until Forge answers
        // ------------------------------------------------------------------

        /// <summary>Counts Forge's answers (the table calls <see cref="Answered"/> on every update from Forge).</summary>
        static int answers;
        public static void Answered() => answers++;
        int answersAtPlay = -1;
        float holdUntil;
        bool heldDrag;

        /// <summary>
        /// Played and waiting for Forge: it stays where it was dropped (or lifted, when clicked) instead of sliding
        /// back into the hand and then flying out again. Ends at Forge's next answer, or after a second.
        /// </summary>
        public bool PlayHeld => answersAtPlay == answers && Anim.Now < holdUntil;

        public void HoldForPlay()
        {
            answersAtPlay = answers;
            holdUntil = Anim.Now + 1f;
        }

        /// <summary>Not sent after all (the table refused it): back into the hand.</summary>
        public void ReleasePlay() => holdUntil = 0;

        void Update()
        {
            if (heldDrag && !PlayHeld) { heldDrag = false; dragPos = null; } // Forge answered: back to normal
            Apply(1f - Mathf.Exp(-Ease * Anim.Dt));
        }

        /// <summary>Moves the visuals a fraction of the way to where they should be (1 = snap).</summary>
        void Apply(float t)
        {
            Vector2 pos = dragPos ?? new Vector2(shiftX, Lifted ? HoverLift : restY);
            var rot = Quaternion.Euler(0, 0, Lifted ? 0 : fanAngle);
            var scale = Vector3.one * (Lifted ? HoverScale : 1f);
            foreach (RectTransform v in widget.Motion)
            {
                if (!v.gameObject.activeSelf) continue;
                v.anchoredPosition = dragPos != null ? pos : Vector2.Lerp(v.anchoredPosition, pos, t);
                v.localRotation = Quaternion.Slerp(v.localRotation, rot, t);
                v.localScale = Vector3.Lerp(v.localScale, scale, t);
            }
            // The outer fan can rotate past the bottom and a lifted pose can run over an edge.
            // Correct only the painted layers at their actual, eased angle/scale: the input slot, layout,
            // motion anchor, held card and original drag/reorder/drop path stay exactly where they were.
            if (!Held && dragPos == null && !PlayHeld && !widget.Flying && widget.Turn != null)
            {
                var face = CardHoverFit.FaceBounds(widget.Turn, widget.CardHeight);
                var window = new Rect(2, 2, Screen.width - 4, Screen.height - 4);
                if (!CardHoverFit.ContainsFace(window, face))
                {
                    var delta = (Vector2)widget.Motion.InverseTransformVector(CardHoverFit.Nudge(window, face, Vector2.zero));
                    for (int i = 0; i < widget.Motion.childCount; i++)
                    {
                        var child = (RectTransform)widget.Motion.GetChild(i);
                        if (child.gameObject.activeSelf) child.anchoredPosition += delta;
                    }
                }
            }
            if (sortCanvas != null && sortCanvas.isActiveAndEnabled)
            {
                sortCanvas.overrideSorting = Lifted; // only a lifted card draws above the rest
                sortCanvas.sortingOrder = 30;
            }
        }

        public void OnPointerDown(PointerEventData e) => Held = true;
        public void OnPointerUp(PointerEventData e) => Held = false;
        void OnDisable() => Held = false; // never stuck "held" if the card leaves the hand mid-press

        public void OnPointerEnter(PointerEventData e) => hovered = true;
        public void OnPointerExit(PointerEventData e) => hovered = false;

        public void OnBeginDrag(PointerEventData e) => OnDrag(e);

        public void OnDrag(PointerEventData e)
        {
            RectTransformUtility.ScreenPointToLocalPointInRectangle((RectTransform)transform, e.position, e.pressEventCamera, out var local);
            dragPos = local;
            // Open a gap where the card would land; no gap while it hovers over the battlefield (= play).
            int target = InHand(e) ? TargetIndex(e) : -1;
            float slot = SlotWidth(e.pressEventCamera);
            int origin = transform.GetSiblingIndex();
            foreach (Transform sibling in transform.parent)
            {
                var other = sibling.GetComponent<HandCard>();
                if (other == null || other == this) continue;
                int s = sibling.GetSiblingIndex();
                other.shiftX = target < 0 ? 0
                    : (s > origin && s <= target) ? -slot
                    : (s < origin && s >= target) ? slot : 0;
            }
        }

        public void OnEndDrag(PointerEventData e)
        {
            Held = false;
            foreach (Transform sibling in transform.parent)
            {
                var other = sibling.GetComponent<HandCard>();
                if (other != null) other.shiftX = 0;
            }
            if (!InHand(e))
            {
                // Stays where it was dropped (dragPos kept) until Forge answers; see PlayHeld.
                HoldForPlay();
                heldDrag = true;
                onPlay();
                return;
            }
            dragPos = null;
            int index = TargetIndex(e);
            if (index != transform.GetSiblingIndex()) onReorder(index);
        }

        /// <summary>Inside the hand area, or not yet clearly above it.</summary>
        bool InHand(PointerEventData e)
        {
            RectTransformUtility.ScreenPointToLocalPointInRectangle(handArea, e.position, e.pressEventCamera, out var local);
            return local.y < handArea.rect.yMax + PlayDistance;
        }

        /// <summary>Final position = number of other hand cards whose centre is left of the pointer.</summary>
        int TargetIndex(PointerEventData e)
        {
            int index = 0;
            foreach (Transform sibling in transform.parent)
            {
                if (sibling == transform || !sibling.gameObject.activeSelf || sibling.GetComponent<HandCard>() == null) continue;
                var screen = RectTransformUtility.WorldToScreenPoint(e.pressEventCamera, sibling.position);
                if (screen.x < e.position.x) index++;
            }
            return index;
        }

        /// <summary>Distance between neighbouring hand slots, in this card's local units.</summary>
        float SlotWidth(Camera cam)
        {
            var parent = transform.parent;
            if (parent.childCount < 2) return 0;
            Vector3 a = parent.GetChild(0).localPosition, b = parent.GetChild(1).localPosition;
            return Mathf.Abs(b.x - a.x);
        }
    }
}
