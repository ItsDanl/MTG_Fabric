using System;
using System.Collections.Generic;
using System.Linq;
using MTGFabric.Campaign;
using NUnit.Framework;

namespace MTGFabric.Tests
{
    public class CampaignRoomTests
    {
        /// <summary>Two humans and one AI ally standing on a node of the given kind.</summary>
        static RunState At(string kind)
        {
            var run = new RunState { status = RunState.Status.Map };
            run.heroes.Add(new Hero { id = "ana", name = "Ana", hp = 4, maxHp = 10 });
            run.heroes.Add(new Hero { id = "ben", name = "Ben", hp = 9, maxHp = 10 });
            run.heroes.Add(new Hero { id = "ai1", name = "Ally", ai = true, hp = 2, maxHp = 10 });
            run.hand.Add(new Encounter { id = 1, kind = kind });
            CampaignRules.MoveTo(run, 1);
            Rooms.Enter(run, new Random(1));
            return run;
        }

        [Test]
        public void CampfireRestsOrTrains_TeamMovesOnWhenEveryoneChose()
        {
            var run = At(Encounter.Kinds.Campfire);
            Assert.AreEqual(RunState.Status.Room, run.status);
            Assert.AreEqual(6, run.Hero("ai1").hp, "AI allies rest by themselves");
            Assert.IsFalse(run.choices.ContainsKey("ai1"));

            Assert.IsTrue(Rooms.Choose(run, "ana", "rest", new Random(1)));
            Assert.AreEqual(8, run.Hero("ana").hp);
            Assert.IsFalse(Rooms.Choose(run, "ana", "train", new Random(1)), "one choice per hero");
            Assert.AreEqual(RunState.Status.Room, run.status, "still waiting for Ben");

            Assert.IsTrue(Rooms.Choose(run, "ben", "train", new Random(1)));
            Assert.AreEqual(11, run.Hero("ben").maxHp);
            Assert.AreEqual(10, run.Hero("ben").hp);
            Assert.AreEqual(RunState.Status.Map, run.status);
        }

        [Test]
        public void ShopSellsCardsEquipmentAndHealingForTheBuyersGold()
        {
            var run = At(Encounter.Kinds.Battle);
            Rooms.OpenShop(run);
            Assert.IsTrue(Rooms.IsShop(run));
            run.Hero("ana").gold = 100;
            run.shelves["Instants"] = new List<string> { "Llanowar Elves", "Giant Growth" };
            Assert.IsFalse(Rooms.Buy(run, "ben", "Giant Growth"), "Ben has no gold of his own");
            Assert.IsTrue(Rooms.Buy(run, "ana", "Giant Growth"));
            Assert.AreEqual(100 - Rooms.CardPrice(run, "Giant Growth"), run.Hero("ana").gold);
            CollectionAssert.Contains(run.Hero("ana").cards, "Giant Growth", "the buyer's own card (they can share it)");
            Assert.IsFalse(Rooms.Buy(run, "ben", "Giant Growth"), "sold: one shelf for the team");
            Assert.AreEqual(Rooms.SoldPrefix + "Giant Growth", run.shelves["Instants"][1]);

            var armor = new Item { name = "Iron Armor", slot = "Body", price = 30, maxHp = 2 };
            var better = new Item { name = "Steel Armor", slot = "Body", price = 60, maxHp = 3 };
            run.shopItems.AddRange(new[] { armor.name, better.name });
            Assert.IsTrue(Rooms.BuyItem(run, "ana", armor, null));
            CollectionAssert.Contains(run.Hero("ana").gear, "Iron Armor", "bought gear goes to the hero's gear");
            Assert.AreEqual(10, run.Hero("ana").maxHp, "not worn yet");
            Assert.IsTrue(CampaignRules.Equip(run, "ana", "Iron Armor", null));
            Assert.AreEqual(12, run.Hero("ana").maxHp);
            Assert.AreEqual(6, run.Hero("ana").hp);
            Assert.IsFalse(Rooms.BuyItem(run, "ana", better, null), "not enough gold left (58 of 60)");

            int gold = run.Hero("ana").gold;
            Assert.IsTrue(Rooms.Choose(run, "ana", "reroll", new Random(1)));
            Assert.AreEqual(gold - 10, run.Hero("ana").gold, "whoever rerolls pays");
            Assert.IsEmpty(run.shelves, "the host stocks every stall again");
            Assert.AreEqual(15, Rooms.RerollCost(run), "each reroll costs more");

            Assert.IsTrue(Rooms.Choose(run, "ana", "leave", new Random(1)));
            Assert.AreEqual(RunState.Status.Room, run.status, "Ben is still shopping");
            Assert.IsTrue(Rooms.Choose(run, "ben", "leave", new Random(1)));
            Assert.AreEqual(RunState.Status.Map, run.status);
        }

