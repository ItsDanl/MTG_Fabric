using System.Collections.Generic;
using System.Linq;
using MTGFabric.Campaign;
using NUnit.Framework;

namespace MTGFabric.Tests
{
    /// <summary>The encounter cards the team votes on: what a hand may hold, floor by floor.</summary>
    public class CampaignEncounterTests
    {
        /// <summary>A small roster: easy, medium and tough enemies, minibosses and bosses (no deck files needed).</summary>
        static List<Enemy> Roster()
        {
            var list = new List<Enemy>();
            for (int i = 0; i < 12; i++) list.Add(new Enemy { name = "Easy " + i, life = 8 + i % 6, decks = { "decks/x.dck" }, colors = "R" });
            for (int i = 0; i < 12; i++) list.Add(new Enemy { name = "Tough " + i, life = 16 + i, decks = { "decks/x.dck" }, colors = "BG" });
            for (int i = 0; i < 6; i++) list.Add(new Enemy { name = "Mini " + i, life = 30, miniboss = true, decks = { "decks/x.dck" } });
            for (int i = 0; i < 3; i++) list.Add(new Enemy { name = "Boss " + i, life = 40 + i * 10, boss = true, decks = { "decks/x.dck" } });
            return list;
        }

        static RunState NewRun(int seed, int heroes = 1)
        {
            var run = new RunState { seed = seed, status = RunState.Status.Map };
            for (int i = 0; i < heroes; i++) run.heroes.Add(new Hero { id = "h" + i, name = "H" + i });
            return run;
        }

        [Test]
        public void EveryHandIsARealChoice()
        {
            var roster = Roster();
            for (int seed = 1; seed <= 300; seed++)
            {
                var run = NewRun(seed);
                for (run.floor = 0; run.floor < Balance.Floors; run.floor++)
                {
                    EncounterDeck.Deal(run, roster, null);
                    var hand = run.hand;
                    string where = $"seed {seed} floor {run.floor}: " + string.Join(", ", hand.Select(e => e.kind));
                    Assert.AreEqual(Balance.HandSize, hand.Count, where);
                    Assert.AreEqual(hand.Count, hand.Select(e => e.id).Distinct().Count(), where + " (ids)");
                    Assert.IsTrue(hand.Any(e => e.IsFight), where + " (no fight)");
                    if (run.floor == 0) Assert.IsTrue(hand.All(e => e.kind == Encounter.Kinds.Battle), where);
                    if (EncounterDeck.IsFightFloor(run, run.floor)) Assert.IsTrue(hand.All(e => e.IsFight), where + " (a fight floor)");
                    else Assert.IsTrue(hand.Any(e => !e.IsFight), where + " (only fights on a road)");
                    if (run.floor < Balance.EliteFloor) Assert.IsFalse(hand.Any(e => e.kind == Encounter.Kinds.Elite), where + " (elite too early)");
                    if (run.floor == Balance.TreasureFloor) Assert.IsTrue(hand.Any(e => e.kind == Encounter.Kinds.Treasure), where);
                    if (run.floor == Balance.Floors - 1) Assert.IsTrue(hand.Any(e => e.kind == Encounter.Kinds.Campfire), where);
                    Assert.LessOrEqual(hand.Count(e => e.kind == Encounter.Kinds.Elite), 1, where);
                    var enemies = hand.Where(e => e.enemy != null).Select(e => e.enemy).ToList();
                    Assert.AreEqual(enemies.Count, enemies.Distinct().Count(), where + " (same enemy twice)");
                    var events = hand.Where(e => e.eventId != null).Select(e => e.eventId).ToList();
                    Assert.AreEqual(events.Count, events.Distinct().Count(), where + " (same event twice)");
                }
            }
        }

        [Test]
        public void HalfTheFloorsAreFightsNeverThreeOfAKindInARow()
        {
            for (int seed = 1; seed <= 300; seed++)
            {
                var plan = EncounterDeck.Plan(seed);
                Assert.AreEqual(Balance.Floors, plan.Count);
                Assert.AreEqual(Balance.Floors / 2, plan.Count(p => p == EncounterDeck.FightFloor), "seed " + seed);
                Assert.AreEqual(EncounterDeck.FightFloor, plan[0]);
                Assert.AreEqual(EncounterDeck.RoadFloor, plan[Balance.TreasureFloor]);
                Assert.AreEqual(EncounterDeck.RoadFloor, plan[Balance.Floors - 1]);
                for (int i = 2; i < plan.Count; i++)
                    Assert.IsFalse(plan[i] == plan[i - 1] && plan[i] == plan[i - 2], "seed " + seed + ": three in a row at " + i);
            }
        }

        [Test]
        public void ATreasureIsntOfferedRightAfterOne()
        {
            for (int seed = 1; seed <= 200; seed++)
            {
                var run = NewRun(seed);
                while (run.floor < Balance.Floors)
                {
                    EncounterDeck.Deal(run, Roster(), null);
                    bool justHadOne = run.path.Skip(System.Math.Max(0, run.path.Count - 2)).Any(e => e.kind == Encounter.Kinds.Treasure);
                    if (justHadOne && run.floor != Balance.TreasureFloor)
                        Assert.IsFalse(run.hand.Any(e => e.kind == Encounter.Kinds.Treasure), "seed " + seed + " floor " + run.floor);
                    // The greediest team: always the treasure, else anything that isn't a fight.
                    var pick = run.hand.FirstOrDefault(e => e.kind == Encounter.Kinds.Treasure) ?? run.hand.FirstOrDefault(e => !e.IsFight) ?? run.hand[0];
                    CampaignRules.MoveTo(run, pick.id);
                    run.status = RunState.Status.Map;
                }
                Assert.GreaterOrEqual(run.path.Count(e => e.IsFight), Balance.Floors / 2, "even a team avoiding fights fights on the fight floors");
            }
        }

