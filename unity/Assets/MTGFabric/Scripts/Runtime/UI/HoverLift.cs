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

        static readonly Vector3[] corners = new Vector3[4];

        /// <summary>Over where the card sits unlifted (or the lifted part above it). Screen-space canvas: world = pixels.</summary>
        bool OverSpot(Vector2 screen)
        {
            var rt = (RectTransform)transform;
            rt.GetWorldCorners(corners);
            float height = corners[1].y - corners[0].y;
            float halfWidth = height * CardWidget.BaseWidth / CardWidget.BaseHeight / 2; // the cell is square, the card isn't
            float cx = (corners[0].x + corners[2].x) / 2;
            return screen.x >= cx - halfWidth && screen.x <= cx + halfWidth
                && screen.y >= corners[0].y && screen.y <= corners[1].y + height * LiftShare;
        }

        void Update()
        {
            if (hovered && (current != this || !OverSpot(Input.mousePosition))) Drop();
            var widget = GetComponent<CardWidget>();
            float h = ((RectTransform)transform).rect.height;
            var target = new Vector2(0, hovered ? h * LiftShare : Lowered ? -h * 0.18f : 0);
            float t = 1f - Mathf.Exp(-18f * Time.unscaledDeltaTime);
            widget.Lift = Vector2.Lerp(widget.Lift, target, t);
            if (sort != null && sort.isActiveAndEnabled)
            {
                sort.overrideSorting = hovered;
                sort.sortingOrder = Stage.ViewCardLayer;
            }
        }
    }
}
