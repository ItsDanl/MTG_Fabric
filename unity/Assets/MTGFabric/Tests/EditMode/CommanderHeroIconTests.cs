using System.Collections.Generic;
using MTGFabric.Game;
using MTGFabric.Protocol;
using MTGFabric.UI;
using NUnit.Framework;

namespace MTGFabric.Tests
{
    public sealed class CommanderHeroIconTests
    {
        [TestCase(null, "plain")]
        [TestCase("", "plain")]
        [TestCase("OWL", "plain")]
        [TestCase("owl ", "plain")]
        [TestCase("owl", "owl")]
        [TestCase("plain", "plain")]
        public void OnlyExactBuiltInIdsAreRead(string stored, string expected)
        {
            var profile = new CommanderHeroIconChoice(stored, _ => throw new System.Exception("read must not save"));
            Assert.AreEqual(expected, profile.Selected);
            Assert.IsFalse(profile.TryEquip("other"));
            Assert.IsFalse(profile.TryEquip(null));
            Assert.IsTrue(profile.TryEquip(expected));
        }

        [Test]
        public void EquipAndResetRoundTripWithOnlyTwoWrites()
        {
            var saved = new List<string>();
            bool Save(string value) { saved.Add(value); return true; }
            var profile = new CommanderHeroIconChoice(null, Save);
            Assert.IsTrue(profile.TryEquip("owl"));
            Assert.IsTrue(profile.TryEquip("owl"));
            var next = new CommanderHeroIconChoice(saved[0], Save);
            Assert.AreEqual("owl", next.Selected);
            Assert.IsTrue(next.TryEquip("plain"));
            Assert.AreEqual("plain", next.Selected);
            CollectionAssert.AreEqual(new[] { "owl", "plain" }, saved);
        }

        [Test]
        public void StorageFailureKeepsThePreviousChoice()
        {
            var profile = new CommanderHeroIconChoice("owl", _ => false);
            Assert.IsFalse(profile.TryEquip("plain"));
            Assert.AreEqual("owl", profile.Selected);
        }

        [Test]
        public void BadgeSearchDoesNotMatchLibrarySleevesOrPlaymats()
        {
            var index = new SettingsSearch<string>();
            index.Section("heading", "Personalization");
            index.Add("pin", CommanderHeroIconRow.Search);
            Assert.IsTrue(index.Apply("personalization owl", (_, _) => { }));
            Assert.IsTrue(index.Apply("badge reset", (_, _) => { }));
            Assert.IsFalse(index.Apply("sleeve", (_, _) => { }));
            Assert.IsFalse(index.Apply("playmat", (_, _) => { }));
        }

        static StateMessage Table(int seats = 4)
        {
            var state = new StateMessage();
            for (int i = 0; i < seats; ++i) state.players.Add(new PlayerState { id = i, name = "Same" });
            return state;
        }

        [TestCase("Commander", 3, true)]
        [TestCase("Commander", 4, true)]
        [TestCase("Commander", 6, true)]
        [TestCase("Commander", 2, false)]
        [TestCase("Standard", 4, false)]
        [TestCase("commander", 4, false)]
        [TestCase(null, 4, false)]
        public void OnlyMultiplayerCommanderAndOnlyTheBoundLocalOwner(string type, int seats, bool applies)
        {
            var hello = new HelloMessage { gameType = type };
            var state = Table(seats);
            var local = new HashSet<int> { 1 };
            Assert.AreEqual(applies, CommanderHeroIcon.Applies(hello, state, local, 1));
            Assert.IsFalse(CommanderHeroIcon.Applies(hello, state, local, 0));
            Assert.IsFalse(CommanderHeroIcon.Applies(null, state, local, 1));
            Assert.IsFalse(CommanderHeroIcon.Applies(hello, null, local, 1));
        }

