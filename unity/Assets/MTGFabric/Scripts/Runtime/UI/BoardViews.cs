using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace MTGFabric.UI
{
    public enum BoardView { Focus, Table, Windows }

    /// <summary>Table view: drag empty space to pan, mouse wheel to zoom (around the pointer), Fit to see everyone.</summary>
    public sealed class PanZoom : MonoBehaviour, IDragHandler, IScrollHandler
    {
        public RectTransform Content;
        const float MinZoom = 0.4f, MaxZoom = 2.5f;

        public void OnDrag(PointerEventData e) => Content.anchoredPosition += e.delta / Content.lossyScale.x * Content.localScale.x;

        public void OnScroll(PointerEventData e)
        {
            float old = Content.localScale.x;
            float zoom = Mathf.Clamp(old * (1 + e.scrollDelta.y * 0.1f), MinZoom, MaxZoom);
            // Keep the point under the pointer still while zooming.
            RectTransformUtility.ScreenPointToLocalPointInRectangle(Content, e.position, e.pressEventCamera, out var before);
            Content.localScale = Vector3.one * zoom;
            Content.anchoredPosition -= before * (zoom - old);
        }

        public void Fit()
        {
            Content.localScale = Vector3.one;
            Content.anchoredPosition = Vector2.zero;
        }
    }

    /// <summary>
    /// Windows view: an opponent's board as a window. Drag it to move, drag the corner to resize,
    /// minimize to its title bar, maximize to fill the table.
    /// </summary>
    public sealed class FloatingWindow : MonoBehaviour, IBeginDragHandler, IDragHandler
    {
        RectTransform rt, body;
        Vector2 restoreSize, restorePos;
        bool minimized, maximized;
        const float TitleHeight = 40;

        public static FloatingWindow Make(RectTransform window, RectTransform body)
        {
            var w = window.GetComponent<FloatingWindow>() ?? window.gameObject.AddComponent<FloatingWindow>();
            w.rt = window;
            w.body = body;
            if (window.Find("Window Controls") == null) w.BuildChrome();
            return w;
        }

        void BuildChrome()
        {
            var controls = Ui.Rect(rt, "Window Controls");
            controls.anchorMin = controls.anchorMax = new Vector2(1, 1);
            controls.pivot = new Vector2(1, 1);
            controls.sizeDelta = new Vector2(64, 30);
            controls.anchoredPosition = new Vector2(-4, -4);
            Ui.HRow(controls, 4, 0, TextAnchor.MiddleRight);
            Ui.Size(Ui.Button(controls, "_", ToggleMinimize, 16, "Minimize"), 28);
            Ui.Size(Ui.Button(controls, "[ ]", ToggleMaximize, 13, "Maximize"), 28);

            var grip = Ui.Panel(rt, "Resize", new Color(1, 1, 1, 0.15f));
            grip.rectTransform.anchorMin = grip.rectTransform.anchorMax = grip.rectTransform.pivot = new Vector2(1, 0);
            grip.rectTransform.sizeDelta = new Vector2(18, 18);
            grip.gameObject.AddComponent<ResizeGrip>().Window = rt;
        }

        /// <summary>Removes the window chrome when the board goes back into a normal view.</summary>
        public static void Unmake(RectTransform window)
        {
            var w = window.GetComponent<FloatingWindow>();
            if (w == null) return;
            if (w.minimized) w.ToggleMinimize();
            foreach (string n in new[] { "Window Controls", "Resize" })
            {
                var t = window.Find(n);
                if (t != null) DestroyImmediate(t.gameObject);
            }
            DestroyImmediate(w);
        }

        public void Place(Rect r)
        {
            rt.anchorMin = rt.anchorMax = new Vector2(0, 1);
            rt.pivot = new Vector2(0, 1);
            rt.anchoredPosition = r.position;
            rt.sizeDelta = r.size;
            maximized = false;
        }

        public void OnBeginDrag(PointerEventData e) => rt.SetAsLastSibling();
        public void OnDrag(PointerEventData e) => rt.anchoredPosition += e.delta / rt.lossyScale.x;

        void ToggleMinimize()
        {
            minimized = !minimized;
            if (body != null) body.gameObject.SetActive(!minimized);
            if (minimized) { restoreSize = rt.sizeDelta; rt.sizeDelta = new Vector2(rt.sizeDelta.x, TitleHeight); }
            else rt.sizeDelta = restoreSize;
        }

        void ToggleMaximize()
        {
            var parent = (RectTransform)rt.parent;
            if (!maximized) { restoreSize = rt.sizeDelta; restorePos = rt.anchoredPosition; Place(new Rect(0, 0, parent.rect.width, parent.rect.height)); maximized = true; }
            else { Place(new Rect(restorePos, restoreSize)); }
            rt.SetAsLastSibling();
        }
    }

    public sealed class ResizeGrip : MonoBehaviour, IDragHandler
    {
        public RectTransform Window;

        public void OnDrag(PointerEventData e)
        {
            var size = Window.sizeDelta + new Vector2(e.delta.x, -e.delta.y) / Window.lossyScale.x;
            Window.sizeDelta = new Vector2(Mathf.Max(260, size.x), Mathf.Max(160, size.y));
        }
    }
}
