using System.Linq;
using MTGFabric.Cards;
using NUnit.Framework;

namespace MTGFabric.Tests
{
    public class DeckRulesTests
    {
        // A tiny index in the same shape mtgbridge.CardIndex writes. Format 0 = Commander.
        const string Json = @"{""version"":1,""formats"":[""Commander""],""cards"":[
 {""n"":""Niv-Mizzet, Parun"",""t"":""Legendary Creature - Dragon Wizard"",""c"":""UR"",""i"":""UR"",""f"":[0],""cmd"":true},
 {""n"":""Serra Angel"",""t"":""Creature - Angel"",""c"":""W"",""i"":""W"",""f"":[0]},
 {""n"":""Island"",""t"":""Basic Land - Island"",""i"":""U"",""f"":[0]},
 {""n"":""Sol Ring"",""t"":""Artifact"",""i"":"""",""f"":[0]},
 {""n"":""Shock"",""t"":""Instant"",""c"":""R"",""i"":""R"",""f"":[0]},
 {""n"":""Primeval Titan"",""t"":""Creature - Giant"",""c"":""G"",""i"":""G"",""f"":[]},
 {""n"":""Relentless Rats"",""t"":""Creature - Rat"",""c"":""B"",""i"":""B"",""o"":""A deck can have any number of cards named Relentless Rats."",""f"":[0]},
 {""n"":""Seven Dwarves"",""t"":""Creature - Dwarf"",""c"":""R"",""i"":""R"",""o"":""A deck can have up to seven cards named Seven Dwarves."",""f"":[0]},
 {""n"":""Thrasios, Triton Hero"",""t"":""Legendary Creature - Merfolk Wizard"",""i"":""GU"",""k"":[""Partner""],""f"":[0],""cmd"":true},
 {""n"":""Tymna the Weaver"",""t"":""Legendary Creature - Human Cleric"",""i"":""WB"",""k"":[""Partner""],""f"":[0],""cmd"":true},
 {""n"":""Wilson, Refined Grizzly"",""t"":""Legendary Creature - Bear Warrior"",""i"":""G"",""o"":""Choose a Background\nReach, trample, ward {2}"",""f"":[0],""cmd"":true},
 {""n"":""Raised by Giants"",""t"":""Legendary Enchantment - Background"",""i"":""G"",""f"":[0],""cmd"":true}
]}";

        static CardIndex index;

        [OneTimeSetUp]
        public void Load() => index = CardIndex.Parse(Json);

        static DeckModel Deck(string text) => DeckModel.Parse("Test", text);

        static System.Collections.Generic.List<DeckRules.Problem> Check(DeckModel deck) =>
            DeckRules.Check(deck, index.Find, c => index.IsLegal(c, "Commander"));

        /// <summary>A legal 100-card deck: Niv-Mizzet, Sol Ring, Shock and 97 Islands.</summary>
        static DeckModel LegalDeck() => Deck("Commander\n1 Niv-Mizzet, Parun\n\nDeck\n1 Sol Ring\n1 Shock\n97 Island\n");

        [Test]
        public void LegalDeckHasNoProblems()
        {
            CollectionAssert.IsEmpty(Check(LegalDeck()).Select(p => p.ToString()));
        }

        [Test]
        public void WrongSizeAndNoCommanderAreDeckProblems()
        {
            var problems = Check(Deck("Deck\n1 Sol Ring\n"));
            Assert.IsTrue(problems.Any(p => p.Card == null && p.Reason.StartsWith("1 cards")));
            Assert.IsTrue(problems.Any(p => p.Card == null && p.Reason.StartsWith("No commander")));
        }

        [Test]
        public void ColourIdentityBannedAndUnknown()
        {
            var deck = LegalDeck();
            deck.Main.Find(e => e.Name == "Island").Count = 94;
            deck.Add("Serra Angel");     // white: outside Izzet
            deck.Add("Primeval Titan");  // not legal in Commander in this index (and green)
            deck.Add("Made Up Card");    // not in the index
            var problems = Check(deck);
            Assert.IsTrue(problems.Any(p => p.Card == "Serra Angel" && p.Reason.Contains("Outside") && p.Reason.Contains("W")));
            Assert.IsTrue(problems.Any(p => p.Card == "Primeval Titan" && p.Reason.Contains("Banned")));
            Assert.IsTrue(problems.Any(p => p.Card == "Made Up Card" && p.Reason.Contains("doesn't know")));
            Assert.IsFalse(problems.Any(p => p.Card == null), "still 100 cards");
        }

        [Test]
        public void SingletonWithExceptions()
        {
            Assert.AreEqual(1, DeckRules.MaxCopies(index.Find("Sol Ring")));
            Assert.AreEqual(int.MaxValue, DeckRules.MaxCopies(index.Find("Island")));
            Assert.AreEqual(int.MaxValue, DeckRules.MaxCopies(index.Find("Relentless Rats")));
            Assert.AreEqual(7, DeckRules.MaxCopies(index.Find("Seven Dwarves")));

            var deck = LegalDeck();
            deck.Main.Find(e => e.Name == "Sol Ring").Count = 2;
            deck.Main.Find(e => e.Name == "Island").Count = 96;
            var problems = Check(deck);
            Assert.AreEqual(1, problems.Count);
            Assert.AreEqual("Sol Ring", problems[0].Card);
            StringAssert.StartsWith("2 copies", problems[0].Reason);
        }

        [Test]
        public void CommanderPairs()
        {
            Assert.IsTrue(DeckRules.IsLegalPair(index.Find("Thrasios, Triton Hero"), index.Find("Tymna the Weaver")));
            Assert.IsTrue(DeckRules.IsLegalPair(index.Find("Wilson, Refined Grizzly"), index.Find("Raised by Giants")));
            Assert.IsFalse(DeckRules.IsLegalPair(index.Find("Niv-Mizzet, Parun"), index.Find("Thrasios, Triton Hero")));

            var pair = Deck("Commander\n1 Thrasios, Triton Hero\n1 Tymna the Weaver\n\nDeck\n98 Island\n");
            CollectionAssert.IsEmpty(Check(pair).Select(p => p.ToString()), "partners share their colours (WUBG)");

            var bad = Deck("Commander\n1 Niv-Mizzet, Parun\n1 Thrasios, Triton Hero\n\nDeck\n98 Island\n");
            Assert.IsTrue(Check(bad).Any(p => p.Card == null && p.Reason.Contains("can't be commanders together")));
        }

        [Test]
        public void NotACommander()
        {
            var deck = Deck("Commander\n1 Serra Angel\n\nDeck\n99 Island\n");
            var problems = Check(deck);
            Assert.IsTrue(problems.Any(p => p.Card == "Serra Angel" && p.Reason.StartsWith("Can't be your commander")));
            Assert.IsTrue(problems.Any(p => p.Card == "Island" && p.Reason.Contains("Outside")), "Islands are blue, Serra Angel is white");
        }
    }
}
