using UnityEngine;
using UnityEngine.UI;

namespace MTGFabric.UI
{
    /// <summary>
    /// Keeps the UI's 1920×1080 design readable on any screen shape. Screens wider than 16:9 (ultrawide) scale by
    /// height, so the extra width becomes room on the table; narrower screens scale by width, so nothing is cut off
    /// at the sides. Checked every frame (cheap) so resizing the window works too.
    /// </summary>
    [RequireComponent(typeof(CanvasScaler))]
    public sealed class AspectScaler : MonoBehaviour
    {
        CanvasScaler scaler;

        void Awake()
        {
            scaler = GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            Update();
        }

        void Update()
        {
            if (Screen.height <= 0) return;
            float aspect = (float)Screen.width / Screen.height;
            float match = aspect >= 16f / 9f - 0.01f ? 1f : 0f;
            if (!Mathf.Approximately(scaler.matchWidthOrHeight, match)) scaler.matchWidthOrHeight = match;
        }
    }
}
