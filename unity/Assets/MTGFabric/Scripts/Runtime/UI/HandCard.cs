using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace MTGFabric.UI
{
    /// <summary>
    /// Arena-style hand card: fanned, lifts and grows on hover, drag up out of the hand to play it,
    /// drag sideways to reorder. Only reports intentions; Forge's next state redraws the hand.
    /// </summary>
    public sealed class HandCard : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler,
        IBeginDragHandler, IDragHandler, IEndDragHandler
    {
        const float HoverLift = 70f, HoverScale = 1.35f;

        RectTransform[] visuals;   // highlight border + card frame (the cell itself stays where the layout puts it)
        RectTransform handArea;
        Canvas sortCanvas;
        float fanAngle, fanDrop;
        bool dragging;
        Action onPlay;
        Action<int> onReorder;

        public static void Attach(CardWidget widget, RectTransform handArea, int index, int count, Action onPlay, Action<int> onReorder)
        {
            var h = widget.gameObject.AddComponent<HandCard>();
            h.handArea = handArea;
            h.onPlay = onPlay;
            h.onReorder = onReorder;
            h.visuals = new[] { (RectTransform)widget.transform.Find("Highlight"), (RectTransform)widget.transform.Find("Frame") };
            float t = count <= 1 ? 0 : index / (float)(count - 1) * 2 - 1; // -1 (left) .. 1 (right)
            h.fanAngle = -t * Mathf.Min(12f, count * 1.5f);
            h.fanDrop = t * t * Mathf.Min(18f, count * 2f);
            // Own canvas so a lifted card draws above its neighbours without changing the layout order.
            h.sortCanvas = widget.gameObject.AddComponent<Canvas>();
            widget.gameObject.AddComponent<GraphicRaycaster>();
            h.Pose(false);
        }

        void Pose(bool lifted, Vector2? dragOffset = null)
        {
            foreach (var v in visuals)
            {
                if (v == null) continue;
                v.localRotation = Quaternion.Euler(0, 0, lifted ? 0 : fanAngle);
                v.anchoredPosition = dragOffset ?? new Vector2(0, lifted ? HoverLift : -fanDrop);
                v.localScale = Vector3.one * (lifted ? HoverScale : 1f);
            }
            if (sortCanvas != null && sortCanvas.isActiveAndEnabled)
            {
                sortCanvas.overrideSorting = lifted; // only a lifted card draws above the rest
                sortCanvas.sortingOrder = 30;
            }
        }

        public void OnPointerEnter(PointerEventData e) { if (!dragging) Pose(true); }
        public void OnPointerExit(PointerEventData e) { if (!dragging) Pose(false); }

        public void OnBeginDrag(PointerEventData e) => dragging = true;

        public void OnDrag(PointerEventData e)
        {
            RectTransformUtility.ScreenPointToLocalPointInRectangle((RectTransform)transform, e.position, e.pressEventCamera, out var local);
            Pose(true, local);
        }

        public void OnEndDrag(PointerEventData e)
        {
            dragging = false;
            Pose(false);
            if (!RectTransformUtility.RectangleContainsScreenPoint(handArea, e.position, e.pressEventCamera))
            {
                onPlay();
                return;
            }
            // New position = number of other hand cards whose centre is left of the pointer.
            int index = 0;
            foreach (Transform sibling in transform.parent)
            {
                if (sibling == transform || !sibling.gameObject.activeSelf) continue;
                var screen = RectTransformUtility.WorldToScreenPoint(e.pressEventCamera, sibling.position);
                if (screen.x < e.position.x) index++;
            }
            if (index != transform.GetSiblingIndex()) onReorder(index);
        }
    }
}