        [Test]
        public void TheBossIsDealtAloneAfterTheLastFloor()
        {
            var run = NewRun(9, 4);
            run.floor = Balance.Floors;
            EncounterDeck.Deal(run, Roster(), null);
            Assert.AreEqual(1, run.hand.Count);
            var boss = run.hand[0];
            Assert.AreEqual(Encounter.Kinds.Boss, boss.kind);
            Assert.AreEqual(3, boss.emblems.Count, "4 heroes: one emblem more");
            Assert.AreEqual((int)System.Math.Round(boss.life / Balance.EnemyLifeScale(4)), Balance.LifeTier(Encounter.Kinds.Boss, run.floor).max, 1,
                "4 heroes: the boss's life is scaled up");
        }

        [Test]
        public void SameRunSameFloorSameHand()
        {
            var a = NewRun(42);
            var b = NewRun(42);
            a.floor = b.floor = 5;
            EncounterDeck.Deal(a, Roster(), null);
            EncounterDeck.Deal(b, Roster(), null);
            Assert.AreEqual(RunStore.ToJson(a), RunStore.ToJson(b));
        }

        [Test]
        public void AHunterComesBackAndTheSeerAddsACard()
        {
            var run = NewRun(3);
            run.floor = 5;
            run.hunter = new Encounter { id = 99, kind = Encounter.Kinds.Elite, enemy = "Mini 0", life = 30, floor = 4 };
            run.foresight = 1;
            EncounterDeck.Deal(run, Roster(), null);
            Assert.AreEqual(Balance.HandSize + 1, run.hand.Count);
            var hunter = run.hand.Single(e => e.hunting);
            Assert.AreEqual("Mini 0", hunter.enemy);
            Assert.AreNotEqual(99, hunter.id, "a fresh card id: last floor's votes don't count");
            Assert.AreEqual(1, run.hand.Count(e => e.kind == Encounter.Kinds.Elite));
            Assert.IsNull(run.hunter);
            Assert.AreEqual(0, run.foresight);
        }

        [Test]
        public void BeatenEnemiesAreNotDealtAgain()
        {
            var run = NewRun(5);
            run.met.AddRange(Roster().Where(e => e.name.StartsWith("Easy ")).Skip(4).Select(e => e.name));
            EncounterDeck.Deal(run, Roster(), null);
            CollectionAssert.AreEquivalent(new[] { "Easy 0", "Easy 1", "Easy 2", "Easy 3" }, run.hand.Select(e => e.enemy));
        }

        [Test]
        public void TheUnchartedPathRevealsSomethingReal()
        {
            var kinds = new HashSet<string>();
            for (int seed = 1; seed <= 200; seed++)
            {
                var run = NewRun(seed);
                var e = new Encounter { id = 7, kind = Encounter.Kinds.Mystery, floor = 6 };
                EncounterDeck.Reveal(run, e, Roster(), null);
                Assert.AreNotEqual(Encounter.Kinds.Mystery, e.kind);
                Assert.IsTrue(e.revealed);
                if (e.IsFight) Assert.IsNotNull(e.enemy);
                if (e.kind == Encounter.Kinds.Event) Assert.IsNotNull(e.eventId);
                kinds.Add(e.kind);
            }
            CollectionAssert.IsSubsetOf(new[] { Encounter.Kinds.Event, Encounter.Kinds.Treasure, Encounter.Kinds.Battle }, kinds);
        }

        [Test]
        public void EveryCardExplainsItself()
        {
            var roster = Roster();
            var run = NewRun(11, 2);
            for (run.floor = 0; run.floor <= Balance.Floors; run.floor++)
            {
                EncounterDeck.Deal(run, roster, null);
                foreach (var e in run.hand)
                {
                    var t = EncounterText.For(e, 2);
                    Assert.IsNotEmpty(t.title, e.kind);
                    Assert.IsNotEmpty(t.rules, e.kind);
                    StringAssert.StartsWith("Encounter — ", t.type);
                    if (e.IsFight) Assert.AreEqual(e.life, t.life);
                }
            }
        }

        [Test]
        public void DeckFileReadsTheMainSection()
        {
            var cards = DeckFile.ParseMain(new[]
            {
                "[metadata]", "Name=Test", "[Main]", "2 Llanowar Elves|DOM|1", "18 Forest|GK1|2", "[Sideboard]", "1 Naturalize|M19",
            });
            Assert.AreEqual(20, cards.Count);
            Assert.AreEqual(2, cards.Count(c => c == "Llanowar Elves"));
            Assert.IsFalse(cards.Contains("Naturalize"));
        }

        [Test]
        public void BiggerTeamsFaceTougherEnemies()
        {
            // Heroes take their turns one by one, so the enemy gets one turn per 1-4 hero turns.
            Assert.AreEqual(1f, Balance.EnemyLifeScale(1));
            Assert.AreEqual(3.25f, Balance.EnemyLifeScale(4), 0.001f);
            Assert.AreEqual(2, Balance.Emblems(Encounter.Kinds.Boss, 2));
            Assert.AreEqual(3, Balance.Emblems(Encounter.Kinds.Boss, 3));
            Assert.AreEqual(2, Balance.Emblems(Encounter.Kinds.Elite, 4));
            Assert.AreEqual(0, Balance.Emblems(Encounter.Kinds.Battle, 3));
            Assert.AreEqual(1, Balance.Emblems(Encounter.Kinds.Battle, 4));
        }
    }
}