        [Test]
        public void DeckBuildingMovesCardsBetweenDeckOwnCardsAndShared()
        {
            var run = At(Encounter.Kinds.Campfire);
            var ana = run.Hero("ana");
            for (int i = 0; i < 40; i++) ana.deck.Add("Swamp");
            run.inventory.Add("Duress");
            Assert.IsFalse(CampaignRules.TakeCard(run, "ana", "Duress"), "the deck is full (40)");
            Assert.IsTrue(CampaignRules.ReturnCard(run, "ana", "Swamp"));
            CollectionAssert.AreEqual(new[] { "Swamp" }, ana.cards, "back into Ana's own cards");
            Assert.IsTrue(CampaignRules.TakeCard(run, "ana", "Duress"), "straight from the shared cards");
            CollectionAssert.Contains(ana.deck, "Duress");
            Assert.IsFalse(CampaignRules.TakeCard(run, "ben", "Swamp"), "Ana's own card: not Ben's to take");
            Assert.IsTrue(CampaignRules.Share(run, "ana", CampaignRules.Kinds.Card, "Swamp", null));
            Assert.IsTrue(CampaignRules.Grab(run, "ben", CampaignRules.Kinds.Card, "Swamp", null), "shared: anyone can grab it");
            CollectionAssert.AreEqual(new[] { "Swamp" }, run.Hero("ben").cards);
            ana.items.Add("Satchel");
            Assert.AreEqual(45, CampaignRules.DeckLimit(ana));
        }

        [Test]
        public void AHeroWithABadDeckCantVote()
        {
            var run = new RunState { status = RunState.Status.Map };
            run.heroes.Add(new Hero { id = "ana", hp = 10, maxHp = 10 });
            for (int i = 0; i < 39; i++) run.Hero("ana").deck.Add("Swamp");
            run.hand.Add(new Encounter { id = 1, kind = Encounter.Kinds.Battle });
            Assert.IsFalse(CampaignRules.Vote(run, "ana", 1));
            run.Hero("ana").deck.Add("Swamp");
            Assert.IsTrue(CampaignRules.Vote(run, "ana", 1));
        }

        [Test]
        public void NewEquipmentReplacesTheSameSlot()
        {
            var hero = new Hero { hp = 10, maxHp = 10 }; // these numbers were set for 10-health heroes
            var iron = new Item { name = "Iron Armor", slot = "Body", maxHp = 2 };
            var dark = new Item { name = "Dark Armor", slot = "Body", maxHp = -2 };
            Items.Equip(hero, iron, null);
            Assert.AreEqual(12, hero.maxHp);
            Assert.AreEqual(12, hero.hp);
            Items.Equip(hero, dark, null);
            CollectionAssert.AreEqual(new[] { "Dark Armor" }, hero.items);
            Assert.AreEqual(8, hero.maxHp, "the old +2 goes, the new -2 comes");
            Assert.AreEqual(8, hero.hp);
        }

        [Test]
        public void EventsOfferTheirOwnChoices()
        {
            var run = At(Encounter.Kinds.Event);
            Assert.IsNotNull(run.eventId);
            CollectionAssert.AreEqual(Rooms.Events[run.eventId].options, run.choices["ana"]);
            foreach (string id in run.choices["ana"].Where(o => o != "leave")) Assert.IsNotEmpty(Rooms.Option(id).about);
        }

        [Test]
        public void ALeftHeroCanComeBackToTheShopWhileItIsOpen()
        {
            var run = At(Encounter.Kinds.Battle);
            Rooms.OpenShop(run);
            Assert.IsTrue(Rooms.Choose(run, "ana", "leave", new Random(1)));
            Assert.IsFalse(run.choices.ContainsKey("ana"));
            Assert.IsTrue(Rooms.Choose(run, "ana", "back", new Random(1)), "Ben is still shopping: Ana can go back in");
            CollectionAssert.Contains(run.choices["ana"], "leave");
            Assert.IsFalse(Rooms.Choose(run, "ana", "back", new Random(1)), "already in the shop");
            Assert.IsFalse(Rooms.Choose(run, "ai1", "back", new Random(1)), "AI allies don't shop");

            Assert.IsTrue(Rooms.Choose(run, "ana", "leave", new Random(1)));
            Assert.IsTrue(Rooms.Choose(run, "ben", "leave", new Random(1)));
            Assert.AreEqual(RunState.Status.Map, run.status, "everyone left: the shop closes and the vote starts");
            Assert.IsFalse(Rooms.Choose(run, "ana", "back", new Random(1)), "the shop is closed");
        }

