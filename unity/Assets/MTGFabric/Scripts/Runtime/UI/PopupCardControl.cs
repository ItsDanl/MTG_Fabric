using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace MTGFabric.UI
{
    // Only installed on cards whose current popup already has an actionable left click.
    // Selectable supplies focus; it does not implement IPointerClick, so pointer actions stay single-fired.
    internal sealed class PopupCardControl : Selectable, ISubmitHandler
    {
        CardWidget face;

        internal static void Bind(CardWidget widget)
        {
            if (widget == null) return;
            var choice = Ui.GetOrAdd<PopupCardControl>(widget.gameObject);
            choice.face = widget;
            choice.transition = Transition.None;
        }

        public void OnSubmit(BaseEventData e)
        {
            if (!isActiveAndEnabled || !IsInteractable() || face == null || HandCard.Held) return;
            face.OnPointerClick(new PointerEventData(EventSystem.current) { button = PointerEventData.InputButton.Left });
        }
    }
}
