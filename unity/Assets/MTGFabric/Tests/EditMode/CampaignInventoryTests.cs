using System.Collections.Generic;
using System.Linq;
using MTGFabric.Campaign;
using NUnit.Framework;

namespace MTGFabric.Tests
{
    /// <summary>Personal and shared inventories: cards, unopened packs and equipment passed between heroes.</summary>
    public class CampaignInventoryTests
    {
        static RunState Run() => new RunState
        {
            status = RunState.Status.Map,
            heroes =
            {
                new Hero { id = "ana", name = "Ana" },
                new Hero { id = "ben", name = "Ben" },
                new Hero { id = "ai", name = "Ally", ai = true },
            },
        };

        static Pack Pack(string id) => new Pack
        {
            id = id, set = "DMU", setName = "Dominaria United",
            cards = Enumerable.Range(0, 15).Select(i => new PackCard { name = "Card " + i, set = "DMU", number = i.ToString(), rarity = i == 14 ? "R" : "C" }).ToList(),
        };

        [Test]
        public void EveryHumanHeroGetsAPackAndOpensItIntoTheirOwnCards()
        {
            var run = Run();
            CampaignRules.GivePacks(run, new[] { Pack("p1"), Pack("p2"), Pack("p3") });
            Assert.AreEqual(1, run.Hero("ana").packs.Count);
            Assert.AreEqual(1, run.Hero("ben").packs.Count);
            Assert.IsEmpty(run.Hero("ai").packs, "AI allies get no pack");
            Assert.IsTrue(CampaignRules.OpenPack(run, "ana", "p1"));
            Assert.AreEqual(15, run.Hero("ana").cards.Count);
            Assert.IsEmpty(run.Hero("ana").packs);
            Assert.IsFalse(CampaignRules.OpenPack(run, "ana", "p2"), "Ben's pack, not Ana's");
        }

        [Test]
        public void PacksCanBeSharedUnopened()
        {
            var run = Run();
            run.Hero("ana").packs.Add(Pack("p1"));
            Assert.IsTrue(CampaignRules.Share(run, "ana", CampaignRules.Kinds.Pack, "p1", null));
            Assert.AreEqual("p1", run.sharedPacks.Single().id);
            Assert.IsTrue(CampaignRules.Grab(run, "ben", CampaignRules.Kinds.Pack, "p1", null));
            Assert.IsTrue(CampaignRules.OpenPack(run, "ben", "p1"));
            Assert.AreEqual(15, run.Hero("ben").cards.Count);
        }

        [Test]
        public void SharingEquipmentTakesItsLifeWith()
        {
            var run = Run();
            var ana = run.Hero("ana");
            var armor = new Item { name = "Test Armor", slot = "Body", maxHp = 2 };
            Items.Equip(ana, armor, null);
            Assert.AreEqual(CampaignRules.StartingMaxHp + 2, ana.maxHp);
            Assert.IsTrue(CampaignRules.Share(run, "ana", CampaignRules.Kinds.Item, "Test Armor", null));
            Assert.AreEqual(CampaignRules.StartingMaxHp, ana.maxHp);
            CollectionAssert.Contains(run.teamItems, "Test Armor");
            Assert.IsTrue(CampaignRules.Grab(run, "ben", CampaignRules.Kinds.Item, "Test Armor", null));
            Assert.AreEqual(CampaignRules.StartingMaxHp + 2, run.Hero("ben").maxHp);
            Assert.IsEmpty(run.teamItems);
        }

        [Test]
        public void NothingMovesDuringAFight()
        {
            var run = Run();
            run.status = RunState.Status.Fight;
            run.Hero("ana").cards.Add("Opt");
            Assert.IsFalse(CampaignRules.Share(run, "ana", CampaignRules.Kinds.Card, "Opt", null));
            run.Hero("ana").packs.Add(Pack("p1"));
            Assert.IsTrue(CampaignRules.OpenPack(run, "ana", "p1"), "packs can be opened any time");
        }
    }
}
