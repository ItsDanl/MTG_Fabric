using System;
using MTGFabric.Cards;
using NUnit.Framework;

namespace MTGFabric.Tests
{
    public class DeckPasteDraftTests
    {
        [Test] public void ClipboardIsNeverReadUntilClickAndOnlyOncePerClick()
        {
            int reads = 0;
            var paste = new DeckPasteDraft(() => { reads++; return "1 Card " + reads; });
            Assert.AreEqual(0, reads);
            Assert.AreEqual("Paste from Clipboard", DeckPasteDraft.ButtonLabel(""));
            Assert.AreEqual(0, reads);
            Assert.IsTrue(paste.TryPaste("", out var first, out _));
            Assert.AreEqual("1 Card 1", first);
            Assert.AreEqual("Append from Clipboard", DeckPasteDraft.ButtonLabel(first));
            Assert.IsTrue(paste.TryPaste(first, out var second, out _));
            Assert.AreEqual("1 Card 1\n1 Card 2", second);
            Assert.AreEqual(2, reads);
        }

        [TestCase(null)] [TestCase("")] [TestCase(" \n\t")] [TestCase("\uFEFF")]
        [TestCase("https://example.invalid/deck")] [TestCase("Commander\n// no card lines")]
        [TestCase("1 Sol\0Ring")] [TestCase("1 Sol Ring\u0007")] [TestCase("0 Zero")]
        public void UnusableClipboardNeverChangesDraftOrEchoesItsContents(string sample)
        {
            var paste = new DeckPasteDraft(() => sample);
            Assert.IsFalse(paste.TryPaste("original", out string actual, out string note));
            Assert.AreEqual("original", actual);
            Assert.IsNotEmpty(note);
            if (!string.IsNullOrWhiteSpace(sample)) Assert.AreEqual(-1, note.IndexOf(sample, StringComparison.Ordinal));
        }

        [Test] public void ReadFailureDoesNotExposeContentsOrErrorDetails()
        {
            var paste = new DeckPasteDraft(() => throw new InvalidOperationException("synthetic-private-marker"));
            Assert.IsFalse(paste.TryPaste("original", out string next, out string note));
            Assert.AreEqual("original", next);
            Assert.AreEqual("Clipboard unavailable. Paste into the field instead.", note);
        }

        [TestCase("1 A", "\n", "1 A\n1 B")]
        [TestCase("1 A\n", "", "1 A\n1 B")]
        public void ExistingDraftIsNeverOverwritten(string previous, string leading, string expected)
        {
            var paste = new DeckPasteDraft(() => leading + "1 B");
            Assert.IsTrue(paste.TryPaste(previous, out var next, out var note));
            Assert.AreEqual(expected, next);
            StringAssert.StartsWith("Appended.", note);
        }

        [Test] public void TextNormalizationPreservesCardsPrintingsCommentsAndUnicode()
        {
            const string sample = "\uFEFFCommander\r\n1 Éowyn (LTR) 42\rDeck\r\n// note\r\n2x Fire // Ice\r\n";
            Assert.IsTrue(new DeckPasteDraft(() => sample).TryPaste(null, out var next, out _));
            Assert.AreEqual("Commander\n1 Éowyn (LTR) 42\nDeck\n// note\n2x Fire // Ice\n", next);
        }

        [TestCase("1 Original", "2147483647 Card")]
        [TestCase("", "2147483648 Card")]
        [TestCase("", "2147483647 Card\n1 Extra")]
        public void CardQuantityMustFitEvenAfterAppending(string current, string pasted)
        {
            var draft = new DeckPasteDraft(() => pasted);
            Assert.IsFalse(draft.TryPaste(current, out var next, out var note));
            Assert.AreEqual(current, next);
            Assert.AreEqual("Card quantity too large. Your draft is unchanged.", note);
        }

        [TestCase("Commander\n1 Original", "1 New\nSideboard\n1 Exact", "\nDeck\n1 New\nSideboard\n1 Exact")]
        [TestCase("sIdEbOaRd: \n1 Original\n", "\n// leading comment\n1 New", "Deck\n\n// leading comment\n1 New")]
        [TestCase("Sideboard\r\n1 Original", "\n1 New", "\nDeck\n\n1 New")]
        public void UnheadedCardsKeepStandaloneMainDeckMeaningAfterNonMainDraft(string current, string pasted, string tail)
        {
            var draft = new DeckPasteDraft(() => pasted);
            Assert.IsTrue(draft.TryPaste(current, out var next, out var note));
            Assert.AreEqual(current + tail, next);
            Assert.AreEqual("Appended. Lines without a heading start under Deck.", note);
        }

        [TestCase("Sideboard\n1 Original", "// heading follows\nCOMMANDER:\n1 Explicit")]
        [TestCase("Commander\n1 Original\nDeck:\n1 Main", "1 New")]
        [TestCase("1 Original", "1 New")]
        public void RetainsExistingDefaultOrExplicitClipboardHeading(string current, string pasted)
        {
            var draft = new DeckPasteDraft(() => pasted);
            Assert.IsTrue(draft.TryPaste(current, out var next, out var note));
            Assert.AreEqual(current + "\n" + pasted, next);
            StringAssert.StartsWith("Appended. Your original lines", note);
        }

        [Test]
        public void AddedDeckHeaderCountsTowardCharacterLimit()
        {
            const string tail = "1 New";
            const string beginning = "Sideboard\n1 ";
            string current = beginning + new string('A', DeckPasteDraft.MaxChars - beginning.Length - tail.Length - 1);
            var draft = new DeckPasteDraft(() => tail);
            Assert.IsFalse(draft.TryPaste(current, out var next, out var note));
            Assert.IsTrue(ReferenceEquals(current, next));
            Assert.AreEqual("List too long to append. Your draft is unchanged.", note);
        }

        [Test] public void CharacterLimitIncludesSeparatorAndPreservesDraftOnFailure()
        {
            const string card = "1 Card";
            var paste = new DeckPasteDraft(() => card);
            string previous = new string('x', DeckPasteDraft.MaxChars - card.Length - 1);
            Assert.IsTrue(paste.TryPaste(previous, out var exact, out _));
            Assert.AreEqual(DeckPasteDraft.MaxChars, exact.Length);
            Assert.IsFalse(paste.TryPaste(previous + "x", out var same, out _));
            Assert.AreEqual(previous + "x", same);
            var large = new DeckPasteDraft(() => new string('x', DeckPasteDraft.MaxChars + 1));
            Assert.IsFalse(large.TryPaste(null, out var empty, out _));
            Assert.IsNull(empty);
        }
    }
}
