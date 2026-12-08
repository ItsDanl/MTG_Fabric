using System.Linq;
using MTGFabric.Cards;
using NUnit.Framework;

namespace MTGFabric.Tests
{
    public class CardSearchTests
    {
        // A tiny index in the same shape mtgbridge.CardIndex writes.
        const string Json = @"{""version"":1,""formats"":[""Standard"",""Commander""],""cards"":[
 {""n"":""Llanowar Elves"",""m"":""{G}"",""v"":1,""t"":""Creature - Elf Druid"",""c"":""G"",""i"":""G"",""o"":""{T}: Add {G}."",""p"":""1"",""h"":""1"",""r"":""C"",""s"":[""DOM:168"",""M19:314""],""f"":[0,1]},
 {""n"":""Serra Angel"",""m"":""{3}{W}{W}"",""v"":5,""t"":""Creature - Angel"",""c"":""W"",""i"":""W"",""o"":""Flying, vigilance"",""p"":""4"",""h"":""4"",""k"":[""Flying"",""Vigilance""],""r"":""U"",""s"":[""DMU:33""],""f"":[1]},
 {""n"":""Fire // Ice"",""m"":""{1}{R}"",""v"":4,""t"":""Instant"",""c"":""UR"",""i"":""UR"",""o"":""Fire deals 2 damage divided as you choose among one or two targets."",""r"":""U"",""s"":[""MH2:290""],""f"":[1],""bn"":""Ice"",""bt"":""Instant"",""bo"":""Tap target permanent. Draw a card.""},
 {""n"":""Sol Ring"",""m"":""{1}"",""v"":1,""t"":""Artifact"",""c"":"""",""i"":"""",""o"":""{T}: Add {C}{C}."",""r"":""U"",""s"":[""CMM:464""],""f"":[1]},
 {""n"":""Tarmogoyf"",""m"":""{1}{G}"",""v"":2,""t"":""Creature - Lhurgoyf"",""c"":""G"",""i"":""G"",""o"":""Tarmogoyf's power is equal to..."",""p"":""*"",""h"":""1+*"",""r"":""M"",""s"":[""MH2:410""],""f"":[1]},
 {""n"":""Niv-Mizzet, Parun"",""m"":""{U}{U}{U}{R}{R}{R}"",""v"":6,""t"":""Legendary Creature - Dragon Wizard"",""c"":""UR"",""i"":""UR"",""o"":""Flying. Whenever you draw a card, Niv-Mizzet deals 1 damage to any target."",""p"":""5"",""h"":""5"",""k"":[""Flying""],""r"":""R"",""s"":[""GRN:192""],""f"":[1],""cmd"":true}
]}";

        static CardIndex index;

        [OneTimeSetUp]
        public void Load() => index = CardIndex.Parse(Json);

        static string[] Names(string query) => CardSearch.Run(index, query).Select(c => c.Name).ToArray();

        [Test]
        public void PlainWordsSearchNames()
        {
            CollectionAssert.AreEquivalent(new[] { "Llanowar Elves" }, Names("elves"));
            CollectionAssert.AreEquivalent(new[] { "Serra Angel" }, Names("\"serra angel\""));
            CollectionAssert.AreEquivalent(new[] { "Fire // Ice" }, Names("!\"Fire\""));
            Assert.AreEqual(6, Names("").Length);
        }

        [Test]
        public void TypeAndRulesText()
        {
            CollectionAssert.AreEquivalent(new[] { "Llanowar Elves", "Serra Angel", "Tarmogoyf", "Niv-Mizzet, Parun" }, Names("t:creature"));
            CollectionAssert.AreEquivalent(new[] { "Niv-Mizzet, Parun" }, Names("t:legendary t:dragon"));
            CollectionAssert.AreEquivalent(new[] { "Fire // Ice", "Niv-Mizzet, Parun" }, Names("o:\"draw a card\""));
            CollectionAssert.AreEquivalent(new[] { "Llanowar Elves", "Sol Ring" }, Names("o:add"));
        }

        [Test]
        public void Colours()
        {
            CollectionAssert.AreEquivalent(new[] { "Llanowar Elves", "Tarmogoyf" }, Names("c:g"));
            CollectionAssert.AreEquivalent(new[] { "Fire // Ice", "Niv-Mizzet, Parun" }, Names("c:ur"));
            CollectionAssert.AreEquivalent(new[] { "Fire // Ice", "Niv-Mizzet, Parun" }, Names("c=izzet"));
            CollectionAssert.AreEquivalent(new[] { "Sol Ring" }, Names("c:c"));
            CollectionAssert.AreEquivalent(new[] { "Fire // Ice", "Niv-Mizzet, Parun" }, Names("c:m"));
            // Identity is "fits within", like Scryfall: a mono-red-or-blue-or-colourless card fits an Izzet commander.
            CollectionAssert.AreEquivalent(new[] { "Fire // Ice", "Sol Ring", "Niv-Mizzet, Parun" }, Names("id:ur"));
            Assert.IsEmpty(Names("c:xyz"));
        }

        [Test]
        public void Numbers()
        {
            CollectionAssert.AreEquivalent(new[] { "Llanowar Elves", "Sol Ring", "Tarmogoyf" }, Names("mv<=2"));
            CollectionAssert.AreEquivalent(new[] { "Serra Angel", "Niv-Mizzet, Parun" }, Names("cmc>=5"));
            CollectionAssert.AreEquivalent(new[] { "Serra Angel" }, Names("pow=4"));
            Assert.IsFalse(Names("pow>=0").Contains("Tarmogoyf"), "a * power has no fixed number");
        }

        [Test]
        public void RaritySetFormatKeywordCommander()
        {
            CollectionAssert.AreEquivalent(new[] { "Tarmogoyf" }, Names("r:mythic"));
            CollectionAssert.AreEquivalent(new[] { "Llanowar Elves" }, Names("s:m19"));
            CollectionAssert.AreEquivalent(new[] { "Llanowar Elves" }, Names("f:standard"));
            CollectionAssert.AreEquivalent(new[] { "Serra Angel", "Niv-Mizzet, Parun" }, Names("k:flying"));
            CollectionAssert.AreEquivalent(new[] { "Niv-Mizzet, Parun" }, Names("is:commander"));
        }

        [Test]
        public void NegationAndUnknownKeys()
        {
            CollectionAssert.AreEquivalent(new[] { "Tarmogoyf" }, Names("t:creature c:g -elves"));
            CollectionAssert.AreEquivalent(new[] { "Fire // Ice", "Sol Ring" }, Names("-t:creature"));
            Assert.IsEmpty(Names("q:nothing"), "unknown key: no results, not everything");
        }

        [Test]
        public void FindsByEitherFaceAndConvertsForTheEditor()
        {
            Assert.AreEqual("Fire // Ice", index.Find("Ice").Name);
            Assert.AreEqual("Fire // Ice", index.Find("fire").Name);
            var info = index.Find("Niv-Mizzet, Parun").ToInfo();
            Assert.AreEqual(6f, info.cmc);
            Assert.AreEqual("Creature", info.MainType());
            CollectionAssert.AreEqual(new[] { "U", "R" }, info.color_identity);
            Assert.IsTrue(index.IsLegal(index.Find("Sol Ring"), "Commander"));
            Assert.IsFalse(index.IsLegal(index.Find("Sol Ring"), "Standard"));
        }
    }
}
