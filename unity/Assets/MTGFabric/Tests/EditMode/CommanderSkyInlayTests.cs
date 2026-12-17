using System.Collections.Generic;
using MTGFabric.Protocol;
using MTGFabric.UI;
using NUnit.Framework;
using Sky = MTGFabric.UI.CommanderSkyInlay.Mark;

namespace MTGFabric.Tests
{
    public sealed class CommanderSkyInlayTests
    {
        readonly HelloMessage commander = new HelloMessage { gameType = "Commander" };
        readonly HashSet<int> owner = new HashSet<int> { 12 };

        static StateMessage Board(int seats, string sky)
        {
            var s = new StateMessage { turn = 7, dayTime = sky };
            for (int i = 0; i < seats; i++) s.players.Add(new PlayerState { id = 11 + i });
            return s;
        }

        [TestCase(null, Sky.None)]
        [TestCase("", Sky.None)]
        [TestCase("Day", Sky.None)]
        [TestCase("nightbound", Sky.None)]
        [TestCase("day", Sky.Sun)]
        [TestCase("night", Sky.Crescent)]
        public void OnlyLiteralPublicSkyDeterminesTheCut(string value, Sky expected)
        {
            var s = Board(4, value);
            s.phase = "night"; // phase, priority and whose turn it is are not sky events
            s.activePlayerId = s.priorityPlayerId = 13;
            Assert.That(CommanderSkyInlay.Select(commander, s, owner, true), Is.EqualTo(expected));
            s.activePlayerId = s.priorityPlayerId = 12;
            Assert.That(CommanderSkyInlay.Select(commander, s, owner, true), Is.EqualTo(expected));
            Assert.That(CommanderSkyInlay.Select(commander, s, owner, false), Is.EqualTo(Sky.None));
        }

        [Test]
        public void NoUnownedMissingOrAmbiguousSeatAndNoEarlierGame()
        {
            var s = Board(5, "night");
            Assert.AreEqual(Sky.None, CommanderSkyInlay.Select(commander, null, owner, true));
            Assert.AreEqual(Sky.None, CommanderSkyInlay.Select(null, s, owner, true));
            Assert.AreEqual(Sky.None, CommanderSkyInlay.Select(commander, s, null, true));
            Assert.AreEqual(Sky.None, CommanderSkyInlay.Select(commander, s, new HashSet<int> { 14, 12 }, true));
            Assert.AreEqual(Sky.None, CommanderSkyInlay.Select(commander, s, new HashSet<int> { 77 }, true));
            Assert.AreEqual(Sky.None, CommanderSkyInlay.Select(commander, Board(2, "night"), owner, true));
            Assert.AreEqual(Sky.None, CommanderSkyInlay.Select(new HelloMessage { gameType = "Standard" }, s, owner, true));
            Assert.AreEqual(Sky.Crescent, CommanderSkyInlay.Select(commander, s, owner, true));
            s.players[4].id = 12;
            Assert.AreEqual(Sky.None, CommanderSkyInlay.Select(commander, s, owner, true));
            s.players[4].id = 15;
            s.players[1].lost = true;
            Assert.AreEqual(Sky.None, CommanderSkyInlay.Select(commander, s, owner, true));
        }

        [Test]
        public void DuplicateOpponentCannotQualifyADuelAsMultiplayer()
        {
            var s = Board(3, "day");
            s.players[2].id = s.players[0].id;
            Assert.AreEqual(Sky.None, CommanderSkyInlay.Select(commander, s, owner, true));
            s.players[2].id = 0;
            Assert.AreEqual(Sky.Sun, CommanderSkyInlay.Select(commander, s, owner, true));
        }

        [Test]
        public void MissingAndNegativeSeatsDoNotCountButEliminatedSeatsDo()
        {
            var s = Board(4, "night");
            s.players[2] = null;
            s.players[3].id = -1;
            Assert.AreEqual(Sky.None, CommanderSkyInlay.Select(commander, s, owner, true));
            s.players[3].id = 14;
            s.players[3].lost = true;
            Assert.AreEqual(Sky.Crescent, CommanderSkyInlay.Select(commander, s, owner, true));
        }

        [Test]
        public void NoImpliedTransitionOrCarryover()
        {
            var s = Board(3, "day");
            Sky Read() => CommanderSkyInlay.Select(commander, s, owner, true);
            s.turn = 0;
            Assert.AreEqual(Sky.None, Read());
            s.turn = 1; s.mulligan = true;
            Assert.AreEqual(Sky.None, Read());
            s.mulligan = false;
            Assert.AreEqual(Sky.Sun, Read());
            Assert.AreEqual(Sky.Sun, Read());
            s.dayTime = "night";
            Assert.AreEqual(Sky.Crescent, Read());
            s.dayTime = null;
            Assert.AreEqual(Sky.None, Read());
            s.dayTime = "day"; s.gameOver = true;
            Assert.AreEqual(Sky.None, Read());
        }

        [TestCase(Sky.Sun)]
        [TestCase(Sky.Crescent)]
        public void StaticShallowEtchHasClearBoundsAndNoBrightWash(Sky sky)
        {
            var pixels = CommanderSkyInlay.Paint(sky);
            var copy = CommanderSkyInlay.Paint(sky);
            const int n = CommanderSkyInlay.Size;
            int raised = 0, recessed = 0;
            Assert.That(pixels.Length, Is.EqualTo(n * n));
            for (int i = 0; i < pixels.Length; i++)
            {
                var p = pixels[i];
                var q = copy[i];
                if (p.a != q.a || p.r != q.r || p.g != q.g || p.b != q.b) Assert.Fail("Non-repeatable pixel " + i);
                if (p.a == 0) continue;
                int x = i % n, y = i / n;
                if (x < 6 || y < 6 || x >= n - 6 || y >= n - 6) Assert.Fail("Cut crosses safe inset");
                if (p.r < 10)
                {
                    if (p.a > 101) Assert.Fail("Too much shadow");
                    recessed++;
                }
                else
                {
                    if (p.a > 53) Assert.Fail("Too much light");
                    raised++;
                }
            }
            Assert.That(raised, Is.InRange(1200, 1600));
            Assert.That(recessed, Is.InRange(500, 800));
            Assert.That(raised + recessed, Is.LessThan(n * n / 7));
            Assert.That(pixels[n * 64 + 64].a, Is.Zero);
        }

        [Test]
        public void ShapeNotOnlyColorDistinguishesDayFromNight()
        {
            var sun = CommanderSkyInlay.Paint(Sky.Sun);
            var moon = CommanderSkyInlay.Paint(Sky.Crescent);
            var dormant = CommanderSkyInlay.Paint(Sky.None);
            int shape = 0;
            for (int i = 0; i < sun.Length; i++)
            {
                if (dormant[i].a != 0) Assert.Fail("Mark in inactive state");
                if ((sun[i].a == 0) != (moon[i].a == 0)) shape++;
            }
            Assert.That(shape, Is.GreaterThan(650));
        }
    }
}
