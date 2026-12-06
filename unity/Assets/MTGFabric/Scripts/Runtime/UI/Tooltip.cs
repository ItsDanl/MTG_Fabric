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

        static RectTransform box;
        static TextMeshProUGUI label;
        static Tooltip shownFor;

        public static void Attach(Graphic g, string text)
        {
            g.raycastTarget = true;
            Ui.GetOrAdd<Tooltip>(g.gameObject).Text = text;
        }

        public void OnPointerEnter(PointerEventData e)
        {
            if (string.IsNullOrEmpty(Text)) return;
            var canvas = GetComponentInParent<Canvas>()?.rootCanvas;
            if (canvas == null) return;
            if (box == null)
            {
                var panel = Ui.Round(Ui.Panel(canvas.transform, "Tooltip", new Color(0.03f, 0.04f, 0.06f, 0.96f), false));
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
            label.text = Text;
            float width = Mathf.Min(340, label.GetPreferredValues(Text, 340, 0).x + 2);
            float height = label.GetPreferredValues(Text, width, 0).y;
            box.sizeDelta = new Vector2(width + 24, height + 16);
            box.anchorMin = box.anchorMax = new Vector2(0.5f, 0.5f);
            Follow(e.position);
            box.gameObject.SetActive(true);
            box.SetAsLastSibling();
        }

        void Update()
        {
            if (shownFor == this && box != null && box.gameObject.activeSelf) Follow(Input.mousePosition);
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
            if (box != null) box.gameObject.SetActive(false);
            shownFor = null;
        }

        static void Hide(Tooltip from)
        {
            if (box != null && shownFor == from) box.gameObject.SetActive(false);
        }
    }
}
