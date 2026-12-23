using System.Linq;
using MTGFabric.Cards;
using MTGFabric.UI;
using NUnit.Framework;

namespace MTGFabric.Tests
{
    /// <summary>The rules behind the deck screens: how pictures are grouped and which lane a card lies in.</summary>
    public sealed class DeckScreensTests
    {
        static CardInfo Print(string set, string number, string picture, string year) =>
            new CardInfo { set = set, collector_number = number, illustration_id = picture, released_at = year + "-01-01", artist = picture };

        [Test]
        public void ReprintsOfOnePictureAreOneTile()
        {
            var tiles = CardPictures.Group(new[]
            {
                Print("ddd", "4", "old", "2020"), Print("ccc", "3", "rare", "2015"),
                Print("bbb", "2", "old", "2010"), Print("aaa", "1", "first", "1995"),
            }, null);
            CollectionAssert.AreEqual(new[] { "old", "first", "rare" }, tiles.Select(t => t.Artist), "most printed first, then the oldest");
            Assert.AreEqual(2, tiles[0].Printings.Count);
            Assert.AreEqual(2010, tiles[0].FirstYear);
        }

        [Test]
        public void ThePictureInUseComesFirst()
        {
            var used = Print("ccc", "3", "rare", "2015");
            var tiles = CardPictures.Group(new[] { Print("ddd", "4", "old", "2020"), Print("bbb", "2", "old", "2010"), used },
                CardImages.Printing("ccc", "3"));
            Assert.AreSame(used, tiles[0].Printings.Single());
        }

        [TestCase(1, 1)]
        [TestCase(3, 3)]
        [TestCase(6, 6)]
        [TestCase(12, 6)]
        [TestCase(0, 1)]
        public void LanesFollowManaValue(float manaValue, int lane)
        {
            var plan = new DeckEditor.LanePlan(false, 6);
            Assert.AreEqual(lane, plan.Of(manaValue));
            Assert.AreEqual(8, plan.Count, "commander, 1 to 6+, lands");
        }

        [Test]
        public void FreeSpellsGetALaneOnlyWhenThereAreAny()
        {
            var plan = new DeckEditor.LanePlan(true, 6);
            Assert.AreEqual(1, plan.Of(0));
            Assert.AreEqual(2, plan.Of(1));
            Assert.AreEqual("n0", plan.Sign(1));
            Assert.AreEqual("n6up", plan.Sign(7));
            Assert.AreEqual("lands", plan.Sign(plan.Lands));
        }
    }
}
