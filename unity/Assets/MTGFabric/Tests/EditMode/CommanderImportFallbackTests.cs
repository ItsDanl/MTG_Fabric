using MTGFabric.Cards;
using NUnit.Framework;

namespace MTGFabric.Tests
{
    public class CommanderImportFallbackTests
    {
        static DeckModel.Entry Card(string name, int count = 1) => new DeckModel.Entry { Count = count, Name = name };

        [Test]
        public void WholeImportPromotesOnlyFirstMainEntryPreservingPrintingAndTotal()
        {
            var imported = new DeckModel { Name = "Commander import" };
            var head = Card("First", 3);
            head.Set = "C21";
            head.Number = "263";
            imported.Main.Add(head);
            imported.Main.Add(Card("Second"));
            imported.Sideboard.Add(Card("Sideboard first", 2));
            Assert.IsTrue(imported.ApplyCommanderImportFallback());
            Assert.IsFalse(imported.ApplyCommanderImportFallback(), "does not pick another commander on repeat");
            Assert.AreEqual(1, imported.Commanders.Count);
            Assert.AreEqual("First", imported.Commanders[0].Name);
            Assert.AreEqual("C21", imported.Commanders[0].Set);
            Assert.AreEqual("263", imported.Commanders[0].Number);
            Assert.AreEqual(1, imported.Commanders[0].Count);
            Assert.AreEqual(2, imported.Main.Find(e => e.Name == "First").Count);
            Assert.AreEqual(4, imported.Total);
            Assert.AreEqual(2, imported.Sideboard[0].Count);
        }

        [TestCase(1)] [TestCase(2)]
        public void ExplicitCommandersAreNeverReplacedOrAugmented(int explicitCount)
        {
            var deck = new DeckModel();
            deck.Main.Add(Card("Main"));
            for (int i = 0; i < explicitCount; i++) deck.Commanders.Add(Card("Explicit " + i));
            Assert.IsFalse(deck.ApplyCommanderImportFallback());
            Assert.AreEqual(explicitCount, deck.Commanders.Count);
            Assert.AreEqual("Main", deck.Main[0].Name);
        }

        [TestCase(false)] [TestCase(true)]
        public void DoesNotLookForCommanderOutsideMain(bool hasSideboard)
        {
            var deck = new DeckModel();
            if (hasSideboard) deck.Sideboard.Add(Card("Sideboard"));
            Assert.IsFalse(deck.ApplyCommanderImportFallback());
            Assert.IsEmpty(deck.Commanders);
            Assert.AreEqual(hasSideboard ? 1 : 0, deck.Sideboard.Count);
        }

        [Test]
        public void ReplacingDropsOldCommanderButAddingPlainCardsDoesNot()
        {
            var draft = new DeckModel { Name = "Draft" };
            draft.Commanders.Add(Card("Old"));
            var addition = new DeckModel();
            addition.Main.Add(Card("Main addition"));
            draft.AddCards(addition);
            Assert.AreEqual(1, draft.Commanders.Count);
            Assert.AreEqual("Old", draft.Commanders[0].Name);
            Assert.AreEqual("Main addition", draft.Main[0].Name);
            Assert.IsEmpty(addition.Commanders);

            var replacement = new DeckModel();
            replacement.Main.Add(Card("New"));
            replacement.Main.Add(Card("New main"));
            Assert.IsTrue(replacement.ApplyCommanderImportFallback());
            draft.ReplaceCards(replacement);
            Assert.AreEqual("Draft", draft.Name);
            Assert.AreEqual(1, draft.Commanders.Count);
            Assert.AreEqual("New", draft.Commanders[0].Name);
            Assert.AreEqual("New main", draft.Main[0].Name);
        }
    }
}
