using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace MTGFabric.UI
{
    /// <summary>
    /// The two flourishes beside a title (see <see cref="Ui.Flourishes"/>): placed just outside the text's width, the
    /// right one mirrored. Re-placed when the text changes; hidden when the title's box has no room for them.
    /// </summary>
    public sealed class TitleFlourish : MonoBehaviour
    {
        TextMeshProUGUI title;
        RectTransform left, right;
        float length, gap;
        string placedFor;
        float placedWidth = -1;

        public void Setup(TextMeshProUGUI text, float len, float space, Color color)
        {
            title = text;
            length = len;
            gap = space;
            if (left == null) left = Piece("Flourish L", color, false);
            if (right == null) right = Piece("Flourish R", color, true);
            placedFor = null;
        }

        RectTransform Piece(string name, Color color, bool mirrored)
        {
            var img = Ui.Panel(transform, name, color, false);
            img.sprite = Theme.Flourish;
            img.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
            var rt = img.rectTransform;
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(1, 0.5f); // the knot end touches the text; mirrored, the same pivot extends right
            if (mirrored) rt.localScale = new Vector3(-1, 1, 1);
            return rt;
        }

        void LateUpdate()
        {
            if (title == null || left == null) return;
            float boxWidth = title.rectTransform.rect.width;
            if (placedFor == title.text && Mathf.Approximately(placedWidth, boxWidth)) return;
            placedFor = title.text;
            placedWidth = boxWidth;
            float textWidth = Mathf.Min(boxWidth, title.GetPreferredValues(title.text, boxWidth, 0).x);
            float h = Mathf.Clamp(title.fontSize * 0.7f, 10, 40); // the art is 36 px high: much more would blur it
            var sprite = Theme.Flourish;
            float aspect = sprite.rect.width / sprite.rect.height;
            // Exactly the picture's shape (no stretching, no empty space between the knot and the text).
            float len = Mathf.Min(length, h * aspect, (boxWidth - textWidth) / 2 - gap);
            h = len / aspect;
            bool room = len >= 36 && !string.IsNullOrEmpty(title.text);
            left.gameObject.SetActive(room);
            right.gameObject.SetActive(room);
            if (!room) return;
            const float y = 0; // anchored at the title's centre
            left.sizeDelta = right.sizeDelta = new Vector2(len, h);
            left.anchoredPosition = new Vector2(-textWidth / 2 - gap, y);
            right.anchoredPosition = new Vector2(textWidth / 2 + gap, y);
        }
    }
}
