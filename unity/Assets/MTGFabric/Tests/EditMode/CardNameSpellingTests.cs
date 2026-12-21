using MTGFabric.Cards;
using NUnit.Framework;

namespace MTGFabric.Tests
{
    public class CardNameSpellingTests
    {
        const string Forge = "Ratonhnhak\u00e9:ton";
        const string Printed = "Ratonhnhak\u00e9\ua789ton";

        [TestCase(Printed)]
        [TestCase(Forge)]
        [TestCase("Ratonhnhake\u0301\ua789ton")]
        [TestCase("Ratonhnhake\u0301:ton")]
        [TestCase("Ratonhnhake:ton")]
        [TestCase("Ratonhnhake\ua789ton")]
        public void PastedListAndPickerResolveTheSameEntryAndKeepPrinting(string pasted)
        {
            var index = CardIndex.Parse("{\"cards\":[{\"n\":\"" + Forge + "\",\"s\":[\"ACR:62\",\"ACR:150\"]}]}");
            var deck = DeckModel.Parse("Synthetic", "Commander\n1 " + pasted + " (ACR) 150");
            var e = deck.Commanders[0];
            Assert.That(e.Name, Is.EqualTo(index.Cards[0].Name));
            Assert.That(index.Find(pasted), Is.SameAs(index.Cards[0]));
            Assert.That(deck.ToText(), Is.EqualTo("Commander\n1 " + Forge + " (ACR) 150\n"));
        }

        [Test]
        public void ExistingLiteralNameWinsBeforeSpellingFallback()
        {
            var index = CardIndex.Parse("{\"cards\":[{\"n\":\"" + Forge + "\"},{\"n\":\"" + Printed + "\"}]}");
            Assert.That(index.Find(Printed), Is.SameAs(index.Cards[1]));
        }

        [TestCase("Ratonhnhake-ton")]
        [TestCase("Ratonhnhake::ton")]
        [TestCase("Ratonhnhake:ton X")]
        [TestCase("Other\ua789Title")]
        [TestCase("Caf\u00e9")]
        public void UnknownOrAmbiguousSpellingIsNeverGuessed(string input)
        {
            var index = CardIndex.Parse("{\"cards\":[{\"n\":\"" + Forge + "\"},{\"n\":\"Other:Title\"},{\"n\":\"Cafe\"}]}");
            Assert.That(index.Find(input), Is.Null);
        }
    }
}