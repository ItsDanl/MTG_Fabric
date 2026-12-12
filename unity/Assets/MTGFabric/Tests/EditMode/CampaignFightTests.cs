using System.Collections.Generic;
using System.IO;
using System.Linq;
using MTGFabric.Campaign;
using NUnit.Framework;

namespace MTGFabric.Tests
{
    public class CampaignFightTests
    {
        internal static string ContentRoot
        {
            get
            {
                // Outside Unity (a plain .NET test run) Application.dataPath isn't there: MTGFABRIC_CONTENT points at content/.
                try { return Path.GetFullPath(Path.Combine(UnityEngine.Application.dataPath, "..", "..", "content")); }
                catch (System.Exception) { return System.Environment.GetEnvironmentVariable("MTGFABRIC_CONTENT"); }
            }
        }

        [Test]
        public void TheFirstFightIsARivalWithAStarterDeck()
        {
            var roster = Enemies.Load(ContentRoot);
            var starters = DeckFile.Starters(ContentRoot);
            for (int seed = 1; seed <= 20; seed++)
            {
                var run = new RunState { seed = seed, status = RunState.Status.Map };
                run.heroes.Add(new Hero { id = "ana", starterDeck = "Adventure - Low Green" });
                EncounterDeck.Deal(run, roster, ContentRoot); // floor 1 is always a fight floor
                var fights = run.hand.Where(n => n.kind == Encounter.Kinds.Battle).ToList();
                Assert.IsNotEmpty(fights);
                foreach (var n in fights)
                {
                    StringAssert.StartsWith("starters/", n.deck, "the first fight uses a starter deck");
                    Assert.IsTrue(File.Exists(Path.Combine(ContentRoot, "campaign", n.deck)), n.deck);
                    StringAssert.DoesNotContain("Low Green", n.deck, "never the deck a hero is playing");
                    StringAssert.StartsWith("Rival ", n.enemy);
                    Assert.That(n.life, Is.InRange(8, 14));
                    Assert.IsNotEmpty(n.colors);
                }
                CollectionAssert.AllItemsAreUnique(fights.Select(n => n.deck), "a different rival on each card");

                // Once the team has fought, enemies come from the roster again.
                run.path.Add(fights[0]);
                run.floor = 1;
                EncounterDeck.Deal(run, roster, ContentRoot);
                Assert.IsTrue(run.hand.Where(n => n.IsFight).All(n => !n.deck.StartsWith("starters/")));
            }
            Assert.Greater(starters.Count, 10);
        }

        [Test]
        public void EveryFightCardGetsAnEnemyOfItsTier()
        {
            var roster = Enemies.Load(ContentRoot);
            Assert.Greater(roster.Count, 100, "content/campaign/enemies.json (tools/import-campaign-content.py)");
            for (int seed = 1; seed <= 20; seed++)
            {
                var run = new RunState { seed = seed, status = RunState.Status.Map };
                run.heroes.Add(new Hero { id = "ana" });
                for (run.floor = 0; run.floor <= Balance.Floors; run.floor++)
                {
                    EncounterDeck.Deal(run, roster, ContentRoot);
                    foreach (var n in run.hand.Where(n => n.IsFight))
                    {
                        if (n.deck.StartsWith("starters/")) continue; // the first fight's rival (its own test below)
                        var e = roster.First(x => x.name == n.enemy);
                        Assert.IsTrue(File.Exists(Path.Combine(ContentRoot, "campaign", n.deck)), e.name + ": deck missing");
                        Assert.AreEqual(Balance.Emblems(n.kind), n.emblems.Count);
                        Assert.Greater(n.life, 0);
                        if (n.kind == Encounter.Kinds.Boss) Assert.IsTrue(e.boss, n.enemy + " should be a boss");
                        if (n.kind == Encounter.Kinds.Battle && run.floor < 4) Assert.LessOrEqual(e.life, 15, n.enemy + " is too tough this early");
                    }
                    Assert.IsTrue(run.hand.Where(n => !n.IsFight).All(n => n.enemy == null));
                    Assert.IsTrue(run.hand.All(n => n.art != null), "every card has art: " + string.Join(", ", run.hand.Where(n => n.art == null).Select(n => n.kind)));
                }
            }
        }

        [Test]
        public void EmblemsHaveRulesText()
        {
            foreach (string emblem in CampaignFight.Emblems)
                Assert.IsNotEmpty(CampaignFight.EmblemText(ContentRoot, emblem), emblem);
        }

        [Test]
        public void FightSeatsEveryHeroWithTheirHpAndTheEnemyOnTheOtherTeam()
        {
            var run = new RunState { seed = 3, status = RunState.Status.Map };
            run.heroes.Add(new Hero { id = "ana", name = "Ana", hp = 0, deck = Enumerable.Repeat("Forest", 40).ToList() });
            run.heroes.Add(new Hero { id = "bot", name = "Bot", ai = true, hp = 7, deck = Enumerable.Repeat("Swamp", 40).ToList() });
            EncounterDeck.Deal(run, Enemies.Load(ContentRoot), ContentRoot);
            CampaignRules.MoveTo(run, run.hand[0].id);
            run.curse = 4;
            var setup = CampaignFight.Build(run, ContentRoot, Path.Combine(Path.GetTempPath(), "mtgfabric-test-decks"));
            Assert.AreEqual("Campaign", setup.mode);
            Assert.AreEqual("normal", setup.turns, "heroes take their turns one by one");
            var ana = setup.seats[0];
            Assert.IsTrue(ana.human);
            Assert.AreEqual("ana", ana.claim);
            Assert.AreEqual(1, ana.life, "a hero who fell last fight starts at 1");
            Assert.IsTrue(File.ReadAllText(ana.deck).Contains("40 Forest"));
            Assert.IsFalse(setup.seats[1].human, "AI allies are AI seats");
            Assert.AreEqual(7, setup.seats[1].life);
            var enemy = setup.seats[2];
            Assert.AreEqual(2, enemy.team);
            Assert.AreEqual(run.Current.enemy, enemy.name);
            Assert.AreEqual(run.Current.life + 4, enemy.life, "the card's life, plus the Cursed Hoard");
            Assert.AreEqual(Path.GetFileName(run.Current.deck), Path.GetFileName(enemy.deck), "the deck the card was dealt with");
            Assert.IsEmpty(enemy.emblems, "plain battles have no emblems");
        }

        [Test]
        public void RewardsGoToTheTeamInventoryThenBackToTheMap()
        {
            var run = new RunState { status = RunState.Status.Reward };
            run.rewards["ana"] = new List<string> { "Llanowar Elves", "Duress", "Shock" };
            run.rewards["ben"] = new List<string> { "Opt" };
            Assert.IsFalse(CampaignRules.PickReward(run, "ana", "Lightning Bolt"), "only offered cards");
            Assert.IsTrue(CampaignRules.PickReward(run, "ana", "Duress"));
            Assert.AreEqual(RunState.Status.Reward, run.status, "Ben is still choosing");
            Assert.IsTrue(CampaignRules.PickReward(run, "ben", null)); // skip
            CollectionAssert.AreEqual(new[] { "Duress" }, run.inventory);
            Assert.AreEqual(RunState.Status.Map, run.status);
        }
    }
}
