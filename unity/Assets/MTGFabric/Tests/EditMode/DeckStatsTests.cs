using System.Collections.Generic;
using System.Linq;
using MTGFabric.Cards;
using NUnit.Framework;

namespace MTGFabric.Tests
{
    public class DeckStatsTests
    {
        static readonly Dictionary<string, CardInfo> Cards = new Dictionary<string, CardInfo>
        {
            ["Forest"] = new CardInfo { name = "Forest", type_line = "Basic Land — Forest", oracle_text = "({T}: Add {G}.)" },
            ["Llanowar Elves"] = new CardInfo { name = "Llanowar Elves", type_line = "Creature — Elf Druid", mana_cost = "{G}", cmc = 1, oracle_text = "{T}: Add {G}." },
            ["Divination"] = new CardInfo { name = "Divination", type_line = "Sorcery", mana_cost = "{2}{U}", cmc = 3, oracle_text = "Draw two cards." },
            ["Murder"] = new CardInfo { name = "Murder", type_line = "Instant", mana_cost = "{1}{B}{B}", cmc = 3, oracle_text = "Destroy target creature." },
            ["Serra Angel"] = new CardInfo { name = "Serra Angel", type_line = "Creature — Angel", mana_cost = "{3}{W}{W}", cmc = 5, oracle_text = "Flying, vigilance" },
            ["Wrath of God"] = new CardInfo { name = "Wrath of God", type_line = "Sorcery", mana_cost = "{2}{W}{W}", cmc = 4, oracle_text = "Destroy all creatures. They can't be regenerated." },
        };

        [Test]
        public void CountsCurveTypesAndPips()
        {
            var deck = new List<string> { "Forest", "Forest", "Llanowar Elves", "Divination", "Murder", "Serra Angel", "Mystery Card" };
            var s = DeckStats.Of(deck, n => Cards.TryGetValue(n, out var c) ? c : null);
            Assert.AreEqual(7, s.cards);
            Assert.AreEqual(2, s.lands);
            Assert.AreEqual(4, s.spells);
            Assert.AreEqual(1, s.unknown);
            Assert.AreEqual(3f, s.averageMv, 0.001f);
            Assert.AreEqual(1, s.curve[1]);
            Assert.AreEqual(2, s.curve[3]);
            Assert.AreEqual(1, s.curve[5]);
            Assert.AreEqual(2, s.pips['B']);
            Assert.AreEqual(2, s.pips['W']);
            Assert.AreEqual("Creature", s.types[0].name);
            Assert.AreEqual(2, s.types.First(t => t.name == "Land").count);
        }

        [Test]
        public void ReadsWhatCardsDo()
        {
            CollectionAssert.Contains(DeckStats.FunctionsOf(Cards["Llanowar Elves"]), "Ramp");
            CollectionAssert.IsEmpty(DeckStats.FunctionsOf(Cards["Forest"]), "lands aren't ramp");
            CollectionAssert.Contains(DeckStats.FunctionsOf(Cards["Divination"]), "Card draw");
            CollectionAssert.Contains(DeckStats.FunctionsOf(Cards["Murder"]), "Removal");
            CollectionAssert.Contains(DeckStats.FunctionsOf(Cards["Wrath of God"]), "Board wipe");
            CollectionAssert.DoesNotContain(DeckStats.FunctionsOf(Cards["Wrath of God"]), "Removal");
            var s = DeckStats.Of(new[] { "Serra Angel" }, n => Cards[n]);
            CollectionAssert.AreEquivalent(new[] { "Flying", "Vigilance" }, s.keywords.Select(k => k.name));
        }
    }
}
