using MTGFabric.Cards;
using MTGFabric.Protocol;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace MTGFabric.UI
{
    /// <summary>
    /// Arena-style card preview: after a short hover, a large image of the card appears beside it (on the side with
    /// more room), with what is true right now underneath (playable, combat, counters...). Hidden when the pointer
    /// leaves the card. Purely visual: it never blocks clicks.
    /// </summary>
    public sealed class HoverPreview : MonoBehaviour
    {
        const float Delay = 0.25f, Scale = 2.9f;
        RectTransform panel;
        RawImage image;
        TextMeshProUGUI info;
        RectTransform anchor;
        float showAt = -1;
        int cardId = int.MinValue;

        public static HoverPreview Create(RectTransform layer)
        {
            var root = Ui.Rect(layer, "Hover Preview");
            var hp = root.gameObject.AddComponent<HoverPreview>();
            hp.panel = root;
            root.sizeDelta = new Vector2(CardWidget.BaseWidth * Scale, CardWidget.BaseHeight * Scale + 90);
            root.pivot = new Vector2(0, 0.5f);
            var group = root.gameObject.AddComponent<CanvasGroup>();
            group.blocksRaycasts = false;
            group.interactable = false;
            hp.image = Ui.Rect(root, "Image").gameObject.AddComponent<RawImage>();
            hp.image.rectTransform.anchorMin = new Vector2(0, 1);
            hp.image.rectTransform.anchorMax = new Vector2(1, 1);
            hp.image.rectTransform.pivot = new Vector2(0.5f, 1);
            hp.image.rectTransform.sizeDelta = new Vector2(0, CardWidget.BaseHeight * Scale);
            var infoBg = Ui.Panel(root, "Info", new Color(0.04f, 0.05f, 0.07f, 0.92f), false);
            infoBg.rectTransform.anchorMin = Vector2.zero;
            infoBg.rectTransform.anchorMax = new Vector2(1, 0);
            infoBg.rectTransform.pivot = new Vector2(0.5f, 0);
            infoBg.rectTransform.sizeDelta = new Vector2(0, 84);
            hp.info = Ui.Text(infoBg.transform, "", 15, Theme.Text);
            Ui.Stretch(hp.info.rectTransform, 10, 6, 10, 6);
            root.gameObject.SetActive(false);
            return hp;
        }

        Vector2 pointerAtShow;
        bool atPointer;

        /// <summary>Preview for something that is not a card widget (a stack row, a dialog option): beside the pointer.</summary>
        public void ShowAtPointer(CardState card, string liveInfo)
        {
            atPointer = true;
            pointerAtShow = Input.mousePosition;
            Show(card, (RectTransform)panel.parent, liveInfo);
            atPointer = true;
        }

        /// <summary>Shows the card next to <paramref name="near"/> after a short delay.</summary>
        public void Show(CardState card, RectTransform near, string liveInfo)
        {
            if (card == null || near == null || card.faceDown) { Hide(); return; }
            atPointer = false;
            anchor = near;
            info.text = liveInfo;
            info.transform.parent.gameObject.SetActive(!string.IsNullOrEmpty(liveInfo));
            if (cardId != card.id)
            {
                cardId = card.id;
                image.enabled = false;
                CardImages.Instance.Get(card.name, card.setCode, tex => { if (cardId == card.id) { image.texture = tex; image.enabled = true; } });
                showAt = Time.unscaledTime + Delay;
            }
        }

        public void Hide()
        {
            cardId = int.MinValue;
            showAt = -1;
            panel.gameObject.SetActive(false);
        }

        void Update()
        {
            if (showAt < 0 || Time.unscaledTime < showAt || anchor == null || !anchor.gameObject.activeInHierarchy) return;
            if (!panel.gameObject.activeSelf) { panel.gameObject.SetActive(true); panel.SetAsLastSibling(); }
            // Beside the card, on the side with more room, kept inside the screen.
            var layer = (RectTransform)panel.parent;
            Vector2 card;
            float half;
            if (atPointer)
            {
                // Hide once the pointer has clearly moved away from what it was over.
                if (((Vector2)Input.mousePosition - pointerAtShow).sqrMagnitude > 140 * 140) { Hide(); return; }
                RectTransformUtility.ScreenPointToLocalPointInRectangle(layer, Input.mousePosition, null, out card);
                half = 30;
            }
            else
            {
                card = layer.InverseTransformPoint(anchor.TransformPoint(anchor.rect.center));
                half = anchor.rect.width * anchor.lossyScale.x / layer.lossyScale.x / 2 + 12;
            }
            bool right = card.x < layer.rect.center.x;
            panel.pivot = new Vector2(right ? 0 : 1, 0.5f);
            panel.anchorMin = panel.anchorMax = new Vector2(0.5f, 0.5f); // layer is centre-pivoted: local = anchored
            float y = Mathf.Clamp(card.y, layer.rect.yMin + panel.rect.height / 2, layer.rect.yMax - panel.rect.height / 2);
            panel.anchoredPosition = new Vector2(card.x + (right ? half : -half), y);
        }
    }
}
