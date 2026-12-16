using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace MTGFabric.UI
{
    /// <summary>The Standard save name has bounded clipboard editing; ordinary menu inputs keep their behavior.</summary>
    sealed class StandardDeckNameInput : TMP_InputField
    {
        internal static StandardDeckNameInput Create(Transform parent)
        {
            var box = Ui.Round(Ui.Panel(parent, "Standard deck name", Theme.Panel));
            box.gameObject.SetActive(false);
            var viewport = Ui.Stretch(Ui.Rect(box.transform, "Text area"), 10, 4, 10, 4);
            viewport.gameObject.AddComponent<RectMask2D>();

            TextMeshProUGUI Label(string text, Color color)
            {
                var label = Ui.Text(viewport, text, 16, color, TextAlignmentOptions.MidlineLeft);
                label.richText = label.parseCtrlCharacters = false;
                label.textWrappingMode = TextWrappingModes.NoWrap;
                label.overflowMode = TextOverflowModes.Overflow;
                Ui.Stretch(label.rectTransform);
                return label;
            }
            var hint = Label("New deck name (without .txt)", Theme.TextDim);
            hint.fontStyle = FontStyles.Italic;

            var input = box.gameObject.AddComponent<StandardDeckNameInput>();
            input.targetGraphic = box;
            input.textViewport = viewport;
            input.textComponent = Label("", Theme.Text);
            input.placeholder = hint;
            input.richText = false;
            input.fontAsset = input.textComponent.font;
            input.lineType = LineType.SingleLine;
            input.characterLimit = StandardDeckPaste.MaxName;
            input.caretColor = Theme.Gold;
            input.customCaretColor = true;
            input.selectionColor = new Color(Theme.Gold.r, Theme.Gold.g, Theme.Gold.b, 0.35f);
            box.gameObject.SetActive(true);
            return input;
        }

        protected override void Append(string input)
        {
            // TMP's keyboard paste calls the virtual string overload. Never route it into the
            // ordinary per-character loop, even if the clipboard contains a very long deck list.
            if (readOnly || !StandardDeckPaste.TryPasteName(text, selectionStringAnchorPosition, selectionStringFocusPosition,
                input, out string candidate, out int cursor)) return;
            text = candidate;
            selectionStringAnchorPosition = selectionStringFocusPosition = cursor;
        }
    }
}
