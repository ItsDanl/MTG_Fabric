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

        void Start()
        {
            sort = gameObject.AddComponent<Canvas>();
            gameObject.AddComponent<GraphicRaycaster>();
        }

        public void OnPointerEnter(PointerEventData e) => hovered = true;
        public void OnPointerExit(PointerEventData e) => hovered = false;

        void Update()
        {
            var widget = GetComponent<CardWidget>();
            float h = ((RectTransform)transform).rect.height;
            var target = new Vector2(0, hovered ? h * 0.12f : Lowered ? -h * 0.18f : 0);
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
