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
        public void BracketsCountFrontFacesAndCommanderButIgnoreSideboard()
        {
            var deck = DeckModel.Parse("test", "Deck\n1 Forest\nSideboard\n1 Ancient Tomb");
            Assert.AreEqual(2, CommanderBracket.Estimate(deck).level);
            deck = DeckModel.Parse("test", "Commander\n1 Tergrid, God of Fright // Tergrid's Lantern\nDeck\n1 Gamble\n1 Force of Will");
            Assert.AreEqual(3, CommanderBracket.Estimate(deck).level);
            deck.Add("Ancient Tomb");
            Assert.AreEqual(4, CommanderBracket.Estimate(deck).level);
            var combo = DeckModel.Parse("combo", "Deck\n1 Intruder Alarm\n1 Jund Battlemage");
            Assert.AreEqual(4, CommanderBracket.Estimate(combo).level);
        }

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

        [Test]
        public void ColoursLandsMake()
        {
            string Make(string type, string text) => DeckStats.ColoursProduced(new CardInfo { type_line = type, oracle_text = text });
            Assert.AreEqual("G", Make("Basic Land — Forest", "({T}: Add {G}.)"));
            Assert.AreEqual("WU", Make("Land", "{T}: Add {W} or {U}."));
            Assert.AreEqual("WUBRG", Make("Land", "{T}: Add one mana of any color."));
            Assert.AreEqual("", Make("Land", "{T}: Add {C}.\n{1}{W}, {T}: Prevent all combat damage."), "a {W} cost isn't a source");
            Assert.AreEqual("WG", Make("Land", "{T}, Pay 1 life, Sacrifice this land: Search your library for a Forest or Plains card, put it onto the battlefield, then shuffle."));

            var s = DeckStats.Of(new[] { "Forest", "Forest", "Llanowar Elves" }, n => Cards[n]);
            Assert.AreEqual(2, s.sources['G']);
            Assert.IsFalse(s.sources.ContainsKey('W'));
        }
    }
}
