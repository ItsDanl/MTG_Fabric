using System;
using MTGFabric.Cards;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace MTGFabric.UI
{
    /// <summary>Shared deck-list field and secondary action. The clipboard getter runs only on a button activation.</summary>
    public static class DeckPasteControl
    {
        public static TMP_InputField Build(RectTransform box, string placeholder, out TextMeshProUGUI status,
                                          Func<string> readClipboard = null)
        {
            var row = Ui.Rect(box, "Deck list header");
            Ui.Size(row, -1, 52, -1, 0);
            Ui.HRow(row, 16, 0, TextAnchor.MiddleLeft);
            var paste = Flat.Quiet(row, DeckPasteDraft.ButtonLabel(null), null, "Paste from Clipboard");
            paste.GetComponentInChildren<TextMeshProUGUI>().fontSize = 22;
            Ui.Size(paste, 260, -1, 0);
            var feedback = Ui.Text(row, "", 20, Flat.Dim, TextAlignmentOptions.MidlineLeft, "Deck import feedback");
            Ui.Size(feedback, 0, -1, 1, 0);
            var input = MenuScreen.Input(box, placeholder, true);
            input.gameObject.name = "Deck list input";
            input.richText = false;
            input.textComponent.richText = false;
            input.onFocusSelectAll = false;
            // A field's carved picture is made for one line; a whole page of text lies in a plain dark well.
            var well = input.GetComponent<Image>();
            well.sprite = null;
            well.color = DeckParts.Well;
            DeckParts.Frame((RectTransform)input.transform, 1, Theme.Hex("#59635E"), "Rim");
            Ui.Stretch(input.textViewport, 20, 14, 20, 14);
            input.textComponent.fontSize = 22;
            if (input.placeholder is TextMeshProUGUI prompt)
            {
                prompt.fontSize = 22;
            }
            Ui.Size(input.GetComponent<RectTransform>(), -1, -1, -1, 1);
            status = feedback;
            var draft = new DeckPasteDraft(readClipboard ?? (() => GUIUtility.systemCopyBuffer));
            input.onValueChanged.AddListener(text =>
            {
                string label = DeckPasteDraft.ButtonLabel(text);
                Ui.SetLabel(paste, label == DeckPasteDraft.ButtonLabel(null) ? label : "Paste more cards");
                feedback.text = "";
            });
            paste.onClick.AddListener(() =>
            {
                if (draft.TryPaste(input.text, out string next, out string message))
                {
                    input.text = next;
                    input.Select();
                    input.ActivateInputField();
                    input.stringPosition = next.Length;
                    input.selectionStringFocusPosition = next.Length;
                }
                feedback.text = message;
            });
            return input;
        }
    }
}
