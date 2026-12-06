using System.Collections.Generic;
using System.IO;
using System.Linq;
using MTGFabric.Campaign;
using NUnit.Framework;

namespace MTGFabric.Tests
{
    public class CampaignFightTests
    {
        static string ContentRoot => Path.GetFullPath(Path.Combine(UnityEngine.Application.dataPath, "..", "..", "content"));

        [Test]
        public void EveryFightNodeGetsAnEnemyOfItsTier()
        {
            var roster = Enemies.Load(ContentRoot);
            Assert.Greater(roster.Count, 100, "content/campaign/enemies.json (tools/import-campaign-content.py)");
            var map = MapGenerator.Generate(7);
            Enemies.Assign(map, roster, 7);
            foreach (var n in map.nodes.Where(n => n.IsFight))
            {
                var e = roster.First(x => x.name == n.enemy);
                Assert.IsTrue(e.decks.All(d => File.Exists(Path.Combine(ContentRoot, "campaign", d))), e.name + ": deck missing");
                if (n.kind == MapNode.Kinds.Boss) Assert.IsTrue(e.boss, n.enemy + " should be a boss");
                if (n.kind == MapNode.Kinds.Battle && n.row < 4) Assert.LessOrEqual(e.life, 15, n.enemy + " is too tough this early");
            }
            Assert.IsTrue(map.nodes.Where(n => !n.IsFight).All(n => n.enemy == null));
        }

        [Test]
        public void FightSeatsEveryHeroWithTheirHpAndTheEnemyOnTheOtherTeam()
        {
            var run = new RunState { seed = 3, status = RunState.Status.Map };
            run.heroes.Add(new Hero { id = "ana", name = "Ana", hp = 0, deck = Enumerable.Repeat("Forest", 40).ToList() });
            run.heroes.Add(new Hero { id = "bot", name = "Bot", ai = true, hp = 7, deck = Enumerable.Repeat("Swamp", 40).ToList() });
            run.map = MapGenerator.Generate(3);
            Enemies.Assign(run.map, Enemies.Load(ContentRoot), 3);
            CampaignRules.MoveTo(run, run.map.nodes.First(n => n.row == 0).id);
            var setup = CampaignFight.Build(run, ContentRoot, Path.Combine(Path.GetTempPath(), "mtgfabric-test-decks"));
            Assert.AreEqual("Campaign", setup.mode);
            Assert.AreEqual("coop", setup.turns);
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
