using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;

namespace MTGFabric.UI
{
    // Both Forge request and table decision pathways use this exact geometry. The input shield belongs to
    // the caller, preserving the matching policy (requests block the board; live decisions allow the log).
    internal sealed class PopupQuestionSheet : MonoBehaviour
    {
        internal const float Pad = 24, Gap = 12, ArtWidth = 112;
        internal static float WidthFor(float viewWidth) => Mathf.Max(1, Mathf.Min(780, viewWidth - Mathf.Min(48, viewWidth * .08f)));
        internal static bool ShowArt(float width, bool available) => available && width >= 640;
        internal static bool StackAnswers(float areaWidth, int count, float maxNaturalLabel)
            => count > 1 && (areaWidth - Gap * (count - 1)) / count < Mathf.Min(360, maxNaturalLabel + 36);
        internal static float PanelHeight(float screenHeight, float preferred, float footer)
            => Mathf.Min(Mathf.Max(1, screenHeight - 32), Mathf.Max(footer + 92, Mathf.Min(preferred, screenHeight * .72f)));

        RectTransform host, panel, paper, body, art, answers, answerPort, headingPort;
        TextMeshProUGUI[] words;
        ScrollRect bodyScroll, answerScroll;
        RectTransform bodyThumb, answerThumb;
        float priorWidth = -1, priorHeight = -1;
        int priorCount = -1;
        GameObject previousSelection;
        bool answerGeometryChanged;

        internal static RectTransform Create(RectTransform host, string title, string detail, string commander,
            System.Action<RectTransform,float> addArt)
        {
            var face = Ui.Panel(host, "Question", Theme.Panel);
            Surface.Panel(face, Attention.Answer);
            var sheet = face.gameObject.AddComponent<PopupQuestionSheet>();
            sheet.host = host;
            sheet.panel = face.rectTransform;
            sheet.panel.anchorMin = sheet.panel.anchorMax = sheet.panel.pivot = Vector2.one * .5f;
            sheet.paper = Ui.Rect(sheet.panel, "Body");
            Ui.Stretch(sheet.paper);
            var body = Ui.ScrollList(sheet.paper, "Question text", out sheet.bodyScroll);
            sheet.body = body;
            sheet.headingPort = sheet.bodyScroll.viewport;
            var flow = body.GetComponent<VerticalLayoutGroup>();
            flow.padding = new RectOffset(0, 0, 2, 2);
            flow.spacing = 7;
            var kicker = Ui.Text(body, commander == null ? "DECISION" : "COMMANDER", 15, Theme.Gold,
                TextAlignmentOptions.MidlineLeft, "Section");
            kicker.characterSpacing = 7;
            var heading = Ui.Text(body, commander == null ? Icons.Symbols(title) : "Move this card?", commander == null ? 29 : 23,
                Theme.Text, TextAlignmentOptions.MidlineLeft, "Heading");
            heading.fontStyle = FontStyles.Bold;
            TextMeshProUGUI subject = null, explanation = null;
            if (commander != null)
            {
                subject = Ui.Text(body, commander, 30, Theme.Text, TextAlignmentOptions.MidlineLeft, "Commander name");
                subject.fontStyle = FontStyles.Bold;
                subject.richText = false; // full card identity is text, never TMP markup
                subject.parseCtrlCharacters = false;
                subject.transform.SetSiblingIndex(kicker.transform.GetSiblingIndex()+1);
            }
            if (!string.IsNullOrWhiteSpace(detail))
                explanation = Ui.Text(body, Icons.Symbols(detail), 21, Theme.TextDim, TextAlignmentOptions.MidlineLeft, "Explanation");
            sheet.words = new[]{kicker, heading, subject, explanation};
            foreach (var word in sheet.words) if (word != null) word.overflowMode = TextOverflowModes.Overflow;
            if (addArt != null)
            {
                sheet.art = Ui.Rect(sheet.paper, "About");
                sheet.art.anchorMin = sheet.art.anchorMax = sheet.art.pivot = new Vector2(0,1);
                sheet.art.sizeDelta = new Vector2(ArtWidth, ArtWidth * CardWidget.BaseHeight / CardWidget.BaseWidth);
                addArt(sheet.art, ArtWidth / CardWidget.BaseWidth);
            }
            // Extremely verbose responses scroll independently; long rules can never displace an action.
            var actions = Ui.ScrollList(sheet.panel, "Answer area", out var scroll);
            sheet.answerPort = scroll.viewport;
            sheet.answerScroll = scroll;
            sheet.bodyThumb = Thumb(sheet.panel,"Text scroll position");
            sheet.answerThumb = Thumb(sheet.panel,"Answer scroll position");
            Object.DestroyImmediate(actions.GetComponent<VerticalLayoutGroup>());
            Object.DestroyImmediate(actions.GetComponent<ContentSizeFitter>());
            actions.name = "Choices";
            sheet.answers = actions;
            sheet.Arrange(true);
            return actions;
        }

        static RectTransform Thumb(RectTransform panel,string name)
        {
            var thumb = Ui.Panel(panel,name,Theme.Hex("#8D9DA8"),false).rectTransform;
            thumb.anchorMin = thumb.anchorMax = thumb.pivot = Vector2.one;
            thumb.gameObject.SetActive(false);
            return thumb;
        }

        void LateUpdate()
        {
            Arrange(false);
            RevealFocusedAnswer();
            Track(bodyScroll,headingPort,bodyThumb);
            Track(answerScroll,answerPort,answerThumb);
        }

