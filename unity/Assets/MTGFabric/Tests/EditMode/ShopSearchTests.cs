using System.Collections.Generic;
using MTGFabric.Campaign;
using NUnit.Framework;

namespace MTGFabric.Tests
{
    public class ShopSearchTests
    {
        RunState run;
        Hero me, friend;
        Item item;

        [SetUp]
        public void SetUp()
        {
            me = new Hero { id = "me", gold = 40 };
            friend = new Hero { id = "friend", gold = 3 };
            item = new Item { name = "Test Hunter's Pendant", slot = "Neck", about = "Start each fight with a Beast.", price = 50 };
            run = new RunState { status = RunState.Status.Room, room = Encounter.Kinds.Shop, current = new Encounter { id = 27 } };
            run.heroes.Add(me);
            run.heroes.Add(friend);
            run.choices[me.id] = new List<string> { "leave" };
            run.choices[friend.id] = new List<string> { "leave" };
            run.shopItems.Add(item.name);
            run.shop.discountPercent = 20;
        }

        [Test]
        public void MatchesAllTermsAcrossVisibleLocalFieldsWithoutCaseOrOrder()
        {
            var search = new ShopSearch("BEAST\tpendant  neck");
            Assert.IsTrue(search.MatchesItem(item));
            Assert.IsFalse(search.Matches("Beast Pendant", "Body", "Haste"));
            Assert.IsFalse(new ShopSearch("pendant dragons").MatchesItem(item));
            Assert.IsFalse(search.MatchesItem(null));
            Assert.IsTrue(new ShopSearch("  \t ").Matches("Anything", null));
            Assert.IsTrue(new ShopSearch("forest").Matches("Forest", null, null), "name search is available offline");
            Assert.IsTrue(new ShopSearch("draw instant").Matches("Opt", "Instant", "Draw a card."));
        }

        [Test]
        public void SoldStockKeepsItsNameAndCanStillBeFound()
        {
            Assert.IsTrue(ShopSearch.TryReadEntry("sold:Opt", out string soldName, out bool sold));
            Assert.AreEqual("Opt", soldName);
            Assert.IsTrue(sold);
            Assert.IsTrue(new ShopSearch("OPT").Matches(soldName));
            Assert.IsTrue(ShopSearch.TryReadEntry("Opt", out string name, out sold));
            Assert.AreEqual("Opt", name);
            Assert.IsFalse(sold);
            Assert.IsFalse(ShopSearch.TryReadEntry(null, out _, out _));
            Assert.IsFalse(ShopSearch.TryReadEntry("sold: ", out _, out _));
        }

        [Test]
        public void InspectUsesTheHostPriceAndOnlyTheBuyersGoldWithoutMutatingState()
        {
            Assert.IsTrue(ShopSearch.TryEquipmentOffer(run, me.id, item, out var mine));
            Assert.IsTrue(ShopSearch.TryEquipmentOffer(run, friend.id, item, out var theirs));
            Assert.AreEqual(Rooms.ItemPrice(run, item), mine.Price);
            Assert.AreEqual(40, mine.Price);
            Assert.AreEqual(40, mine.Gold);
            Assert.AreEqual(3, theirs.Gold);
            Assert.IsTrue(mine.CanBuy);
            Assert.IsFalse(theirs.CanBuy);
            Assert.IsFalse(theirs.IsStillBuyable(run, me.id, item));
            Assert.AreEqual(40, me.gold);
            Assert.AreEqual(3, friend.gold);
            Assert.AreEqual(new[] { item.name }, run.shopItems);
            Assert.IsEmpty(me.gear);
            Assert.IsEmpty(friend.gear);
            Assert.AreEqual(0, run.stats.itemsBought);
        }

        [Test]
        public void RerollChangedPriceLeavingOrAFreshRoomInvalidatesTheDisplayedQuote()
        {
            Assert.IsTrue(ShopSearch.TryEquipmentOffer(run, me.id, item, out var offer));
            Assert.IsTrue(offer.IsStillBuyable(run, me.id, item));
            run.rerolls++;
            Assert.IsFalse(offer.IsStillBuyable(run, me.id, item));
            run.rerolls--;
            run.current.id++;
            Assert.IsFalse(offer.IsStillBuyable(run, me.id, item));
            run.current.id--;
            run.shop.discountPercent = 30;
            Assert.IsFalse(offer.IsStillBuyable(run, me.id, item));
            run.shop.discountPercent = 20;
            me.gold--;
            Assert.IsFalse(offer.IsStillBuyable(run, me.id, item));
            me.gold++;
            run.choices.Remove(me.id);
            Assert.IsFalse(ShopSearch.TryEquipmentOffer(run, me.id, item, out _));
            Assert.IsFalse(offer.IsStillBuyable(run, me.id, item));
        }

        [Test]
        public void TheHostStillAppliesAndRechecksStockAndGold()
        {
            Assert.IsTrue(ShopSearch.TryEquipmentOffer(run, me.id, item, out var first));
            Assert.IsFalse(Rooms.BuyItem(run, friend.id, item, null));
            Assert.IsTrue(Rooms.BuyItem(run, me.id, item, null));
            Assert.AreEqual(0, me.gold);
            Assert.AreEqual(new[] { item.name }, me.gear);
            Assert.AreEqual(1, run.stats.itemsBought);
            Assert.IsTrue(ShopSearch.TryEquipmentOffer(run, me.id, item, out var after));
            Assert.IsTrue(after.Sold);
            Assert.IsFalse(after.CanBuy);
            Assert.IsFalse(first.IsStillBuyable(run, me.id, item));
            friend.gold = 100;
            Assert.IsFalse(Rooms.BuyItem(run, friend.id, item, null), "no duplicate when the other shopper gets there first");
            Assert.AreEqual(100, friend.gold);
            Assert.IsEmpty(friend.gear);
        }

        [Test]
        public void InspectingAnOldSaveDoesNotWriteDefaultShopRules()
        {
            run.shop = null;
            Assert.IsTrue(ShopSearch.TryEquipmentOffer(run, me.id, item, out var quote));
            Assert.AreEqual(50, quote.Price);
            Assert.IsNull(run.shop);
            run.shopItems.Clear();
            Assert.IsFalse(ShopSearch.TryEquipmentOffer(run, me.id, item, out _));
            run.room = Encounter.Kinds.Campfire;
            Assert.IsFalse(ShopSearch.TryEquipmentOffer(run, me.id, item, out _));
        }
    }
}
