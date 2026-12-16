using System;
using System.IO;
using System.Linq;
using MTGFabric.UI;
using NUnit.Framework;
using Deck = MTGFabric.UI.StandardQuickPlaySelection.Deck;
using Seat = MTGFabric.UI.StandardQuickPlaySelection.Seat;

namespace MTGFabric.Tests
{
    public class StandardQuickPlaySelectionTests
    {
        // These are inert identifiers, not fixtures on disk. The selection must not inspect a file.
        static string FakePath(string name) => Path.Combine(Path.GetPathRoot(Environment.CurrentDirectory), "inert-standard-decks", name);
        static readonly Deck Forests = new Deck("Forests", FakePath("forests.txt"));
        static readonly Deck Islands = new Deck("Islands", FakePath("islands.txt"));
        static readonly Deck Plains = new Deck("Plains", FakePath("plains.txt"));

        static StandardQuickPlaySelection Ready()
        {
            var selection = new StandardQuickPlaySelection();
            selection.Refresh(new[] { Forests, Islands, Plains });
            Assert.IsTrue(selection.Select(Seat.Human, Forests.Path));
            Assert.IsTrue(selection.Select(Seat.Ai, Islands.Path));
            return selection;
        }

        [Test]
        public void NeitherSeatIsChosenAutomaticallyAndSeatsCanChangeIndependently()
        {
            var selection = new StandardQuickPlaySelection();
            selection.Refresh(new[] { Forests, Islands, Plains });
            Assert.IsFalse(selection.CanLaunch);
            Assert.IsTrue(selection.Select(Seat.Ai, Islands.Path));
            Assert.IsNull(selection.HumanPath);
            Assert.IsFalse(selection.CanLaunch);
            Assert.IsTrue(selection.Select(Seat.Human, Forests.Path));
            Assert.IsTrue(selection.CanLaunch);
            Assert.IsTrue(selection.Select(Seat.Human, Plains.Path));
            Assert.AreEqual(Islands.Path, selection.AiPath);
            Assert.AreEqual(Plains.Path, selection.HumanPath);
            Assert.AreEqual("Plains", selection.DeckName(Seat.Human));
        }

        [Test]
        public void OnlySuppliedUsableLocalTextIdentitiesAreSelectable()
        {
            var selection = new StandardQuickPlaySelection();
            var upper = new Deck(" Upper ", FakePath("upper.TXT"));
            selection.Refresh(new[]
            {
                new Deck("Not absolute", "relative.txt"),
                new Deck("Network", @"\\not-used.invalid\decks\card.txt"),
                new Deck("Invalid extension", FakePath("card.dck")),
                new Deck("Traversal", Path.Combine(FakePath("sub"), "..", "card.txt")),
                new Deck("Invalid text\nlabel", FakePath("multiline.txt")), default,
                upper, Forests, new Deck("Duplicate", Forests.Path),
            });
            CollectionAssert.AreEqual(new[] { "Forests", "Upper" }, selection.Decks.Select(deck => deck.Name));
            Assert.IsFalse(selection.Select(Seat.Human, Plains.Path));
            Assert.IsFalse(selection.Select((Seat)99, Forests.Path));
            Assert.IsTrue(selection.Select(Seat.Human, upper.Path));
            Assert.AreEqual("Upper", selection.DeckName(Seat.Human));
        }

        [Test]
        public void DisplayNamesCannotTurnLiteralEscapesIntoAdditionalLines()
        {
            var selection = new StandardQuickPlaySelection();
            selection.Refresh(new[]
            {
                new Deck(@"First\nSecond", FakePath("literal-newline.txt")),
                new Deck(@"First\u000ASecond", FakePath("literal-unicode.txt")),
                new Deck("First\u2028Second", FakePath("line-separator.txt")),
                new Deck("First\u2029Second", FakePath("paragraph-separator.txt")),
                Forests,
            });
            CollectionAssert.AreEqual(new[] { "Forests" }, selection.Decks.Select(deck => deck.Name));
            Assert.IsFalse(selection.Select(Seat.Human, FakePath("literal-newline.txt")));
            Assert.IsFalse(selection.Select(Seat.Ai, FakePath("literal-unicode.txt")));
            Assert.IsTrue(selection.Select(Seat.Human, Forests.Path));
        }

        [Test]
        public void RefreshRetainsCurrentRowsAndClearsOnlyTheSelectionThatWasRemoved()
        {
            var selection = Ready();
            selection.Refresh(new[] { new Deck("Forest update", Forests.Path), Plains });
            Assert.AreEqual(Forests.Path, selection.HumanPath);
            Assert.AreEqual("Forest update", selection.DeckName(Seat.Human));
            Assert.IsNull(selection.AiPath);
            Assert.IsFalse(selection.TryLaunch((_, _) => { Assert.Fail("Removed deck was launched."); return false; }));
            Assert.IsTrue(selection.Select(Seat.Ai, Plains.Path));
            Assert.IsTrue(selection.CanLaunch);
        }

        [Test]
        public void OnlyOneLaunchCanBeAcceptedAndItGetsTheExactTwoSelectedPaths()
        {
            var selection = Ready();
            int attempts = 0;
            Assert.IsTrue(selection.TryLaunch((human, ai) =>
            {
                attempts++;
                Assert.AreEqual(Forests.Path, human);
                Assert.AreEqual(Islands.Path, ai);
                Assert.IsFalse(selection.TryLaunch((_, _) => { attempts++; return true; }));
                return true;
            }));
            Assert.IsFalse(selection.TryLaunch((_, _) => { attempts++; return true; }));
            Assert.AreEqual(1, attempts);
            selection.BeginVisit();
            Assert.IsTrue(selection.CanLaunch);
            Assert.AreEqual(Forests.Path, selection.HumanPath);
            Assert.AreEqual(Islands.Path, selection.AiPath);
        }

        [Test]
        public void RejectedLaunchKeepsBothChoicesAndAllowsExplicitRetry()
        {
            var selection = Ready();
            int attempts = 0;
            Assert.IsFalse(selection.TryLaunch((_, _) => { attempts++; return false; }));
            Assert.AreEqual(Forests.Path, selection.HumanPath);
            Assert.AreEqual(Islands.Path, selection.AiPath);
            Assert.IsTrue(selection.CanLaunch);
            Assert.IsTrue(selection.TryLaunch((human, ai) =>
            {
                attempts++;
                return human == Forests.Path && ai == Islands.Path;
            }));
            Assert.AreEqual(2, attempts);
        }
    }
}
