using System.Linq;
using MTGFabric.Cards;
using NUnit.Framework;

namespace MTGFabric.Tests
{
    public class CardFaceSearchTests
    {
        // The index can store a separate reverse name or an already-combined split name.
        static readonly CardIndex Index = CardIndex.Parse(@"{
            ""formats"":[""Standard"",""Commander""], ""cards"":[
            {""n"":""River Gate"",""bn"":""Midnight Crossing"",""bt"":""Land"",""bo"":""Return a boat."",""f"":[1]},
            {""n"":""Sun // Mist"",""bn"":""Mist"",""f"":[0,1]},
            {""n"":""Echo Bell"",""bn"":""Refrain"",""f"":[1]},
            {""n"":""Refrain"",""f"":[0]},
            {""n"":""Sky Door"",""bn"":""Dawn"",""f"":[1]},
            {""n"":""Dawn // Dusk"",""bn"":""Dusk"",""f"":[1]},
            {""n"":""Old Bridge"",""bn"":""Midnight Crossing"",""f"":[0]}
        ]}");

        static string[] Names(string query) => CardSearch.Run(Index, query).Select(c => c.Name).ToArray();

        [TestCase("midNight")]
        [TestCase("\"Midnight Crossing\"")]
        [TestCase("name:\"Midnight Crossing\"")]
        [TestCase("n:crossing")]
        [TestCase("!\"MIDNIGHT CROSSING\"")]
        public void SeparateReverseNameReturnsCanonicalCardsWithoutPickingAnArbitraryMatch(string query)
        {
            CollectionAssert.AreEqual(new[] { "River Gate", "Old Bridge" }, Names(query));
        }

        [Test]
        public void ExactFrontNamesWinEvenIfAReverseAliasAppearsFirst()
        {
            CollectionAssert.AreEqual(new[] { "Refrain" }, Names("!Refrain"));
            CollectionAssert.AreEqual(new[] { "Dawn // Dusk" }, Names("!Dawn"));
            CollectionAssert.AreEqual(new[] { "Echo Bell", "Refrain" }, Names("refrain"));
            Assert.IsEmpty(Names("!Refrain f:commander"), "Legality must not redirect an exact front name to its alias");
        }

        [Test]
        public void SplitAndReverseQueriesDoNotCreateExtraResultsOrChangeCardIdentity()
        {
            foreach (var query in new[] { "mist", "!Mist", "!Sun", "!\"Sun // Mist\"" })
            {
                var found = CardSearch.Run(Index, query);
                Assert.AreEqual(1, found.Count, query);
                Assert.AreSame(Index.Find("Sun"), found[0], query);
            }
        }

        [Test]
        public void TermsComposeWithExistingFiltersAndNegation()
        {
            CollectionAssert.AreEqual(new[] { "River Gate" }, Names("midnight t:land o:boat f:commander"));
            CollectionAssert.AreEqual(new[] { "Old Bridge" }, Names("n:crossing -river"));
            Assert.IsEmpty(Names("river -crossing"));
            Assert.IsEmpty(Names("!Crossing"));
            Assert.IsEmpty(Names("!\"\""));
        }
    }
}
