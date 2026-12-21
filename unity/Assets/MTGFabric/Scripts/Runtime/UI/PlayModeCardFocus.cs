using UnityEngine;
using UnityEngine.EventSystems;

namespace MTGFabric.UI
{
    public sealed class PlayModeCardFocus : MonoBehaviour, ISelectHandler, IDeselectHandler
    {
        internal MenuTrim Frame;
        public void OnSelect(BaseEventData _) { if (Frame != null) Frame.enabled = true; }
        public void OnDeselect(BaseEventData _) { if (Frame != null) Frame.enabled = false; }
        void OnDisable() { if (Frame != null) Frame.enabled = false; }
    }
}