        [Test]
        public void AnAllyAtFullHealthTrainsInstead()
        {
            var run = new RunState { status = RunState.Status.Map };
            run.heroes.Add(new Hero { id = "ana", name = "Ana", hp = 4, maxHp = 10 });
            run.heroes.Add(new Hero { id = "ai1", name = "Ally", ai = true, hp = 10, maxHp = 10 });
            run.hand.Add(new Encounter { id = 1, kind = Encounter.Kinds.Campfire });
            CampaignRules.MoveTo(run, 1);
            Rooms.Enter(run, new Random(1));
            Assert.AreEqual(10 + Rooms.TrainMaxHp, run.Hero("ai1").maxHp);
            Assert.AreEqual(10 + Rooms.TrainMaxHp, run.Hero("ai1").hp);
        }

        [Test]
        public void BloodAltarNeverKills()
        {
            var run = At(Encounter.Kinds.Event);
            run.eventId = "altar";
            run.choices["ana"] = new List<string>(Rooms.Events["altar"].options);
            run.Hero("ana").hp = 2;
            Assert.IsTrue(Rooms.Choose(run, "ana", "altar.offer", new Random(1)));
            Assert.AreEqual(1, run.Hero("ana").hp);
            Assert.AreEqual(30, run.Hero("ana").gold);
        }

        [Test]
        public void AnEventCardOpensTheEventItShows()
        {
            var run = new RunState { status = RunState.Status.Map };
            run.heroes.Add(new Hero { id = "ana", hp = 10, maxHp = 10 });
            run.hand.Add(new Encounter { id = 1, kind = Encounter.Kinds.Event, eventId = "seer" });
            CampaignRules.MoveTo(run, 1);
            Rooms.Enter(run, new Random(5));
            Assert.AreEqual("seer", run.eventId);
        }

        [Test]
        public void NewEventsDoWhatTheySay()
        {
            var run = At(Encounter.Kinds.Event);
            void Open(string ev) { run.status = RunState.Status.Room; run.eventId = ev; run.choices["ana"] = new List<string>(Rooms.Events[ev].options); run.choices["ben"] = new List<string>(Rooms.Events[ev].options); }

            Open("hoard");
            Assert.IsTrue(Rooms.Choose(run, "ana", "hoard.take", new Random(1)));
            Assert.IsTrue(Rooms.Choose(run, "ben", "hoard.take", new Random(1)));
            Assert.AreEqual(Rooms.HoardGold, run.Hero("ana").gold, "each hero fills their own pockets");
            Assert.AreEqual(Rooms.HoardGold, run.Hero("ben").gold);
            Assert.AreEqual(2 * Rooms.HoardCurse, run.curse, "each hero who takes gold adds to the curse");

            Open("seer");
            Assert.IsTrue(Rooms.Choose(run, "ana", "seer.read", new Random(1)));
            Assert.AreEqual(1, run.foresight);
            Assert.IsFalse(Rooms.CanChoose(run, run.Hero("ben"), "seer.read"), "one reading is enough");

            Open("armory");
            var items = new List<Item> { new Item { name = "Iron Armor", slot = "Body", maxHp = 2, price = 50 } };
            run.Hero("ana").hp = 2;
            Assert.IsTrue(Rooms.Choose(run, "ana", "armory.take", new Random(1), items, null));
            CollectionAssert.Contains(run.Hero("ana").gear, "Iron Armor", "found gear goes to the hero's gear");
            Assert.AreEqual(1, run.Hero("ana").hp, "-2 HP: never below 1");

            Open("sparring");
            int max = run.Hero("ben").maxHp;
            Assert.IsTrue(Rooms.Choose(run, "ben", "sparring.fight", new Random(1)));
            Assert.AreEqual(max + 2, run.Hero("ben").maxHp);
        }

        [Test]
        public void EveryEventOptionIsExplained()
        {
            foreach (var ev in Rooms.Events)
                foreach (string o in ev.Value.options.Where(o => o != "leave"))
                    Assert.IsNotEmpty(Rooms.Option(o).about, ev.Key + ": " + o);
        }
    }
}
