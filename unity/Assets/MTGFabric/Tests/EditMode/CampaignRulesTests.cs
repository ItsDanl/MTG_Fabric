using System.Collections.Generic;
using System.Linq;
using MTGFabric.Campaign;
using NUnit.Framework;

namespace MTGFabric.Tests
{
    public class CampaignRulesTests
    {
        /// <summary>Two humans and one AI ally on a tiny map: start → (battle 1 | battle 2) → boss.</summary>
        static RunState Run()
        {
            var run = new RunState { status = RunState.Status.Map };
            run.heroes.Add(new Hero { id = "ana", name = "Ana" });
            run.heroes.Add(new Hero { id = "ben", name = "Ben" });
            run.heroes.Add(new Hero { id = "ai1", name = "Ally", ai = true });
            run.map.rows = 2;
            run.map.nodes.Add(new MapNode { id = 1, row = 0, col = 0, kind = MapNode.Kinds.Battle, next = { 3 } });
            run.map.nodes.Add(new MapNode { id = 2, row = 0, col = 1, kind = MapNode.Kinds.Campfire, next = { 3 } });
            run.map.nodes.Add(new MapNode { id = 3, row = 1, col = 0, kind = MapNode.Kinds.Boss });
            return run;
        }

        [Test]
        public void WonFightRevivesFallenHeroesAndCapsAtMaxHp()
        {
            var run = Run();
            CampaignRules.MoveTo(run, 1);
            run.Hero("ana").hp = 3;
            CampaignRules.ApplyFightResult(run, true, new Dictionary<string, int> { ["ana"] = 25, ["ben"] = -4, ["ai1"] = 6 });
            Assert.AreEqual(10, run.Hero("ana").hp, "lifegain above max HP is capped after the fight");
            Assert.AreEqual(1, run.Hero("ben").hp, "a hero who fell revives at 1 HP");
            Assert.AreEqual(6, run.Hero("ai1").hp);
            Assert.AreEqual(RunState.Status.Room, run.status, "a won fight ends in the shop");
            Assert.AreEqual(MapNode.Kinds.Shop, run.room);
            Assert.IsTrue(run.Current.visited);
        }

        [Test]
        public void LostFightEndsTheRun_BossWinEndsItWon()
        {
            var lost = Run();
            CampaignRules.MoveTo(lost, 1);
            CampaignRules.ApplyFightResult(lost, false, new Dictionary<string, int>());
            Assert.AreEqual(RunState.Status.Lost, lost.status);

            var won = Run();
            CampaignRules.MoveTo(won, 1);
            CampaignRules.MoveTo(won, 3);
            CampaignRules.ApplyFightResult(won, true, new Dictionary<string, int> { ["ana"] = 2 });
            Assert.AreEqual(RunState.Status.Won, won.status);
        }

        [Test]
        public void StartingLifeIsCurrentHpButAtLeastOne()
        {
            Assert.AreEqual(7, CampaignRules.StartingLife(new Hero { hp = 7 }));
            Assert.AreEqual(1, CampaignRules.StartingLife(new Hero { hp = 0 }));
        }

        [Test]
        public void VotesNeedEveryHumanAndTiesGoToThePathfinder()
        {
            var run = Run();
            Assert.IsFalse(CampaignRules.Vote(run, "ana", 3), "the boss isn't reachable yet");
            Assert.IsTrue(CampaignRules.Vote(run, "ana", 1));
            Assert.IsNull(CampaignRules.VoteResult(run), "Ben hasn't voted (the AI ally doesn't vote)");
            Assert.IsTrue(CampaignRules.Vote(run, "ben", 2));
            run.pathfinder = 1; // Ben breaks the tie
            Assert.AreEqual(2, CampaignRules.VoteResult(run));
            CampaignRules.MoveTo(run, 2);
            Assert.AreEqual(0, run.votes.Count);
            Assert.AreEqual(0, run.pathfinder, "the Pathfinder role moves on");
            Assert.AreEqual(RunState.Status.Map, run.status, "a campfire is not a fight");
            CollectionAssert.AreEqual(new[] { 3 }, run.NextNodes.Select(n => n.id).ToArray());
        }

        [Test]
        public void DeckSizeItemsRaiseTheLimit()
        {
            var h = new Hero { items = { "Satchel", "Bigger Pockets" } };
            Assert.AreEqual(46, CampaignRules.DeckLimit(h));
            h.deck.AddRange(Enumerable.Repeat("Forest", 47));
            Assert.AreEqual(1, CampaignRules.DeckProblems(h).Count);
        }

        [Test]
        public void RunSurvivesJson()
        {
            var run = Run();
            CampaignRules.Vote(run, "ana", 1);
            run.inventory.Add("Llanowar Elves");
            var back = RunStore.FromJson(RunStore.ToJson(run));
            Assert.AreEqual(3, back.heroes.Count);
            Assert.AreEqual(1, back.votes["ana"]);
            Assert.AreEqual("Llanowar Elves", back.inventory[0]);
            CollectionAssert.AreEqual(new[] { 3 }, back.map.Node(1).next);
        }
    }
}
