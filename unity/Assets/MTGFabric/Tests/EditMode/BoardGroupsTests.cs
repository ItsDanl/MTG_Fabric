using System.Collections.Generic;
using System.Linq;
using MTGFabric.Game;
using MTGFabric.Protocol;
using NUnit.Framework;

namespace MTGFabric.Tests
{
    /// <summary>M2.1c: identical permanents pile up; any difference that matters keeps a card on its own.</summary>
    public class BoardGroupsTests
    {
        static CardState Soldier(int id) => new CardState
        {
            id = id, name = "Soldier", setCode = "TST", typeLine = "Token Creature — Soldier", token = true,
            power = 1, toughness = 1, controllerId = 1, ownerId = 1,
        };

        static List<List<CardState>> Pile(IEnumerable<CardState> cards, ISet<int> hosts = null) =>
            BoardGroups.Piles(cards, c => c.token, _ => "", hosts ?? new HashSet<int>());

        [Test]
        public void ThirtyIdenticalTokensMakeOnePileWithEveryId()
        {
            var cards = Enumerable.Range(1, 30).Select(Soldier).ToList();
            var piles = Pile(cards);
            Assert.AreEqual(1, piles.Count);
            CollectionAssert.AreEquivalent(Enumerable.Range(1, 30), piles[0].Select(c => c.id));
        }

        [Test]
        public void DifferencesThatMatterSplitThePile()
        {
            var tapped = Soldier(2); tapped.tapped = true;
            var pumped = Soldier(3); pumped.power = 2;
            var countered = Soldier(4); countered.counters = new Dictionary<string, int> { ["P1P1"] = 1 };
            var flying = Soldier(5); flying.keywords = new List<string> { "Flying" };
            var theirs = Soldier(6); theirs.controllerId = 2;
            var hurt = Soldier(7); hurt.damage = 1;
            var fresh = Soldier(8); fresh.summoningSick = true;
            var piles = Pile(new[] { Soldier(1), tapped, pumped, countered, flying, theirs, hurt, fresh, Soldier(9) });
            Assert.AreEqual(8, piles.Count);
            Assert.AreEqual(new[] { 1, 9 }, piles[0].Select(c => c.id).ToArray());
        }

        [Test]
        public void CardsWithAttachmentsOrAttachedStayAlone()
        {
            var aura = Soldier(3); aura.attachedToId = 1;
            var piles = Pile(new[] { Soldier(1), Soldier(2), aura, Soldier(4) }, new HashSet<int> { 1 });
            Assert.AreEqual(3, piles.Count, "the host and the attached card stand alone; 2 and 4 pile");
            Assert.AreEqual(new[] { 2, 4 }, piles.Single(p => p.Count == 2).Select(c => c.id).ToArray());
        }

        [Test]
        public void TableStateSeparatesPiles()
        {
            var cards = new[] { Soldier(1), Soldier(2), Soldier(3) };
            var piles = BoardGroups.Piles(cards, c => c.token, c => c.id == 2 ? "Chosen" : "Selectable", new HashSet<int>());
            Assert.AreEqual(2, piles.Count, "a chosen target leaves the pile so the next click picks another");
        }

        [Test]
        public void IneligibleAndHiddenCardsNeverPile()
        {
            var a = Soldier(1); a.token = false;
            var b = Soldier(2); b.token = false;
            var down1 = Soldier(3); down1.faceDown = true;
            var down2 = Soldier(4); down2.faceDown = true;
            Assert.AreEqual(4, Pile(new[] { a, b, down1, down2 }).Count);
        }
    }
}
