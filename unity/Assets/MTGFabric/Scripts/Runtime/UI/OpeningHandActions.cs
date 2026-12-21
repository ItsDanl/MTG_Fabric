using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace MTGFabric.UI
{
    /// <summary>Paint and layout for the opening-hand choice only; Forge still owns the actions.</summary>
    internal static class OpeningHandActions
    {
        internal const float Width = 304f, Height = 80f, Gap = 18f;
        internal const float TitleSize = 28f, CaptionSize = 22f;
        internal const float QueuedHintTop = .15f;

        // Do not relabel put-back, play/draw, an unfamiliar action, or an inactive Keep.
        internal static bool IsLivePair(string ok, bool okEnabled, string cancel, bool cancelEnabled)
            => okEnabled && ok == "Keep" && (!cancelEnabled || cancel == "Mulligan");

        internal static string Title(bool keep) => keep ? "Keep hand" : "Mulligan";
        internal static string DisplayTitle(bool keep, bool queued) => queued
            ? (keep ? "Undo keep" : "Undo mulligan") : Title(keep);
        internal static string Caption(bool keep, bool queued) => queued
            ? (keep ? "Keep queued" : "Redraw queued")
            : keep ? "Play this hand" : "Draw a new hand";

        internal static void WaitingHint(Transform decision, bool queued)
        {
            var hint = Ui.Text(decision, queued ? "Your choice is queued until it's your turn."
                : "You can choose now. Your choice is sent when it's your turn.",
                queued ? 25 : 21, queued ? Theme.Hex("#DFE8F0") : Theme.TextDim, TextAlignmentOptions.Center);
            Ui.Anchor(hint.rectTransform, .1f, queued ? .108f : .09f, .9f, queued ? QueuedHintTop : .14f);
        }

        internal static RectTransform Row(Transform parent)
        {
            var row = Ui.Rect(parent, "Choices");
            Ui.Anchor(row, .04f, .19f, .96f, .19f);
            row.sizeDelta = new Vector2(row.sizeDelta.x, Height);
            row.anchoredPosition = Vector2.zero;
            var layout = Ui.HRow(row, Gap, 0, TextAnchor.MiddleCenter);
            layout.childForceExpandHeight = false;
            return row;
        }

        // Uses the original Button, click target, navigation, ordering, and callback. Only the face changes.
        internal static void Dress(Button button, bool keep, bool waiting, bool queued)
        {
            bool gold = queued || (keep && !waiting);
            var plate = button.GetComponent<Image>();
            plate.color = gold ? Theme.Hex("#D8B976") : Theme.Hex("#293A4B");
            CommanderUiMaterial.Apply(plate);
            var rule = Ui.Panel(plate.transform, "Inset edge", gold ? Theme.GoldDeep : Theme.Hex("#73899A"), false);
            var r = rule.rectTransform;
            r.anchorMin = new Vector2(0, 1); r.anchorMax = Vector2.one;
            r.offsetMin = new Vector2(14, -5); r.offsetMax = new Vector2(-14, -3);

            var title = plate.transform.Find("Label").GetComponent<TextMeshProUGUI>();
            title.text = DisplayTitle(keep, queued);
            title.fontSize = TitleSize;
            title.fontStyle = FontStyles.Bold;
            title.color = gold ? Theme.OnGold : Theme.Text;
            title.textWrappingMode = TextWrappingModes.NoWrap;
            Ui.Anchor(title.rectTransform, .025f, .435f, .975f, .93f);

            var caption = Ui.Text(plate.transform, Caption(keep, queued), CaptionSize,
                gold ? Theme.Hex("#322713") : Theme.Hex("#CFD8DF"), TextAlignmentOptions.Center, "Meaning");
            caption.raycastTarget = false;
            caption.textWrappingMode = TextWrappingModes.NoWrap;
            Ui.Anchor(caption.rectTransform, .025f, .07f, .975f, .42f);

            Ui.Size(button, Width, Height, 0, 0);
        }
    }
}
