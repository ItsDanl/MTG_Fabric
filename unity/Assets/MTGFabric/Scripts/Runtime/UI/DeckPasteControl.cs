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
            Ui.Size(row, -1, 46, -1, 0);
            Ui.HRow(row, 10, 4, TextAnchor.MiddleLeft);
            var heading = Ui.Text(row, "Deck list", 22, Theme.Text, TextAlignmentOptions.MidlineLeft);
            Ui.Size(heading, 108, -1, 0);
            Ui.Size(Ui.Rect(row, "Header space"), 0, -1, 1, 0);
            var paste = Ui.Button(row, DeckPasteDraft.ButtonLabel(null), null, 18, "Paste from Clipboard");
            PopupSurface.Action(paste, false);
            paste.image.color = Theme.Hex("#263746");
            Ui.Size(paste, 228, -1, 0);
            Tooltip.Attach(paste.GetComponent<Image>(), "Paste plain-text card lines. Existing lines stay in the field.");

            var input = MenuScreen.Input(box, placeholder, true);
            input.gameObject.name = "Deck list input";
            input.richText = false;
            input.textComponent.richText = false;
            input.onFocusSelectAll = false;
            // A plain ink well beneath the brass shell: keep TMP's real editable viewport,
            // selection and caret instead of inserting a second text display.
            var ink = input.GetComponent<Image>();
            ink.sprite = null;
            ink.type = Image.Type.Simple;
            ink.color = Theme.Hex("#101A24");
            Ui.Stretch(input.textViewport, 20, 14, 20, 14);
            input.textComponent.fontSize = 23;
            input.textComponent.lineSpacing = 6;
            if (input.placeholder is TextMeshProUGUI prompt)
            {
                prompt.fontSize = 20;
                prompt.fontStyle = FontStyles.Normal;
            }
            Ui.Size(input.GetComponent<RectTransform>(), -1, -1, -1, 1);
            var foot = Ui.Rect(box, "Deck list help");
            Ui.Size(foot, -1, 38, -1, 0);
            Ui.HRow(foot, 12, 0, TextAnchor.MiddleLeft);
            var feedback = Ui.Text(foot, "", 16, Theme.TextDim, TextAlignmentOptions.MidlineLeft, "Deck import feedback");
            Ui.Size(feedback, 0, -1, 1, 0);
            var keys = Ui.Text(foot, "Ctrl+Tab to leave field", 17, Theme.TextDim,
                TextAlignmentOptions.MidlineRight, "Deck-list keyboard hint");
            Ui.Size(keys, 192, -1, 0, 0);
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
