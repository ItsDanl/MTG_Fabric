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

        public static void Attach(CardWidget widget, Arrows arrows, Action<GameObject> onDrop)
        {
            var d = widget.GetComponent<BattlefieldDrag>() ?? widget.gameObject.AddComponent<BattlefieldDrag>();
            d.arrows = arrows;
            d.onDrop = onDrop;
        }

        public static void Detach(CardWidget widget)
        {
            var d = widget.GetComponent<BattlefieldDrag>();
            if (d != null) DestroyImmediate(d);
        }

        public void OnBeginDrag(PointerEventData e) { }

        public void OnDrag(PointerEventData e) => arrows.DrawDrag((RectTransform)transform, e.position, e.pressEventCamera);

        public void OnEndDrag(PointerEventData e)
        {
            arrows.ClearDrag();
            if (e.pointerCurrentRaycast.gameObject != null) onDrop(e.pointerCurrentRaycast.gameObject);
        }
    }
}
