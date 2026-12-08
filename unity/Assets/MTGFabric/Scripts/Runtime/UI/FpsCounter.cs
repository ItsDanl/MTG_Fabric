using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace MTGFabric.UI
{
    /// <summary>
    /// Settings › Display › Show frames per second: a small readout near the top right corner, above everything
    /// (its own canvas), averaged over half a second, with the slowest frame of that time in milliseconds.
    /// </summary>
    public sealed class FpsCounter : MonoBehaviour
    {
        static FpsCounter instance;
        TextMeshProUGUI label;
        GameObject panel;
        int frames;
        float elapsed, worst;

        public static bool Visible
        {
            set { if (instance != null) instance.panel.SetActive(value); }
        }

        public static void Create(Transform parent, bool visible)
        {
            var go = new GameObject("FPS", typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var canvas = go.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 32000;
            var scaler = go.AddComponent<CanvasScaler>();
            go.AddComponent<AspectScaler>();
            instance = go.AddComponent<FpsCounter>();
            var bg = Ui.Round(Ui.Panel(go.transform, "Readout", new Color(0, 0, 0, 0.55f), false));
            var rt = bg.rectTransform;
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(1, 1);
            rt.sizeDelta = new Vector2(124, 24);
            rt.anchoredPosition = new Vector2(-150, -6); // left of the corner buttons and the opponent's library
            instance.label = Ui.Text(bg.transform, "", 13, Theme.Text, TextAlignmentOptions.Center);
            instance.label.raycastTarget = false;
            Ui.Stretch(instance.label.rectTransform);
            instance.panel = bg.gameObject;
            instance.panel.SetActive(visible);
        }

        void Update()
        {
            float dt = Time.unscaledDeltaTime;
            frames++;
            elapsed += dt;
            worst = Mathf.Max(worst, dt);
            if (elapsed < 0.5f) return;
            if (panel.activeSelf)
            {
                int fps = Mathf.RoundToInt(frames / elapsed);
                string color = fps >= 55 ? "#4CC38A" : fps >= 30 ? "#E8B85A" : "#E5484D";
                label.text = $"<color={color}>{fps}</color> fps  <color=#8A93A6>{worst * 1000f:0} ms</color>";
            }
            frames = 0;
            elapsed = 0;
            worst = 0;
        }
    }
}
