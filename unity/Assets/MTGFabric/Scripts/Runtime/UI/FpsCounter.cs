using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace MTGFabric.UI
{
    /// <summary>
    /// Settings › Display › Show frames per second. F3 expands the compact readout for this session only.
    /// The overlay never takes pointer input and its whole canvas sleeps when the preference is off.
    /// </summary>
    public sealed class FpsCounter : MonoBehaviour
    {
        static FpsCounter instance;
        readonly FrameStatistics stats = new FrameStatistics();
        TextMeshProUGUI label;
        RectTransform panel;

        public static bool Visible
        {
            set { if (instance != null) instance.gameObject.SetActive(value); }
        }

        public static void Create(Transform parent, bool visible)
        {
            var go = new GameObject("FPS", typeof(RectTransform));
            go.SetActive(false); // initialize the readout before OnEnable
            go.transform.SetParent(parent, false);
            var canvas = go.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 32000;
            go.AddComponent<CanvasScaler>();
            go.AddComponent<AspectScaler>();
            instance = go.AddComponent<FpsCounter>();
            var bg = Ui.Round(Ui.Panel(go.transform, "Readout", new Color(0, 0, 0, 0.55f), false));
            var rt = instance.panel = bg.rectTransform;
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(1, 1);
            rt.anchoredPosition = new Vector2(-150, -6); // left of the corner buttons and the opponent's library
            instance.label = Ui.Text(bg.transform, "", 13, Theme.Text, TextAlignmentOptions.Center);
            instance.label.raycastTarget = false;
            instance.label.textWrappingMode = TextWrappingModes.NoWrap;
            Ui.Stretch(instance.label.rectTransform);
            go.SetActive(visible);
        }

        void OnEnable() => SetDetails(false);

        void SetDetails(bool expanded)
        {
            stats.Reset(expanded);
            panel.sizeDelta = new Vector2(expanded ? 540 : 180, 24);
            label.text = expanded ? "Sampling frame times    F3 compact" : "FPS    F3 details";
        }

        void Update()
        {
            if (Input.GetKeyDown(KeyCode.F3) && !Ui.Typing()) SetDetails(!stats.Detailed);
            if (!stats.Sample(Time.unscaledDeltaTime)) return;

            int fps = stats.Fps;
            string color = fps >= 55 ? "#4CC38A" : fps >= 30 ? "#E8B85A" : "#E5484D";
            string basic = $"<color={color}>{fps}</color> fps  {stats.WorstMs:0} ms max";
            if (!stats.Detailed)
            {
                label.text = basic + "    F3 details";
                return;
            }

            // Managed heap estimate only, not process/GPU/Forge memory. Never request a collection.
            long managedMiB = System.GC.GetTotalMemory(false) / (1024 * 1024);
            label.text = $"{basic}    p95 {stats.P95Ms:0.0}  p99 {stats.P99Ms:0.0} ms ({stats.Count} frames)    Managed {managedMiB} MiB    F3 compact";
        }
    }
}
