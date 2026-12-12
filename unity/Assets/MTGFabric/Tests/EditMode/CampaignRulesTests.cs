using System.Collections.Generic;
using System.Linq;
using MTGFabric.Campaign;
using NUnit.Framework;

namespace MTGFabric.Tests
{
    public class CampaignRulesTests
    {
        /// <summary>Two humans and one AI ally voting on a hand of two cards: a battle (1) or a campfire (2).</summary>
        static RunState Run()
        {
            var run = new RunState { status = RunState.Status.Map };
            run.heroes.Add(new Hero { id = "ana", name = "Ana", hp = 10, maxHp = 10 });
            run.heroes.Add(new Hero { id = "ben", name = "Ben", hp = 10, maxHp = 10 });
            run.heroes.Add(new Hero { id = "ai1", name = "Ally", ai = true, hp = 10, maxHp = 10 });
            run.hand.Add(new Encounter { id = 1, kind = Encounter.Kinds.Battle, enemy = "Goblin" });
            run.hand.Add(new Encounter { id = 2, kind = Encounter.Kinds.Campfire });
            run.nextId = 3;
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
            Assert.AreEqual(Encounter.Kinds.Shop, run.room);
            CollectionAssert.Contains(run.met, "Goblin", "a beaten enemy is never dealt again");
        }

        [Test]
        public void LivesByDifficulty_ALostFightCostsOneAndPaysNothing()
        {
            Assert.AreEqual(3, CampaignRules.Lives("Easy"));
            Assert.AreEqual(2, CampaignRules.Lives("Medium"));
            Assert.AreEqual(1, CampaignRules.Lives("Hard"));
            Assert.AreEqual(1, CampaignRules.Lives(null), "a run saved before lives: one loss ends it, as before");

            var run = Run();
            run.difficulty = "Easy";
            run.Hero("ana").gold = 40;
            CampaignRules.MoveTo(run, 1);
            CampaignRules.ApplyFightResult(run, false, new Dictionary<string, int> { ["ana"] = 0, ["ben"] = 4 });
            Assert.AreEqual(RunState.Status.Map, run.status, "a life lost: back to the map");
            Assert.AreEqual(2, CampaignRules.LivesLeft(run));
            Assert.AreEqual("Goblin", run.defeatedBy);
            Assert.IsNull(run.room, "no shop after a loss");
            Assert.AreEqual(40, run.Hero("ana").gold, "a lost fight pays nothing and takes nothing");
            Assert.AreEqual(1, run.Hero("ana").hp, "a fallen hero gets back up at 1 HP");
            Assert.AreEqual(4, run.Hero("ben").hp);
            CollectionAssert.DoesNotContain(run.met, "Goblin", "an enemy that won can come back");

            run.livesLost = 2; // the last life
            run.status = RunState.Status.Fight;
            CampaignRules.ApplyFightResult(run, false, new Dictionary<string, int>());
            Assert.AreEqual(RunState.Status.Lost, run.status);
        }

        [Test]
        public void LostFightEndsTheRun_BossWinEndsItWon()
        {
            var lost = Run();
            CampaignRules.MoveTo(lost, 1);
            CampaignRules.ApplyFightResult(lost, false, new Dictionary<string, int>());
            Assert.AreEqual(RunState.Status.Lost, lost.status);

            var won = Run();
            won.hand[0].kind = Encounter.Kinds.Boss;
            CampaignRules.MoveTo(won, 1);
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
            Assert.IsFalse(CampaignRules.Vote(run, "ana", 3), "not a card in the hand");
            Assert.IsFalse(CampaignRules.Vote(run, "ai1", 1), "AI allies don't vote");
            Assert.IsTrue(CampaignRules.Vote(run, "ana", 2));
            Assert.IsTrue(CampaignRules.Vote(run, "ana", 1), "a vote can change until everyone has voted");
            Assert.IsNull(CampaignRules.VoteResult(run), "Ben hasn't voted (the AI ally doesn't vote)");
            Assert.IsTrue(CampaignRules.Vote(run, "ben", 2));
            run.pathfinder = 1; // Ben breaks the tie
            Assert.AreEqual(2, CampaignRules.VoteResult(run));
            CampaignRules.MoveTo(run, 2);
            Assert.AreEqual(0, run.votes.Count);
            Assert.AreEqual(0, run.pathfinder, "the Pathfinder role moves on");
            Assert.AreEqual(RunState.Status.Map, run.status, "a campfire is not a fight (the host opens it)");
            Assert.AreEqual(2, run.Current.id);
            Assert.AreEqual(1, run.floor);
            Assert.IsEmpty(run.hand, "the next hand is dealt fresh");
            CollectionAssert.AreEqual(new[] { 2 }, run.path.Select(e => e.id).ToArray());
        }

        [Test]
        public void TiesGoToTheLeftmostCardWhenThePathfinderDidntPickATiedOne()
        {
            var run = Run();
            run.heroes.Add(new Hero { id = "cy", name = "Cy", hp = 10, maxHp = 10 });
            run.hand.Add(new Encounter { id = 3, kind = Encounter.Kinds.Event, eventId = "glade" });
            run.pathfinder = 2; // Cy
            CampaignRules.Vote(run, "ana", 2);
            CampaignRules.Vote(run, "ben", 1);
            CampaignRules.Vote(run, "cy", 3);
            Assert.AreEqual(3, CampaignRules.VoteResult(run), "a three-way tie: the Pathfinder's card");
            run.votes["cy"] = 1;
            Assert.AreEqual(1, CampaignRules.VoteResult(run), "two votes beat one");
        }

