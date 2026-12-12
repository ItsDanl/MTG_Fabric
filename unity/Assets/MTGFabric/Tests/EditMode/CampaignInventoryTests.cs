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
        public void EveryHeroStartsWithThreePacks_GivenAsTheyArrive()
        {
            var run = Run();
            CampaignRules.OweStarterPacks(run);
            Assert.AreEqual(3, run.Hero("ana").packsOwed);
            Assert.AreEqual(3, run.Hero("ai").packsOwed, "AI allies get packs too (AllyBrain opens them)");
            Assert.AreEqual(9, CampaignRules.PacksOwed(run));

            var made = Enumerable.Range(1, 4).Select(i => new Pack { id = "p" + i }).ToList();
            Assert.AreEqual(4, CampaignRules.DeliverOwedPacks(run, made));
            Assert.AreEqual(3, run.Hero("ana").packs.Count);
            Assert.AreEqual(1, run.Hero("ben").packs.Count, "Forge made only 4 so far: Ben gets the rest later");
            Assert.AreEqual(2, run.Hero("ben").packsOwed);
            Assert.IsEmpty(made);

            var more = Enumerable.Range(5, 6).Select(i => new Pack { id = "p" + i }).ToList();
            Assert.AreEqual(5, CampaignRules.DeliverOwedPacks(run, more));
            Assert.AreEqual(3, run.Hero("ben").packs.Count);
            Assert.AreEqual(3, run.Hero("ai").packs.Count);
            Assert.AreEqual(1, more.Count, "a spare pack stays ready for the next win");
            Assert.AreEqual(0, CampaignRules.PacksOwed(run));
        }

        [Test]
        public void EveryHeroGetsAPackAndOpensItIntoTheirOwnCards()
        {
            var run = Run();
            CampaignRules.GivePacks(run, new[] { Pack("p1"), Pack("p2"), Pack("p3") });
            Assert.AreEqual(1, run.Hero("ana").packs.Count);
            Assert.AreEqual(1, run.Hero("ben").packs.Count);
            Assert.AreEqual(1, run.Hero("ai").packs.Count, "AI allies get a pack too");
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
            CollectionAssert.Contains(run.Hero("ben").gear, "Test Armor", "grabbed gear goes to the hero's gear");
            Assert.IsEmpty(run.teamItems);
            Assert.IsTrue(CampaignRules.Equip(run, "ben", "Test Armor", null));
            Assert.AreEqual(CampaignRules.StartingMaxHp + 2, run.Hero("ben").maxHp);
        }

        [Test]
        public void GearIsEquippedAndUnequippedAndNeverHeals()
        {
            var run = Run();
            var ana = run.Hero("ana");
            ana.hp = ana.maxHp = 10;
            var iron = new Item { name = "Gear Iron", slot = "Body", maxHp = 2 };
            var steel = new Item { name = "Gear Steel", slot = "Body", maxHp = 3 };
            Items.Remember(iron);
            Items.Remember(steel);
            ana.gear.AddRange(new[] { iron.name, steel.name });

            Assert.IsTrue(CampaignRules.Equip(run, "ana", iron.name, null));
            CollectionAssert.AreEqual(new[] { iron.name }, ana.items);
            Assert.AreEqual(12, ana.maxHp);
            ana.hp = 5; // hurt

            Assert.IsTrue(CampaignRules.Equip(run, "ana", steel.name, null), "same slot: swaps");
            CollectionAssert.AreEqual(new[] { steel.name }, ana.items);
            CollectionAssert.Contains(ana.gear, iron.name, "the old piece goes back to the gear");
            Assert.AreEqual(13, ana.maxHp);
            Assert.AreEqual(6, ana.hp, "-2 for iron, +3 for steel");

            Assert.IsTrue(CampaignRules.Unequip(run, "ana", steel.name, null));
            Assert.AreEqual(10, ana.maxHp);
            Assert.AreEqual(3, ana.hp);
            for (int i = 0; i < 3; i++) // swapping back and forth never heals
            {
                Assert.IsTrue(CampaignRules.Equip(run, "ana", steel.name, null));
                Assert.IsTrue(CampaignRules.Unequip(run, "ana", steel.name, null));
            }
            Assert.AreEqual(3, ana.hp);
            Assert.IsFalse(CampaignRules.Equip(run, "ana", "Not Mine", null));

            Assert.IsTrue(CampaignRules.Share(run, "ana", CampaignRules.Kinds.Item, iron.name, null), "gear can be shared");
            CollectionAssert.DoesNotContain(ana.gear, iron.name);
            CollectionAssert.Contains(run.teamItems, iron.name);
        }

        [Test]
        public void ShopHasAStallForEveryCardType()
        {
            var keys = Rooms.Stalls.Select(s => s.key).ToList();
            CollectionAssert.AreEquivalent(new[] { "Creatures", "Instants", "Sorceries", "Artifacts", "Enchantments", "Lands", "Planeswalkers" }, keys);
            Assert.AreEqual(10, new ShopRules().cardsPerStall);
            var run = Run();
            run.status = RunState.Status.Map;
            Rooms.OpenShop(run);
            run.Hero("ana").gold = 100;
            run.shelves["Lands"] = new List<string> { "Mana Confluence" };
            run.shelves["Instants"] = new List<string> { "Shock" };
            Assert.IsTrue(Rooms.Buy(run, "ana", "Shock"), "a card on any stall can be bought");
            Assert.AreEqual(Rooms.SoldPrefix + "Shock", run.shelves["Instants"][0]);
            Assert.IsFalse(Rooms.Buy(run, "ana", "Not On A Shelf"));
        }

        [Test]
        public void ShopCardsArePricedByRarity()
        {
            var rules = new ShopRules();
            Assert.AreEqual(10, rules.CardPrice("common"));
            Assert.AreEqual(20, rules.CardPrice("uncommon"));
            Assert.AreEqual(40, rules.CardPrice("rare"));
            Assert.AreEqual(70, rules.CardPrice("mythic"));
            Assert.AreEqual(20, rules.CardPrice(null), "unknown rarity (an old save): the uncommon price");
            var rng = new System.Random(4);
            for (int i = 0; i < 200; i++)
            {
                int p = rules.CardPrice("rare", rng);
                Assert.That(p, Is.InRange(36, 44), "the wobble stays within 10%");
            }
            rules.discountPercent = 50;
            Assert.AreEqual(20, rules.CardPrice("rare"), "a sale halves every price");
            Assert.AreEqual(1, rules.Discounted(1), "never free");
        }

        [Test]
        public void StallsHoldTenCardsAndChargeTheirPrice()
        {
            var run = Run();
            run.status = RunState.Status.Map;
            Rooms.OpenShop(run);
            run.Shop.jitterPercent = 0;
            var found = Enumerable.Range(1, 25).Select(i => ("Card " + i, i <= 20 ? "common" : "mythic")).ToList();
            found.Add(("Card 1", "common")); // a duplicate is stocked once
            Rooms.Stock(run, "Instants", found, new System.Random(1));
            Assert.AreEqual(10, run.shelves["Instants"].Count);
            CollectionAssert.AllItemsAreUnique(run.shelves["Instants"]);
            Rooms.Stock(run, "Lands", new[] { ("Mana Confluence", "mythic") }, new System.Random(1));
            Assert.AreEqual(70, Rooms.CardPrice(run, "Mana Confluence"));
            run.Hero("ana").gold = 69;
            Assert.IsFalse(Rooms.Buy(run, "ana", "Mana Confluence"), "too expensive");
            run.Hero("ana").gold = 100;
            Assert.IsTrue(Rooms.Buy(run, "ana", "Mana Confluence"));
            Assert.AreEqual(30, run.Hero("ana").gold);

            run.Shop.cardsPerStall = 12; // a roguelike effect: bigger stalls
            Rooms.Stock(run, "Creatures", found, new System.Random(2));
            Assert.AreEqual(12, run.shelves["Creatures"].Count);
        }

        [Test]
        public void EquipmentShowsThreeItemsAtFirst()
        {
            var run = Run();
            var all = Enumerable.Range(1, 9).Select(i => new Item { name = "Thing " + i, slot = "Body", price = 30 }).ToList();
            Rooms.StockItems(run, all, new System.Random(3));
            Assert.AreEqual(3, run.shopItems.Count);
            run.Shop.itemsShown = 5;
            Rooms.StockItems(run, all, new System.Random(3));
            Assert.AreEqual(5, run.shopItems.Count);
            run.Shop.discountPercent = 10;
            Assert.AreEqual(27, Rooms.ItemPrice(run, all[0]));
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
