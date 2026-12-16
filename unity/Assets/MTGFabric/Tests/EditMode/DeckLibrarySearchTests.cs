using MTGFabric.Cards;
using NUnit.Framework;

namespace MTGFabric.Tests
{
    public class DeckLibrarySearchTests
    {
        static DeckModel Sample()
        {
            var deck = new DeckModel { Name = "green-omnath_v2" };
            deck.Commanders.Add(new DeckModel.Entry { Count = 1, Name = "Omnath, Locus of Mana" });
            deck.Commanders.Add(new DeckModel.Entry { Count = 1, Name = "Second Commander" });
            deck.Add("Nature's Lore", "CMM", "304");
            deck.Add("Fire // Ice");
            deck.Sideboard.Add(new DeckModel.Entry { Count = 2, Name = "Sideboard Card" });
            return deck;
        }

        [TestCase(" GREEN   omnath v2 ")]
        [TestCase("omnath locus")]
        [TestCase("second commander")]
        [TestCase("nature\u2019s lore")]
        [TestCase("fire / ice")]
        [TestCase("Ice")]
        [TestCase("sideboard card")]
        public void SearchesAllSectionsByName(string query)
        {
            Assert.IsTrue(DeckLibrarySearch.Compile(query)(new DeckLibrarySearch(Sample())));
        }

        [TestCase(null)]
        [TestCase("")]
        [TestCase("  \t ")]
        public void EmptyQueryAlsoShowsUnfinishedDecks(string query)
        {
            Assert.IsTrue(DeckLibrarySearch.Compile(query)(new DeckLibrarySearch(new DeckModel())));
        }

        [TestCase("CMM")]
        [TestCase("304")]
        [TestCase("lore fire")]
        [TestCase("lore\nfire")]
        [TestCase(".*")]
        [TestCase("///")]
        [TestCase("removed card")]
        public void RejectsNonNamesAndCrossCardPhrases(string query)
        {
            var deck = Sample();
            deck.Main.Add(new DeckModel.Entry { Count = 0, Name = "Removed Card" });
            Assert.IsFalse(DeckLibrarySearch.Compile(query)(new DeckLibrarySearch(deck)));
        }

        [Test]
        public void SearchHasNoSideEffectsAndReindexReflectsAnEdit()
        {
            var deck = Sample();
            string original = deck.ToText();
            var first = new DeckLibrarySearch(deck);
            var matches = DeckLibrarySearch.Compile("Sol Ring");
            Assert.IsFalse(matches(first));
            Assert.AreEqual(original, deck.ToText());
            deck.Add("Sol Ring");
            Assert.IsFalse(matches(first), "the cached tile stays a snapshot until the editor returns");
            Assert.IsTrue(matches(new DeckLibrarySearch(deck)));
        }
    }
}
