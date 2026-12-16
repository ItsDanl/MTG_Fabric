using System;
using UnityEngine;
using UnityEngine.EventSystems;

namespace MTGFabric.UI
{
    /// <summary>
    /// Drag one of your creatures onto an attacker (to block it) or onto a player (to attack them), Arena-style.
    /// Reports the drop target; TableScreen turns it into Forge's own click sequence.
    /// </summary>
    public sealed class BattlefieldDrag : MonoBehaviour, IBeginDragHandler, IDragHandler, IEndDragHandler
    {
        Arrows arrows;
        Action<GameObject> onDrop;
        Func<bool> start;
        Action finish;
        bool dragging;

        public static void Attach(CardWidget widget, Arrows arrows, Action<GameObject> onDrop, Func<bool> start, Action finish)
        {
            var d = Ui.GetOrAdd<BattlefieldDrag>(widget.gameObject);
            d.arrows = arrows;
            d.onDrop = onDrop;
            d.start = start;
            d.finish = finish;
        }

        public static void Detach(CardWidget widget)
        {
            var d = widget.GetComponent<BattlefieldDrag>();
            if (d != null) DestroyImmediate(d);
        }

        public void OnBeginDrag(PointerEventData e)
        {
            dragging = e.button == PointerEventData.InputButton.Left && start();
            if (dragging) e.eligibleForClick = false;
        }

        public void OnDrag(PointerEventData e)
        {
            if (dragging) arrows.DrawDrag((RectTransform)transform, e.position, e.pressEventCamera);
        }

        void OnDisable()
        {
            if (!dragging) return;
            dragging = false;
            arrows.ClearDrag();
            finish();
        }

        public void OnEndDrag(PointerEventData e)
        {
            if (!dragging) return;
            try { if (e.pointerCurrentRaycast.gameObject != null) onDrop(e.pointerCurrentRaycast.gameObject); }
            finally { OnDisable(); }
        }
    }
}
