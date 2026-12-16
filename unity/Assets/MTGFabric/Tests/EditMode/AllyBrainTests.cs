using System.Collections.Generic;
using System.Linq;
using MTGFabric.Campaign;
using NUnit.Framework;

namespace MTGFabric.Tests
{
    /// <summary>AI allies keeping up: opening packs, swapping deck cards for better ones, wearing their best gear.</summary>
    public class AllyBrainTests
    {
        static RunState Run() => new RunState
        {
            status = RunState.Status.Map,
            heroes =
            {
                new Hero { id = "ana", name = "Ana" },
                new Hero
                {
                    id = "ai", name = "Ally", ai = true, starterDeck = "Adventure - Low Golgari",
                    deck = Enumerable.Repeat("Forest", 17).Concat(Enumerable.Repeat("Grizzly Bears", 23)).ToList(),
                },
            },
        };

        static Pack Pack(string id) => new Pack
        {
            id = id, set = "DMU", setName = "Dominaria United",
            cards = Enumerable.Range(0, 15).Select(i => new PackCard { name = "Card " + i, set = "DMU", number = i.ToString(), rarity = "C" }).ToList(),
        };

        [Test]
        public void AnAllyOpensAllItsPacksIntoItsOwnCards()
        {
            var run = Run();
            var ally = run.Hero("ai");
            ally.packs.Add(Pack("p1"));
            ally.packs.Add(Pack("p2"));
            Assert.AreEqual(2, AllyBrain.OpenAllPacks(run, ally));
            Assert.IsEmpty(ally.packs);
            Assert.AreEqual(30, ally.cards.Count);
            Assert.AreEqual(0, AllyBrain.OpenAllPacks(run, run.Hero("ana")), "only AI allies are run by the brain");
        }

        [Test]
        public void TheRequestHoldsColoursDeckAndPoolOnce()
        {
            var ally = Run().Hero("ai");
            ally.cards.AddRange(new[] { "Murder", "Murder", "Giant Growth" });
            var request = AllyBrain.UpgradeRequest(ally);
            Assert.AreEqual("BG", (string)request["colours"]);
            CollectionAssert.AreEquivalent(new[] { "Forest", "Grizzly Bears" }, request["deck"].Select(t => (string)t));
            CollectionAssert.AreEquivalent(new[] { "Murder", "Giant Growth" }, request["pool"].Select(t => (string)t));
            Assert.AreEqual(AllyBrain.MaxSwapsPerFight, (int)request["maxSwaps"]);
        }

        [Test]
        public void ForgesAnswerIsReadAndBadAnswersGiveNoSwaps()
        {
            var swaps = AllyBrain.ParseSwaps("{\"ok\":true,\"swaps\":[{\"out\":\"Grizzly Bears\",\"in\":\"Murder\",\"outScore\":30,\"inScore\":80}]}");
            Assert.AreEqual(1, swaps.Count);
            Assert.AreEqual("Grizzly Bears", swaps[0].cardOut);
            Assert.AreEqual("Murder", swaps[0].cardIn);
            Assert.IsEmpty(AllyBrain.ParseSwaps(null));
            Assert.IsEmpty(AllyBrain.ParseSwaps("not json"));
            Assert.IsEmpty(AllyBrain.ParseSwaps("{\"ok\":false,\"error\":\"boom\"}"));
        }

        [Test]
        public void SwapsKeepTheDeckSizeAndNothingIsLost()
        {
            var ally = Run().Hero("ai");
            ally.cards.AddRange(new[] { "Murder", "Giant Growth" });
            int made = AllyBrain.ApplySwaps(ally, new[]
            {
                new AllyBrain.Swap("Grizzly Bears", "Murder"),
                new AllyBrain.Swap("Grizzly Bears", "Giant Growth"),
                new AllyBrain.Swap("Grizzly Bears", "Lightning Bolt"), // not in its cards: skipped
            });
            Assert.AreEqual(2, made);
            Assert.AreEqual(40, ally.deck.Count);
            Assert.Contains("Murder", ally.deck);
            Assert.Contains("Giant Growth", ally.deck);
            Assert.AreEqual(21, ally.deck.Count(c => c == "Grizzly Bears"));
            CollectionAssert.AreEquivalent(new[] { "Grizzly Bears", "Grizzly Bears" }, ally.cards);
        }

        [Test]
        public void AtMostThreeSwapsAFight()
        {
            var ally = Run().Hero("ai");
            ally.cards.AddRange(Enumerable.Range(0, 5).Select(i => "Good " + i));
            var swaps = Enumerable.Range(0, 5).Select(i => new AllyBrain.Swap("Grizzly Bears", "Good " + i));
            Assert.AreEqual(AllyBrain.MaxSwapsPerFight, AllyBrain.ApplySwaps(ally, swaps));
        }

        [Test]
        public void AHumansDeckIsNeverTouched()
        {
            var ana = Run().Hero("ana");
            ana.deck.Add("Grizzly Bears");
            ana.cards.Add("Murder");
            Assert.AreEqual(0, AllyBrain.ApplySwaps(ana, new[] { new AllyBrain.Swap("Grizzly Bears", "Murder") }));
            Assert.AreEqual("Grizzly Bears", ana.deck.Single());
        }

