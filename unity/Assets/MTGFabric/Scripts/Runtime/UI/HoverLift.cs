using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace MTGFabric.UI
{
    /// <summary>
    /// A card in a row of overlapping cards (e.g. the opening hand): rises and draws above its neighbours while the
    /// pointer is on it. <see cref="Lowered"/> sinks it instead (a card picked to go to the bottom of the library).
    /// </summary>
    [RequireComponent(typeof(CardWidget))]
    public sealed class HoverLift : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
    {
        public bool Lowered;
        bool hovered;
        Canvas sort;
        /// <summary>The one lifted card (overlapping rows: entering a neighbour drops this one).</summary>
        static HoverLift current;
        const float LiftShare = 0.12f;

        void Start()
        {
            sort = gameObject.AddComponent<Canvas>();
            gameObject.AddComponent<GraphicRaycaster>();
        }

        public void OnPointerEnter(PointerEventData e) { hovered = true; current = this; }

        // The card rises out from under a pointer near its bottom edge; dropping then would bring it back under the
        // pointer and it would bob up and down. It stays up while the pointer is still over its own spot.
        public void OnPointerExit(PointerEventData e)
        {
            if (current == this && OverSpot(e.position)) return;
            Drop();
        }

        void Drop()
        {
            hovered = false;
            if (current == this) current = null;
        }

        void OnDisable() => Drop();

        CardWidget cached;

        /// <summary>Over where the card sits unlifted (or the lifted part above it). Screen-space canvas: world = pixels.</summary>
        bool OverSpot(Vector2 screen)
        {
            var rt = (RectTransform)transform;
            if (cached == null) cached = GetComponent<CardWidget>();
            var visible = CardHoverFit.VisibleWindow(rt);
            var home = CardHoverFit.FaceBounds(rt, cached.CardHeight);
            if (!visible.Contains(screen) || !home.Overlaps(visible)) return false;
            return home.Contains(screen) || (cached.Turn != null &&
                CardHoverFit.FaceBounds(cached.Turn, cached.CardHeight).Contains(screen));
        }

        void Update() => Step(Input.mousePosition, 1f - Mathf.Exp(-18f * Anim.Dt));

        void Step(Vector2 pointer, float t)
        {
            if (hovered && (current != this || !OverSpot(pointer))) Drop();
            if (cached == null) cached = GetComponent<CardWidget>();
            var widget = cached;
            float h = ((RectTransform)transform).rect.height;
            var target = new Vector2(0, hovered ? h * LiftShare : Lowered ? -h * 0.18f : 0);
            Vector2 next = Vector2.Lerp(widget.Lift, target, t);
            bool fits = true;
            if (hovered)
            {
                var rt = (RectTransform)transform;
                var visible = CardHoverFit.VisibleWindow(rt);
                var face = CardHoverFit.FaceBounds(rt, widget.CardHeight);
                // Clip only the presentation to the scroll window; never move the slot or its scroll content.
                next = rt.InverseTransformVector(CardHoverFit.Nudge(visible, face, rt.TransformVector(next)));
                fits = face.width <= visible.width && face.height <= visible.height;
            }
            widget.Lift = next;
            if (sort != null && sort.isActiveAndEnabled)
            {
                sort.overrideSorting = hovered && fits;
                sort.sortingOrder = Stage.ViewCardLayer;
            }
        }
    }
}