        [Test]
        public void AnElitePassedByHuntsTheTeam()
        {
            var run = Run();
            run.hand.Add(new Encounter { id = 3, kind = Encounter.Kinds.Elite, enemy = "Ogre" });
            CampaignRules.MoveTo(run, 2);
            Assert.IsNotNull(run.hunter);
            Assert.AreEqual("Ogre", run.hunter.enemy);
            Assert.IsTrue(run.hunter.hunting);
            var again = Run();
            again.hand.Add(new Encounter { id = 3, kind = Encounter.Kinds.Elite, enemy = "Ogre" });
            CampaignRules.MoveTo(again, 3);
            Assert.IsNull(again.hunter, "a fought elite hunts nobody");
        }

        [Test]
        public void SoloGoldIsTripled_EnemyLifeGrowsWithTheTeam()
        {
            Assert.AreEqual((30, 40), Balance.GoldRange(Encounter.Kinds.Battle, false));
            Assert.AreEqual((90, 120), Balance.GoldRange(Encounter.Kinds.Battle, true), "playing solo: x3");
            Assert.AreEqual((60, 90), Balance.TreasureGold(true));
            Assert.AreEqual(14, Balance.EnemyLife(14, Encounter.Kinds.Battle, 1, 1));
            Assert.AreEqual(8, Balance.EnemyLife(3, Encounter.Kinds.Battle, 1, 1), "Forge's tiny enemies get a floor");
            Assert.AreEqual(50, Balance.EnemyLife(100, Encounter.Kinds.Boss, 12, 1), "and huge ones a ceiling");
            Assert.AreEqual(162, Balance.EnemyLife(100, Encounter.Kinds.Boss, 12, 4), "50 × 3.25 = 162.5, rounded to even");
        }

        [Test]
        public void TheRunKeepsScoreForTheEndScreen()
        {
            var run = Run();
            run.Hero("ana").hp = 8;
            CampaignRules.Vote(run, "ana", 1);
            CampaignRules.Vote(run, "ben", 2);
            run.pathfinder = 0; // Ana breaks the tie
            CampaignRules.MoveTo(run, CampaignRules.VoteResult(run).Value);
            CampaignRules.ApplyFightResult(run, true, new Dictionary<string, int> { ["ana"] = 3, ["ben"] = -2, ["ai1"] = 10 });
            Assert.AreEqual(5, run.stats.Of("ana").damageTaken);
            Assert.AreEqual(10, run.stats.Of("ben").damageTaken, "life below 0 counts down to 0");
            Assert.AreEqual(1, run.stats.Of("ben").fallen);
            Assert.AreEqual(1, run.stats.Of("ana").votesWon);
            Assert.AreEqual(0, run.stats.Of("ben").votesWon);
            Assert.AreEqual(1, run.stats.fights.Count);
            Assert.IsTrue(run.stats.fights[0].won);
            run.Hero("ben").gold = 50;
            run.shelves["Instants"] = new List<string> { "Shock" };
            Assert.IsTrue(Rooms.Buy(run, "ben", "Shock"));
            Assert.AreEqual(Rooms.CardPrice(run, "Shock"), run.stats.goldSpent);
            Assert.AreEqual(1, run.stats.Of("ben").cardsBought);
        }

        [Test]
        public void EveryHeroGetsTheWholeRewardAndSpendsOnlyTheirOwnGold()
        {
            var run = Run();
            CampaignRules.PayEveryone(run, 55);
            Assert.AreEqual(55, run.Hero("ana").gold, "a 55-gold fight gives 55 to each hero, not a split");
            Assert.AreEqual(55, run.Hero("ben").gold);
            Assert.AreEqual(55, run.lastGold);
            Assert.IsTrue(CampaignRules.Spend(run, run.Hero("ana"), 50));
            Assert.AreEqual(5, run.Hero("ana").gold);
            Assert.AreEqual(55, run.Hero("ben").gold, "Ana's shopping doesn't touch Ben's gold");
            Assert.IsFalse(CampaignRules.Spend(run, run.Hero("ana"), 6), "can't spend gold you don't have");
            Assert.AreEqual(5, run.Hero("ana").gold);
        }

        [Test]
        public void SoloMeansOneHuman_AIAlliesDontCount()
        {
            var run = new RunState();
            run.heroes.Add(new Hero { id = "ana" });
            run.heroes.Add(new Hero { id = "ai1", ai = true });
            Assert.IsTrue(CampaignRules.IsSolo(run), "one human with an AI ally is still solo");
            run.heroes.Add(new Hero { id = "ben" });
            Assert.IsFalse(CampaignRules.IsSolo(run));
        }

        [Test]
        public void AnOldSaveGivesEveryHeroACopyOfTheTeamPurse()
        {
            string old = "{\"version\":2,\"gold\":80,\"heroes\":[{\"id\":\"ana\"},{\"id\":\"ben\"}]}";
            var run = RunStore.FromJson(old);
            Assert.AreEqual(3, run.version);
            Assert.AreEqual(0, run.gold);
            Assert.AreEqual(80, run.Hero("ana").gold);
            Assert.AreEqual(80, run.Hero("ben").gold);
            var again = RunStore.FromJson(RunStore.ToJson(run));
            Assert.AreEqual(80, again.Hero("ana").gold, "a new save is not upgraded twice");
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
            Assert.AreEqual(2, back.hand.Count);
            Assert.AreEqual("Goblin", back.Card(1).enemy);
        }
    }
}
