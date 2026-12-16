using MTGFabric.Cards;
using NUnit.Framework;

namespace MTGFabric.Tests
{
    // No game session, artwork request, user deck, PlayerPrefs or disk I/O.
    public sealed class DeckPrintingChoiceTests
    {
        static readonly string Mine = new string('A', 64);
        static readonly string Other = new string('B', 64);
        const string Name = "Lantern Field";
        const string Profile = "abc#1";
        const string Source = "def#2";
        const string Chosen = "xyz#3a";

        static CardInfo Option(string name = Name, string set = "xyz", string number = "3a") =>
            new CardInfo { name = name, set = set, collector_number = number };

        static DeckPrintingChoice Pick()
        {
            Assert.IsTrue(default(DeckPrintingChoice).TryChoose(Mine, Mine, Name, Option(), out var choice));
            return choice;
        }

        [Test]
        public void UnsetChoiceInheritsTheLiveProfileThenTheOriginalPrinting()
        {
            var choice = default(DeckPrintingChoice);
            Assert.AreEqual(Profile, choice.Resolve(Mine, Name, Profile, Source));
            Assert.AreEqual(Source, choice.Resolve(null, Name, null, Source));
            Assert.IsNull(choice.Resolve(Mine, Name, null, null));
        }

        [Test]
        public void OverrideWinsOnlyForTheConfirmedSlotAndCard()
        {
            var choice = Pick();
            Assert.AreEqual(Chosen, choice.Resolve(Mine, Name, Profile, Source));
            Assert.AreEqual(Profile, choice.Resolve(Other, Name, Profile, Source));
            Assert.AreEqual(Profile, choice.Resolve(Mine, Name + " Path", Profile, Source));
            Assert.AreEqual(Source, choice.Resolve(null, Name, null, Source));
        }

        [Test]
        public void ResetFollowsFutureProfileChangesWithoutTouchingOtherChoices()
        {
            var choice = Pick();
            var reset = choice.Inherit(Mine, Name);
            Assert.AreEqual(Profile, reset.Resolve(Mine, Name, Profile, Source));
            Assert.AreEqual("ghi#7", reset.Resolve(Mine, Name, "ghi#7", Source));
            Assert.AreEqual(Source, reset.Resolve(Mine, Name, null, Source));
            Assert.AreEqual(Chosen, choice.Resolve(Mine, Name, Profile, Source));
        }

        [Test]
        public void WrongCardOrStaleResetCannotRemoveAnOverride()
        {
            var choice = Pick().Inherit(Other, Name).Inherit(Mine, "Another").Inherit(null, Name);
            Assert.AreEqual(Chosen, choice.Resolve(Mine, Name, Profile, Source));
        }

        [Test]
        public void DelayedSelectionNeverCrossesDeckSlots()
        {
            var choice = Pick();
            Assert.IsFalse(choice.TryChoose(Mine, Other, Name, Option(number: "9"), out var stale));
            Assert.IsFalse(stale.TryChoose(Other, Other, Name, Option(number: "9"), out var replaced));
            Assert.AreEqual(Chosen, replaced.Resolve(Mine, Name, Profile, Source));
            Assert.AreEqual(Profile, replaced.Resolve(Other, Name, Profile, Source));
        }

        [Test]
        public void DisplayNamesPathsAndUnknownSlotsAreNotTrustedDeckIdentifiers()
        {
            foreach (var key in new[] { null, "", "Deck #1", @"C:\Decks\Mine.txt", new string('a', 63),
                new string('z', 64), "https://example.invalid", "commanderBackdrop.deck.v1." + Mine })
            {
                Assert.IsFalse(default(DeckPrintingChoice).TryChoose(key, key, Name, Option(), out _));
                Assert.AreEqual(Profile, Pick().Resolve(key, Name, Profile, Source));
            }
        }

        [Test]
        public void DoubleFacedNamesUseOnlyTheVisibleFront()
        {
            const string pair = Name + " // Quiet Harbor";
            Assert.IsTrue(default(DeckPrintingChoice).TryChoose(Mine, Mine.ToLowerInvariant(),
                Name.ToLowerInvariant(), Option(pair), out var choice));
            Assert.AreEqual(Chosen, choice.Resolve(Mine, pair, Profile, Source));
            Assert.AreEqual(Chosen, choice.Resolve(Mine, Name, Profile, Source));
            Assert.AreEqual(Profile, choice.Resolve(Mine, "Quiet Harbor", Profile, Source));
        }

        [Test]
        public void NoVisibleIdentityProducesNoPrintingEvenWithProfileOrSource()
        {
            foreach (var hidden in new[] { null, "", " " })
            {
                Assert.IsNull(Pick().Resolve(Mine, hidden, Profile, Source));
                Assert.IsFalse(default(DeckPrintingChoice).TryChoose(Mine, Mine, hidden, Option(), out _));
            }
        }

        [Test]
        public void WrongOrMissingPickerResultLeavesTheExistingChoiceIntact()
        {
            foreach (var candidate in new[] { null, Option(null), Option("Lantern Fielding"), Option("Other") })
            {
                Assert.IsFalse(Pick().TryChoose(Mine, Mine, Name, candidate, out var unchanged));
                Assert.AreEqual(Chosen, unchanged.Resolve(Mine, Name, Profile, Source));
            }
        }

        [Test]
        public void MalformedOrNonExactTokensCannotChangeArt()
        {
            foreach (var candidate in new[] { Option(set: null), Option(set: "x#y"), Option(set: "../"),
                Option(number: null), Option(number: ""), Option(number: "   "), Option(number: "../7"),
                Option(number: "small"), Option(number: "SMALL"), Option(number: "1#2"),
                Option(number: "3?query"), Option(number: new string('4', 33)) })
                Assert.IsFalse(default(DeckPrintingChoice).TryChoose(Mine, Mine, Name, candidate, out _));
        }

        [Test]
        public void SelectionSnapshotsExactTokensAndLeavesPickerMetadataUntouched()
        {
            var card = Option(number: "A-22★");
            Assert.IsTrue(Pick().TryChoose(Mine, Mine, Name, card, out var next));
            Assert.AreEqual("A-22★", card.collector_number);
            card.collector_number = "9";
            card.set = "qrs";
            Assert.AreEqual("xyz#A-22★", next.Resolve(Mine, Name, Profile, Source));
        }

        [Test]
        public void ExistingEntryCannotBeReassignedToAnUnrelatedCard()
        {
            const string other = "Copper Finch";
            Assert.IsFalse(Pick().TryChoose(Mine, Mine, other, Option(other), out var unchanged));
            Assert.AreEqual(Chosen, unchanged.Resolve(Mine, Name, Profile, Source));
            Assert.AreEqual(Profile, unchanged.Resolve(Mine, other, Profile, Source));
        }
    }
}
