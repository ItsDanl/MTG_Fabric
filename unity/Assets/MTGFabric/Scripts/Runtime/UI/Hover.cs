using System;
using UnityEngine;
using UnityEngine.EventSystems;

namespace MTGFabric.UI
{
    /// <summary>
    /// Pointer enter/exit callbacks for any UI element. Unlike Unity's EventTrigger it handles nothing else, so mouse
    /// wheel scrolling and clicks still reach the scroll list or button underneath.
    /// </summary>
    public sealed class Hover : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
    {
        Action enter, exit;
        bool inside;

        public static void Attach(GameObject go, Action onEnter, Action onExit)
        {
            var h = Ui.GetOrAdd<Hover>(go);
            h.enter = onEnter;
            h.exit = onExit;
        }

        public void OnPointerEnter(PointerEventData e) { inside = true; enter?.Invoke(); }
        public void OnPointerExit(PointerEventData e) { inside = false; exit?.Invoke(); }

        void OnDisable()
        {
            if (inside) exit?.Invoke(); // removed or hidden under the pointer: nothing is hovered any more
            inside = false;
        }
    }
}
