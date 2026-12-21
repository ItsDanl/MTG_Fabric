using UnityEngine;
using UnityEngine.UI;

namespace MTGFabric.UI
{
    // Keep authored type and touch targets readable as the canvas shrinks, without moving the scrim.
    internal sealed class DeckPopupFrame : MonoBehaviour
    {
        Vector2 requested;
        bool fill;
        Canvas canvas;
        RectTransform rect, host;
        Vector2 priorView; float priorScale = -1;

        internal static Vector3 Compute(Vector2 viewport, float canvasScale, Vector2 size, bool fill)
        {
            float w = Mathf.Max(1, viewport.x), h = Mathf.Max(1, viewport.y);
            float insetX = Mathf.Min(24, w * .035f), insetY = Mathf.Min(20, h * .035f);
            float usableW = w - 2 * insetX, usableH = h - 2 * insetY;
            float scale = Mathf.Clamp(.80f / Mathf.Max(.01f, canvasScale), 1f, 2.25f);
            // Allow all three actions to fit; don't enlarge a short dialog beyond its usable height.
            scale = Mathf.Min(scale, Mathf.Max(.1f, usableW / (fill ? 760f : Mathf.Min(size.x, 640f))),
                Mathf.Max(.1f, usableH / (fill ? 600f : Mathf.Min(size.y, 540f))));
            float width = fill ? Mathf.Min(usableW, w * size.x) / scale : Mathf.Min(size.x, usableW / scale);
            float height = fill ? Mathf.Min(usableH, h * size.y) / scale : Mathf.Min(size.y, usableH / scale);
            return new Vector3(width, height, scale);
        }

        internal static void Fit(RectTransform panel, Vector2 size, bool fill = false)
        {
            var self = panel.gameObject.AddComponent<DeckPopupFrame>();
            self.rect = panel;
            self.host = panel.parent as RectTransform;
            self.canvas = panel.GetComponentInParent<Canvas>()?.rootCanvas;
            self.requested = size;
            self.fill = fill;
            panel.anchorMin = panel.anchorMax = panel.pivot = new Vector2(.5f,.5f);
            panel.anchoredPosition = Vector2.zero;
            self.Apply();
        }
        void LateUpdate() => Apply();
        void Apply()
        {
            if (host == null || rect == null || !canvas || host.rect.width < 1 || host.rect.height < 1) return;
            var view = host.rect.size;
            float canvasScale = canvas.scaleFactor;
            if (view == priorView && Mathf.Approximately(canvasScale, priorScale)) return;
            priorView = view; priorScale = canvasScale;
            var fit = Compute(view, canvasScale, requested, fill);
            var target = new Vector2(fit.x,fit.y);
            if ((rect.sizeDelta-target).sqrMagnitude > .01f) rect.sizeDelta = target;
            if (!Mathf.Approximately(rect.localScale.x,fit.z)) rect.localScale = new Vector3(fit.z,fit.z,1);
        }

        internal static void PointerOnly(Button button)
        {
            if (button != null) button.navigation = new Navigation { mode = Navigation.Mode.None };
        }

        internal static void IndicateOverflow(ScrollRect scroll)
        {
            if (scroll == null || scroll.content == null || !scroll.vertical) return;
            var layout = scroll.content.GetComponent<VerticalLayoutGroup>();
            if (layout != null) layout.padding.right += 24;
            // Match a scrollbar's visual language without stealing scroll, click or focus from the title.
            var rail = Ui.Rect(scroll.viewport, "Title scroll cue");
            rail.anchorMin = new Vector2(1,0); rail.anchorMax = Vector2.one;
            rail.offsetMin = new Vector2(-18,2); rail.offsetMax = new Vector2(-2,-2);
            var track = Ui.Panel(rail, "Reading position", new Color(.73f,.69f,.56f,.32f), false).rectTransform;
            track.anchorMin = new Vector2(.5f,0); track.anchorMax = new Vector2(.5f,1);
            track.offsetMin = new Vector2(-2,12); track.offsetMax = new Vector2(2,-12);
            var self = scroll.gameObject.AddComponent<DeckReadingProgress>();
            self.Scroll = scroll;
            self.Rail = rail.gameObject;
            self.Thumb = Ui.Panel(track, "Visible text", Theme.Gold, false).rectTransform;
            self.MoreAbove = ReadingChevron(rail, true);
            self.MoreBelow = ReadingChevron(rail, false);
            rail.gameObject.SetActive(false);
        }

        static GameObject ReadingChevron(RectTransform rail, bool up)
        {
            var row = Ui.Rect(rail, up ? "More title above" : "More title below");
            row.anchorMin = row.anchorMax = new Vector2(.5f, up ? 1 : 0);
            row.sizeDelta = new Vector2(14,10);
            row.anchoredPosition = new Vector2(0, up ? -5 : 5);
            for (int i = 0; i < 2; i++)
            {
                int side = i == 0 ? -1 : 1;
                var stroke = Ui.Panel(row, "Chevron stroke", Theme.Gold, false).rectTransform;
                stroke.anchorMin = stroke.anchorMax = new Vector2(.5f,.5f);
                stroke.sizeDelta = new Vector2(7,2);
                stroke.anchoredPosition = new Vector2(2.5f*side,0);
                stroke.localRotation = Quaternion.Euler(0,0,(up ? -32 : 32)*side);
            }
            return row.gameObject;
        }
    }

    internal sealed class DeckReadingProgress : MonoBehaviour
    {
        internal ScrollRect Scroll; internal GameObject Rail; internal RectTransform Thumb;
        internal GameObject MoreAbove, MoreBelow;
        void LateUpdate()
        {
            if (Scroll == null || Rail == null || Thumb == null) return;
            float content = Scroll.content.rect.height, view = Scroll.viewport.rect.height;
            bool overflow = view > 0 && content > view + 1;
            if (Rail.activeSelf != overflow) Rail.SetActive(overflow);
            if (!overflow) return;
            float length = Mathf.Clamp(view / content,.12f,1);
            float normalized = Mathf.Clamp01(Scroll.verticalNormalizedPosition);
            // Hide an arrow at its endpoint. A one-unit tolerance avoids flicker close to the bounds.
            SetCue(MoreAbove, (1-normalized) * (content-view) > 1);
            SetCue(MoreBelow, normalized * (content-view) > 1);
            float pos = normalized * (1-length);
            if (Mathf.Approximately(Thumb.anchorMin.y,pos) && Mathf.Approximately(Thumb.anchorMax.y,pos+length)) return;
            Thumb.anchorMin = new Vector2(0,pos); Thumb.anchorMax = new Vector2(1,pos+length);
            Thumb.offsetMin = Thumb.offsetMax = Vector2.zero;
        }

        static void SetCue(GameObject cue, bool active)
        {
            if (cue != null && cue.activeSelf != active) cue.SetActive(active);
        }
    }
}
