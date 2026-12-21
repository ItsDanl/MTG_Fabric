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
        RectTransform menuRail;
        bool inMenu;
        bool UseRail => menuRail != null && menuRail.gameObject.activeInHierarchy && !OnlineHelp.IsOpen;

        internal static void SetMenuRail(RectTransform rail)
        {
            if (instance != null) instance.menuRail = rail;
        }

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
            instance.panel = bg.rectTransform;
            instance.label = Ui.Text(bg.transform, "", 13, Theme.Text, TextAlignmentOptions.Center);
            instance.label.raycastTarget = false;
            instance.label.enableAutoSizing = true;
            instance.label.fontSizeMin = 11;
            instance.label.fontSizeMax = 14;
            instance.label.textWrappingMode = TextWrappingModes.NoWrap;
            Ui.Stretch(instance.label.rectTransform);
            go.SetActive(visible);
        }

        void OnEnable() => SetDetails(false);

        void SetDetails(bool expanded)
        {
            stats.Reset(expanded);
            PlaceReadout();
            label.text = expanded ? "Sampling frame times    F3 compact" : "FPS    F3 details";
        }

        void PlaceReadout()
        {
            inMenu = UseRail;
            bool expanded = stats.Detailed;
            // The menu rail has a free foot below Rejoin. Keep the table readout left of the corner controls.
            panel.anchorMin = panel.anchorMax = panel.pivot = inMenu ? Vector2.zero : Vector2.one;
            panel.anchoredPosition = inMenu ? new Vector2(16, 16) : new Vector2(-150, -6);
            panel.sizeDelta = inMenu ? new Vector2(248, expanded ? 86 : 32) : new Vector2(expanded ? 600 : 192, 24);
        }

        void Update()
        {
            if (Input.GetKeyDown(KeyCode.F3) && !Ui.Typing()) SetDetails(!stats.Detailed);
            if (inMenu != UseRail) PlaceReadout();
            if (!stats.Sample(Time.unscaledDeltaTime)) return;

            int fps = stats.Fps;
            string color = fps >= 55 ? "#4CC38A" : fps >= 30 ? "#6FDCA8" : "#E5484D";
            string basic = $"<color={color}>{fps}</color> fps  {stats.WorstMs:0} ms max";
            if (!stats.Detailed)
            {
                label.text = basic + "    F3 details";
                return;
            }

            // Managed heap estimate only, not process/GPU/Forge memory. Never request a collection.
            long managedMiB = System.GC.GetTotalMemory(false) / (1024 * 1024);
            string gap = inMenu ? "\n" : "    ";
            label.text = $"{basic}{gap}p95 {stats.P95Ms:0.0}  p99 {stats.P99Ms:0.0} ms ({stats.Count} frames){gap}Managed {managedMiB} MiB    F3 compact";
        }
    }
}
