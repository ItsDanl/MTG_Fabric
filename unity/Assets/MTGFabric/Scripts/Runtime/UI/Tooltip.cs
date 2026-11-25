using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace MTGFabric.UI
{
    /// <summary>
    /// Hover text for a small element (a counter, a keyword icon): a dark box above the pointer, drawn over
    /// everything. Clicks pass through to whatever is underneath (the card).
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
                box.pivot = new Vector2(0.5f, 0);
                label = Ui.Text(box, "", 16, Theme.Text, TextAlignmentOptions.TopLeft);
                Ui.Stretch(label.rectTransform, 12, 8, 12, 8);
                label.raycastTarget = false;
            }
            shownFor = this;
            label.text = Text;
            float width = Mathf.Min(340, label.GetPreferredValues(Text, 340, 0).x + 2);
            float height = label.GetPreferredValues(Text, width, 0).y;
            box.sizeDelta = new Vector2(width + 24, height + 16);
            var layer = (RectTransform)box.parent;
            RectTransformUtility.ScreenPointToLocalPointInRectangle(layer, e.position, null, out var at);
            float halfW = box.sizeDelta.x / 2;
            at.x = Mathf.Clamp(at.x, layer.rect.xMin + halfW + 8, layer.rect.xMax - halfW - 8);
            at.y = Mathf.Min(at.y + 18, layer.rect.yMax - box.sizeDelta.y - 8);
            box.anchorMin = box.anchorMax = new Vector2(0.5f, 0.5f);
            box.anchoredPosition = at;
            box.gameObject.SetActive(true);
            box.SetAsLastSibling();
        }

        public void OnPointerExit(PointerEventData e) => Hide(this);

        void OnDisable() => Hide(this);

        static void Hide(Tooltip from)
        {
            if (box != null && shownFor == from) box.gameObject.SetActive(false);
        }
    }
}
