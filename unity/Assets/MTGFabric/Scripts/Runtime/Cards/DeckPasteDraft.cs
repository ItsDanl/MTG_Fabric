using System;

namespace MTGFabric.Cards
{
    /// <summary>Local, explicit clipboard intake. Never imports, writes, or retains the clipboard value.</summary>
    public sealed class DeckPasteDraft
    {
        public const int MaxChars = 65536;
        readonly Func<string> read;

        public DeckPasteDraft(Func<string> readClipboard) =>
            read = readClipboard ?? throw new ArgumentNullException(nameof(readClipboard));

        public static string ButtonLabel(string draft) => string.IsNullOrEmpty(draft)
            ? "Paste from Clipboard" : "Append from Clipboard";

        public bool TryPaste(string draft, out string next, out string note)
        {
            next = draft;
            string pasted;
            try { pasted = read(); }
            catch (Exception) { note = "Clipboard unavailable. Paste into the field instead."; return false; }
            if (pasted == null) pasted = "";
            if (pasted.Length > MaxChars) { note = "List too long. Copy a smaller selection."; return false; }
            if (pasted.StartsWith("\uFEFF", StringComparison.Ordinal)) pasted = pasted.Substring(1);
            pasted = pasted.Replace("\r\n", "\n").Replace('\r', '\n');
            if (string.IsNullOrWhiteSpace(pasted)) { note = "Clipboard empty. Copy a deck list first."; return false; }
            foreach (char c in pasted)
                if (char.IsControl(c) && c != '\t' && c != '\n')
                { note = "Not plain text. Copy the exported deck list."; return false; }
            string separator = !string.IsNullOrEmpty(draft) && draft[draft.Length - 1] != '\n' &&
                               pasted[0] != '\n' ? "\n" : "";
            if ((long)(draft?.Length ?? 0) + separator.Length + pasted.Length > MaxChars)
            { note = "List too long to append. Your draft is unchanged."; return false; }
            var lines = DeckModel.CheckImportLines(pasted);
            if (lines == DeckModel.ImportLines.NoCards)
            { note = "No card lines found. Copy a list such as \"1 Sol Ring\"."; return false; }
            bool appending = !string.IsNullOrEmpty(draft);
            bool opensDeckSection = appending && DeckModel.NeedsDeckHeaderBeforeAppend(draft, pasted);
            if (opensDeckSection)
            {
                const string deckHeader = "Deck\n";
                // A leading newline in the fragment previously supplied the separator.
                if (draft[draft.Length - 1] != '\n') separator = "\n";
                if ((long)draft.Length + separator.Length + deckHeader.Length + pasted.Length > MaxChars)
                { note = "List too long to append. Your draft is unchanged."; return false; }
                pasted = deckHeader + pasted;
            }
            string combined = appending ? draft + separator + pasted : pasted;
            if (lines == DeckModel.ImportLines.QuantityTooLarge ||
                (appending && DeckModel.CheckImportLines(combined) == DeckModel.ImportLines.QuantityTooLarge))
            { note = "Card quantity too large. Your draft is unchanged."; return false; }
            next = combined;
            note = !appending ? "Pasted. Review your deck list."
                : opensDeckSection ? "Appended. Lines without a heading start under Deck."
                : "Appended. Your original lines are still in the list.";
            return true;
        }
    }
}