        static List<Item> ShopItems() => new List<Item>
        {
            new Item { name = "Shelf Helm", slot = "Body", maxHp = 5, price = 30 },    // on the humans' shelf: never taken
            new Item { name = "Back Vest", slot = "Body", maxHp = 3, price = 50 },
            new Item { name = "Pricey Plate", slot = "Body", maxHp = 8, price = 500 }, // too costly
            new Item { name = "Ally Satchel", slot = "Bag", maxHp = 0, price = 5 },   // bags are skipped
        };

        [Test]
        public void AnAllyHealsWhenLowThenBuysGearFromItsOwnGold()
        {
            var run = Run();
            run.status = RunState.Status.Room;
            run.room = Encounter.Kinds.Shop;
            run.shopItems.Add("Shelf Helm");
            var ally = run.Hero("ai");
            ally.hp = 4; ally.maxHp = 20; ally.gold = 100;
            run.Hero("ana").gold = 100;

            string did = AllyBrain.Shop(run, ally, ShopItems(), null);

            StringAssert.Contains("healed 2", did);
            StringAssert.Contains("Back Vest", did);
            Assert.AreEqual(100 - 2 * Rooms.ShopHealPrice - 50, ally.gold);
            Assert.AreEqual(100, run.Hero("ana").gold, "an ally pays from its own purse only");
            CollectionAssert.AreEquivalent(new[] { "Back Vest" }, ally.items, "bought and worn");
            Assert.AreEqual(23, ally.maxHp);
            Assert.AreEqual("Shelf Helm", run.shopItems.Single(), "the humans' shelf is untouched");
        }

        [Test]
        public void AHealthyAllyWithLittleGoldSavesIt()
        {
            var run = Run();
            var ally = run.Hero("ai");
            ally.gold = 20;
            Assert.AreEqual("", AllyBrain.Shop(run, ally, ShopItems(), null));
            Assert.AreEqual(20, ally.gold);
        }

        [Test]
        public void AllyWearsItsOwnedUpgradeBeforeConsideringAWeakerPurchase()
        {
            var run = Run();
            var ally = run.Hero("ai");
            var equipped = new Item { name = "Ally Gear Test Cloth", slot = "Body", maxHp = 1 };
            var owned = new Item { name = "Ally Gear Test Plate", slot = "Body", maxHp = 5 };
            var inferior = new Item { name = "Ally Gear Test Bronze", slot = "Body", maxHp = 3, price = 30 };
            Items.Equip(ally, equipped, null);
            Items.Remember(owned);
            ally.gear.Add(owned.name);
            ally.gold = 80;

            string did = AllyBrain.Shop(run, ally, new[] { inferior }, null);

            Assert.AreEqual(80, ally.gold, "an owned upgrade makes the payment unnecessary");
            Assert.AreEqual(0, run.stats.itemsBought);
            CollectionAssert.AreEqual(new[] { owned.name }, ally.items);
            CollectionAssert.AreEqual(new[] { equipped.name }, ally.gear);
            Assert.AreEqual(CampaignRules.StartingMaxHp + owned.maxHp, ally.maxHp);
            Assert.AreEqual("equipped gear", did);
        }

        [Test]
        public void AllySavesThePurchaseForAnActualUpgradeInAnotherSlot()
        {
            var run = Run();
            var ally = run.Hero("ai");
            var owned = new Item { name = "Ally Gear Test Mail", slot = "Body", maxHp = 6 };
            var inferior = new Item { name = "Ally Gear Test Vest", slot = "Body", maxHp = 4, price = 50 };
            var upgrade = new Item { name = "Ally Gear Test Boots", slot = "Boots", maxHp = 2, price = 30 };
            Items.Remember(owned);
            ally.gear.Add(owned.name);
            ally.gold = 80;

            string did = AllyBrain.Shop(run, ally, new[] { inferior, upgrade }, null);

            Assert.AreEqual(50, ally.gold);
            Assert.AreEqual(1, run.stats.itemsBought);
            Assert.AreEqual(1, run.stats.Of(ally.id).itemsBought);
            CollectionAssert.AreEquivalent(new[] { owned.name, upgrade.name }, ally.items);
            Assert.IsEmpty(ally.gear);
            Assert.AreEqual("bought " + upgrade.name + ", equipped gear", did);
        }

        [Test]
        public void AnAllyWearsItsBestGearAndBags()
        {
            Items.Remember(new Item { name = "Test Amulet", slot = "Neck", maxHp = 2 });
            Items.Remember(new Item { name = "Test Pendant", slot = "Neck", maxHp = 4 });
            Items.Remember(new Item { name = "Test Boots", slot = "Boots", maxHp = 1 });
            Items.Remember(new Item { name = "Test Satchel", slot = "Bag", maxHp = 0 });
            var ally = Run().Hero("ai");
            ally.gear.AddRange(new[] { "Test Amulet", "Test Pendant", "Test Boots", "Test Satchel" });
            int hpBefore = ally.maxHp;

            Assert.AreEqual(3, AllyBrain.EquipBestGear(ally, null));
            CollectionAssert.AreEquivalent(new[] { "Test Pendant", "Test Boots", "Test Satchel" }, ally.items);
            CollectionAssert.AreEquivalent(new[] { "Test Amulet" }, ally.gear, "the weaker neck item stays in its gear");
            Assert.AreEqual(hpBefore + 5, ally.maxHp);
            Assert.AreEqual(0, AllyBrain.EquipBestGear(ally, null), "nothing better left");
        }
    }
}