        // Do not pick a default, alter navigation, or fight mouse/touch scrolling while focus is unchanged.
        void RevealFocusedAnswer()
        {
            var selected = EventSystem.current?.currentSelectedGameObject;
            bool recheck = answerGeometryChanged || selected != previousSelection;
            previousSelection = selected;
            answerGeometryChanged = false;
            if (!recheck || selected == null || selected.transform.parent != answers ||
                !selected.TryGetComponent<Selectable>(out var control) || !control.IsInteractable()) return;
            float range = answers.rect.height - answerPort.rect.height;
            if (range <= 1) return;

            var rt = (RectTransform)selected.transform;
            float bottom = answerPort.InverseTransformPoint(rt.TransformPoint(new Vector3(0, rt.rect.yMin, 0))).y;
            float top = answerPort.InverseTransformPoint(rt.TransformPoint(new Vector3(0, rt.rect.yMax, 0))).y;
            float move = RevealOffset(answerPort.rect.yMin, answerPort.rect.yMax, bottom, top);
            if (Mathf.Abs(move) < .5f) return;
            answerScroll.StopMovement();
            answerScroll.verticalNormalizedPosition = Mathf.Clamp01(answerScroll.verticalNormalizedPosition - move / range);
        }

        internal static float RevealOffset(float visibleBottom, float visibleTop, float choiceBottom, float choiceTop)
        {
            if (choiceTop - choiceBottom > visibleTop - visibleBottom || choiceTop > visibleTop)
                return visibleTop - choiceTop; // a tall answer starts with its first line
            return Mathf.Max(0, visibleBottom - choiceBottom);
        }

        void Track(ScrollRect scroll, RectTransform port, RectTransform thumb)
        {
            if (scroll == null || port == null || thumb == null) return;
            float visible = port.rect.height, all = scroll.content.rect.height;
            bool needed = visible > 0 && all > visible+1;
            if (thumb.gameObject.activeSelf != needed) thumb.gameObject.SetActive(needed);
            if (!needed) return;
            float h = Mathf.Min(visible,Mathf.Max(14,visible*visible/all));
            // Port tops are in the same centered panel coordinates even for different anchor sets.
            var world = port.TransformPoint(new Vector3(0,port.rect.yMax,0));
            float localTop = panel.InverseTransformPoint(world).y - panel.rect.yMax;
            thumb.sizeDelta = new Vector2(3,h);
            thumb.anchoredPosition = new Vector2(-10,localTop - (1-Mathf.Clamp01(scroll.verticalNormalizedPosition))*(visible-h));
        }
        internal void Arrange(bool force)
        {
            if (host == null || answers == null) return;
            float sw = host.rect.width, sh = host.rect.height;
            if (sw <= 0 || sh <= 0) return;
            int n = answers.childCount;
            if (!force && priorWidth == sw && priorHeight == sh && priorCount == n) return;
            priorWidth = sw; priorHeight = sh; priorCount = n;
            answerGeometryChanged = true;
            float w = WidthFor(sw), content = Mathf.Max(1, w - Pad * 2);
            bool withArt = ShowArt(w, art != null);
            float left = Pad + (withArt ? ArtWidth + 20 : 0);
            float bodyWidth = Mathf.Max(1, w - left - Pad);
            float bodyHeight = 4; int rows = 0;
            foreach (var text in words)
            {
                if (text == null) continue;
                float h = Mathf.Ceil(text.GetPreferredValues(text.text, bodyWidth, 0).y);
                Ui.Size(text, -1, h, 1, 0);
                bodyHeight += h + (rows++ > 0 ? 7 : 0);
            }
            if (art != null) { art.gameObject.SetActive(withArt); art.anchoredPosition = new Vector2(Pad, -Pad); }
            float widest = 0;
            for (int i=0; i<n; i++)
            {
                var label = answers.GetChild(i).GetComponentInChildren<TextMeshProUGUI>();
                if (label != null) widest = Mathf.Max(widest, label.preferredWidth);
            }
            bool stack = StackAnswers(content, n, widest);
            float cellWidth = stack ? content : Mathf.Max(1, (content - Gap * Mathf.Max(0,n-1)) / Mathf.Max(1,n));
            float total = 0, tallest = 0;
            for (int i=0; i<n; i++)
            {
                var b = (RectTransform)answers.GetChild(i);
                var label = b.GetComponentInChildren<TextMeshProUGUI>();
                float h = Mathf.Max(54, label == null ? 0 : Mathf.Ceil(label.GetPreferredValues(label.text, Mathf.Max(1,cellWidth-32),0).y)+20);
                b.anchorMin = b.anchorMax = b.pivot = new Vector2(0,1);
                b.anchoredPosition = new Vector2(stack ? 0 : i*(cellWidth+Gap), stack ? -total : 0);
                b.sizeDelta = new Vector2(cellWidth,h);
                if (stack) total += h + (i+1 < n ? Gap : 0);
                tallest = Mathf.Max(tallest,h);
            }
            if (!stack) total = tallest;
            float footer = Mathf.Min(total, Mathf.Max(54, sh * .34f));
            float useful = Mathf.Max(bodyHeight, withArt ? art.sizeDelta.y : 0);
            float height = PanelHeight(sh, Pad*2 + useful + 20 + footer, footer);
            panel.sizeDelta = new Vector2(w,height);
            Ui.Stretch(headingPort, left, Pad + footer + 20, Pad, Pad);
            Ui.Anchor(answerPort,0,0,1,0);
            answerPort.offsetMin = new Vector2(Pad,Pad);
            answerPort.offsetMax = new Vector2(-Pad,Pad+footer);
            answers.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical,total);
        }
    }
}