        [Test]
        public void NoSpectatorsSharedClientsOrStaleSeats()
        {
            var hello = new HelloMessage { gameType = "Commander" };
            var state = Table();
            var local = new HashSet<int>();
            Assert.IsFalse(CommanderHeroIcon.Applies(hello, state, null, 0));
            Assert.IsFalse(CommanderHeroIcon.Applies(hello, state, local, 0));
            local.Add(0);
            Assert.IsTrue(CommanderHeroIcon.Applies(hello, state, local, 0));
            local.Add(1);
            Assert.IsFalse(CommanderHeroIcon.Applies(hello, state, local, 0));
            local.Remove(0);
            Assert.IsFalse(CommanderHeroIcon.Applies(hello, state, local, 0));
            Assert.IsTrue(CommanderHeroIcon.Applies(hello, state, local, 1));
            state.players.RemoveAt(1);
            Assert.IsFalse(CommanderHeroIcon.Applies(hello, state, local, 1));
        }

        [Test]
        public void OnlyEliminatingTheOwnerRemovesTheirPin()
        {
            var hello = new HelloMessage { gameType = "Commander" };
            var state = Table(3);
            var local = new HashSet<int> { 2 };
            state.players[0].lost = true;
            Assert.IsTrue(CommanderHeroIcon.Applies(hello, state, local, 2));
            state.players[2].lost = true;
            Assert.IsFalse(CommanderHeroIcon.Applies(hello, state, local, 2));
        }

        [Test]
        public void NoAmbiguousOrMalformedTables()
        {
            var hello = new HelloMessage { gameType = "Commander" };
            var state = Table();
            var local = new HashSet<int> { 2 };
            state.players[1].id = 2;
            Assert.IsFalse(CommanderHeroIcon.Applies(hello, state, local, 2));
            state.players[1].id = 3;
            Assert.IsFalse(CommanderHeroIcon.Applies(hello, state, local, 2));
            state.players[1].id = -1;
            Assert.IsFalse(CommanderHeroIcon.Applies(hello, state, local, 2));
            state.players[1] = null;
            Assert.IsFalse(CommanderHeroIcon.Applies(hello, state, local, 2));
        }

        [TestCase(138, 54, 46, 27, true)]
        [TestCase(138, 54, 100, 25, true)]
        [TestCase(138, 54, 101, 28, false)]
        [TestCase(138, 54, 47, 24, false)]
        [TestCase(138, 54, 47, 54, false)]
        [TestCase(138, 54, 0, 30, false)]
        [TestCase(78, 54, 46, 27, false)]
        [TestCase(138, 24, 46, 27, false)]
        public void HideRatherThanOverlapOrTruncate(int width, int height, int labelRight, int countsTop, bool fits)
        {
            Assert.AreEqual(fits, CommanderHeroIcon.Fits(width, height, labelRight, countsTop));
        }

        [Test]
        public void MirroredEnamelHasAFreeEdgeAndLegibleEyes()
        {
            var art = CommanderHeroIcon.Raster(out int side);
            Assert.AreEqual(88, side);
            Assert.AreEqual(side * side, art.Length);
            int painted = 0;
            for (int y = 0; y < side; ++y)
            for (int x = 0; x < side; ++x)
            {
                var pixel = art[y * side + x];
                if (pixel.a != 0) ++painted;
                var other = art[y * side + side - 1 - x];
                if (pixel.a != other.a || pixel.r != other.r || pixel.g != other.g || pixel.b != other.b)
                    Assert.Fail("Asymmetric pin");
                if ((x == 0 || y == 0 || x == side - 1 || y == side - 1) && pixel.a != 0)
                    Assert.Fail("Clipped outline");
            }
            Assert.That(painted, Is.InRange(3000, 5200));
            Assert.That(art[48 * side + 62].r, Is.LessThan(50)); // ink pupil
            Assert.That(art[48 * side + 71].r, Is.GreaterThan(220)); // ivory rim
        }
    }
}
