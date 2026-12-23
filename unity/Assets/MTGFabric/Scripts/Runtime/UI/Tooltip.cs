using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace MTGFabric.UI
{
    /// <summary>
    /// Hover text for a small element (a counter, a keyword icon, a menu label): a dark box that follows the
    /// pointer, below and to the right of it like a system tooltip, drawn over everything. Clicks pass through.
    /// </summary>
    public sealed class Tooltip : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
    {
        public string Text;

        TMP_Text clippedLabel;
        System.Func<bool> clippedLabelCurrent;
        static RectTransform box;
        static TextMeshProUGUI label;
        static Tooltip shownFor;

        public static void Attach(Graphic g, string text)
        {
            g.raycastTarget = true;
            var tip = Ui.GetOrAdd<Tooltip>(g.gameObject);
            tip.Text = text;
            tip.clippedLabel = null;
            tip.clippedLabelCurrent = null;
        }

        // Shares the existing pointer tooltip without adding a hit area. Read only the text
        // already bound to this row, once TMP knows whether it was actually truncated.
        internal static void AttachClippedLabel(Graphic g, TMP_Text source, System.Func<bool> isCurrent)
        {
            var tip = Ui.GetOrAdd<Tooltip>(g.gameObject);
            tip.clippedLabel = source;
            tip.clippedLabelCurrent = isCurrent;
        }

        static string ClippedText(string text, bool clipped, bool current) => clipped && current ? text : null;

        string CurrentText()
        {
            if (clippedLabelCurrent == null) return Text;
            if (clippedLabel == null || !clippedLabel.isActiveAndEnabled) return null;
            bool clipped = clippedLabel.isTextTruncated;
            bool current = clipped && clippedLabelCurrent();
            return ClippedText(current ? clippedLabel.text : null, clipped, current);
        }

        public void OnPointerEnter(PointerEventData e)
        {
            string text = CurrentText();
            if (string.IsNullOrEmpty(text)) return;
            var canvas = GetComponentInParent<Canvas>()?.rootCanvas;
            if (canvas == null) return;
            if (box == null)
            {
                var panel = Ui.Round(Ui.Panel(canvas.transform, "Tooltip", new Color(0.036f, 0.042f, 0.039f, 0.96f), false));
                box = panel.rectTransform;
                var c = box.gameObject.AddComponent<Canvas>();
                c.overrideSorting = true;
                c.sortingOrder = 200;
                var outline = box.gameObject.AddComponent<Outline>();
                outline.effectColor = new Color(Theme.Gold.r, Theme.Gold.g, Theme.Gold.b, 0.5f);
                box.pivot = new Vector2(0, 1);
                label = Ui.Text(box, "", 16, Theme.Text, TextAlignmentOptions.TopLeft);
                Ui.Stretch(label.rectTransform, 12, 8, 12, 8);
                label.raycastTarget = false;
            }
            shownFor = this;
            label.text = text;
            // Never thinner than a screen pixel, or parts of the line vanish in a small window.
            box.GetComponent<Outline>().effectDistance = Vector2.one * Mathf.Max(1, 1.2f / canvas.scaleFactor);
            float width = Mathf.Min(340, label.GetPreferredValues(text, 340, 0).x + 2);
            float height = label.GetPreferredValues(text, width, 0).y;
            box.sizeDelta = new Vector2(width + 24, height + 16);
            box.anchorMin = box.anchorMax = new Vector2(0.5f, 0.5f);
            Follow(e.position);
            box.gameObject.SetActive(true);
            box.SetAsLastSibling();
        }

        void Update()
        {
            if (shownFor != this || box == null || !box.gameObject.activeSelf) return;
            if (clippedLabelCurrent != null && CurrentText() != label.text) { Hide(this); return; }
            Follow(Input.mousePosition);
        }

        /// <summary>Puts the box just below-right of the pointer (clear of the cursor), flipped at the screen edges.</summary>
        static void Follow(Vector2 screen)
        {
            var layer = (RectTransform)box.parent;
            RectTransformUtility.ScreenPointToLocalPointInRectangle(layer, screen, null, out var at);
            var size = box.sizeDelta;
            var r = layer.rect;
            float x = at.x + 16, y = at.y - 26; // past the cursor arrow
            if (x + size.x > r.xMax - 8) x = at.x - 12 - size.x;
            if (y - size.y < r.yMin + 8) y = at.y + 12 + size.y;
            box.anchoredPosition = new Vector2(Mathf.Max(r.xMin + 8, x), Mathf.Min(r.yMax - 8, y));
        }

        public void OnPointerExit(PointerEventData e) => Hide(this);

        void OnDisable() => Hide(this);

        /// <summary>Hides the tooltip whatever it belongs to (a screen redrawn under the pointer).</summary>
        public static void HideAll()
        {
            if (shownFor != null) Hide(shownFor);
            else if (box != null) box.gameObject.SetActive(false);
            shownFor = null;
        }

        static void Hide(Tooltip from)
        {
            if (box == null || shownFor != from) return;
            box.gameObject.SetActive(false);
            if (from.clippedLabelCurrent != null)
            {
                label.text = "";
                shownFor = null;
            }
        }
    }
}
