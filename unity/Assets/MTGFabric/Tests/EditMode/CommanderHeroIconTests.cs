using System.Collections.Generic;
using MTGFabric.Game;
using MTGFabric.Protocol;
using MTGFabric.UI;
using NUnit.Framework;
using UnityEngine;

namespace MTGFabric.Tests
{
    public sealed class CommanderHeroIconTests
    {
        const CommanderHeroIconChoice.WriteResult Saved = CommanderHeroIconChoice.WriteResult.Saved;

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
            Assert.IsFalse(profile.TryEquip("other", true));
            Assert.IsFalse(profile.TryEquip(null, true));
            Assert.IsTrue(profile.TryEquip(expected, true));
        }

        [Test]
        public void EquipAndResetRoundTripWithOnlyTwoWrites()
        {
            var saved = new List<string>();
            CommanderHeroIconChoice.WriteResult Save(string value) { saved.Add(value); return Saved; }
            var profile = new CommanderHeroIconChoice(null, Save);
            Assert.IsTrue(profile.TryEquip("owl", true));
            Assert.IsTrue(profile.TryEquip("owl", true));
            var next = new CommanderHeroIconChoice(saved[0], Save);
            Assert.AreEqual("owl", next.Selected);
            Assert.IsTrue(next.TryEquip("plain", true));
            Assert.AreEqual("plain", next.Selected);
            CollectionAssert.AreEqual(new[] { "owl", "plain" }, saved);
        }

        [Test]
        public void StorageFailureKeepsThePreviousChoice()
        {
            var profile = new CommanderHeroIconChoice("owl", _ => CommanderHeroIconChoice.WriteResult.NotSaved);
            Assert.IsFalse(profile.TryEquip("plain", true));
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

        static bool IsIo(System.Exception e) => e is System.IO.IOException;

        [Test]
        public void UnreadableInitialPreferenceIsPlainAndNeverWrittenUntilExplicitlyRetried()
        {
            bool readable = false;
            int writes = 0, flushes = 0;
            var profile = CommanderHeroIconChoice.Open(
                () => readable ? null : throw new System.IO.IOException(),
                _ => ++writes, () => ++flushes, IsIo);
            Assert.AreEqual("plain", profile.Selected);
            Assert.IsTrue(profile.SaveUncertain);
            Assert.AreEqual(0, writes);
            Assert.IsFalse(profile.TryEquip("owl", true));
            Assert.IsTrue(profile.SaveUncertain);
            Assert.AreEqual(0, writes);
            Assert.AreEqual(0, flushes);
            readable = true;
            Assert.IsTrue(profile.TryEquip("plain", false)); // explicitly save even the shown fallback
            Assert.IsFalse(profile.SaveUncertain);
            Assert.AreEqual(1, writes);
            Assert.AreEqual(1, flushes);
        }

        [TestCase(null)]
        [TestCase("")]
        [TestCase("legacy")]
        public void SetterFailureRestoresExactlyThePreviousCachedSlotWithoutFlushing(string prior)
        {
            string slot = prior;
            var writes = new List<string>();
            int flushes = 0;
            var profile = CommanderHeroIconChoice.Open(() => slot, id =>
            {
                slot = id;
                writes.Add(id);
                if (id == "owl") throw new System.IO.IOException(); // setter failed after updating the cache
            }, () => ++flushes, IsIo);
            Assert.IsFalse(profile.TryEquip("owl", true));
            Assert.IsFalse(profile.SaveUncertain);
            Assert.AreEqual(prior, slot);
            Assert.AreEqual("plain", profile.Selected);
            Assert.AreEqual(0, flushes);
            CollectionAssert.AreEqual(new[] { "owl", prior }, writes);
        }

        [Test]
        public void AFlushCanCommitThenThrow_KeepOldSelectionAndRequireAnExplicitRetry()
        {
            string cache = "owl", disk = "owl";
            int flushes = 0;
            bool fail = true;
            var profile = CommanderHeroIconChoice.Open(() => cache, id => cache = id, () =>
            {
                ++flushes;
                disk = cache;
                if (fail) throw new System.IO.IOException();
            }, IsIo);
            Assert.IsFalse(profile.TryEquip("plain", false));
            Assert.AreEqual(1, flushes, "rollback never triggers a second Save");
            Assert.AreEqual("owl", profile.Selected);
            Assert.AreEqual("owl", cache);
            Assert.AreEqual("plain", disk, "this failure can leave disk and cache different");
            Assert.IsTrue(profile.SaveUncertain);
            fail = false;
            Assert.IsTrue(profile.TryEquip("owl", true));
            Assert.AreEqual("owl", disk);
            Assert.AreEqual(2, flushes);
            Assert.IsFalse(profile.SaveUncertain);
        }

        [Test]
        public void SetterAndRollbackFailureLeavesTheEquippedIconUnchangedAndUncertain()
        {
            string slot = null;
            var profile = CommanderHeroIconChoice.Open(() => slot, id =>
            {
                if (id == "owl") slot = id;
                throw new System.IO.IOException();
            }, () => Assert.Fail("setter failure must not flush"), IsIo);
            Assert.IsFalse(profile.TryEquip("owl", true));
            Assert.AreEqual("plain", profile.Selected);
            Assert.IsTrue(profile.SaveUncertain);
        }

        [Test]
        public void AnUnavailableOwlCannotBeSavedButPlainCanResetASavedOwl()
        {
            var calls = new List<string>();
            var profile = new CommanderHeroIconChoice("owl", id => { calls.Add(id); return Saved; });
            Assert.IsFalse(profile.TryEquip("owl", false));
            Assert.IsTrue(profile.TryEquip("plain", false));
            CollectionAssert.AreEqual(new[] { "plain" }, calls);
        }

        [TestCase(BoardView.Focus, false, false)]
        [TestCase(BoardView.Table, true, false)]
        [TestCase(BoardView.Windows, true, false)]
        [TestCase(BoardView.Focus, true, true)]
        public void RequiresActualFocusAndAConnectedFreshPublicSeatView(BoardView view, bool live, bool visible)
        {
            Assert.AreEqual(visible, CommanderHeroIcon.Applies(view, live,
                new HelloMessage { gameType = "Commander" }, Table(), new HashSet<int> { 2 }, 2));
        }


        [TestCase(KeyCode.Alpha7, "plain")]
        [TestCase(KeyCode.Keypad7, "plain")]
        [TestCase(KeyCode.Alpha8, "owl")]
        [TestCase(KeyCode.Keypad8, "owl")]
        public void OneUnmodifiedMenuDigitChoosesAnIcon(KeyCode key, string expected)
        {
            Assert.AreEqual(expected, CommanderHeroIconRow.Shortcut(k => k == key, _ => false));
            Assert.IsNull(CommanderHeroIconRow.Shortcut(_ => false, k => k == key), "holding cannot repeat a save");
        }

        [TestCase(KeyCode.Alpha2)]
        [TestCase(KeyCode.Keypad1)]
        [TestCase(KeyCode.Keypad5)]
        [TestCase(KeyCode.Alpha6)]
        [TestCase(KeyCode.Alpha7)]
        [TestCase(KeyCode.Keypad0)]
        [TestCase(KeyCode.LeftWindows)]
        [TestCase(KeyCode.RightCommand)]
        [TestCase(KeyCode.RightShift)]
        [TestCase(KeyCode.Return)]
        [TestCase(KeyCode.Escape)]
        [TestCase(KeyCode.Mouse0)]
        public void MixedChordsNeverSaveAnIcon(KeyCode conflict)
        {
            Assert.IsNull(CommanderHeroIconRow.Shortcut(k => k == KeyCode.Keypad8 || k == conflict, _ => false));
            Assert.IsNull(CommanderHeroIconRow.Shortcut(k => k == KeyCode.Alpha8, k => k == conflict));
        }

        [TestCase(false, false, false, false, true)] // Nothing owns focus.
        [TestCase(false, true, true, false, true)] // This row's tile.
        [TestCase(false, true, false, true, true)] // The Settings tab.
        [TestCase(false, true, false, false, false)] // Another tile or another page's navigation.
        [TestCase(true, true, false, false, false)] // A search/caret.
        [TestCase(true, false, false, false, false)] // A search that just lost focus.
        public void MenuShortcutDoesNotStealFocus(bool editable, bool active, bool ownTile, bool tab, bool expected)
        {
            Assert.AreEqual(expected, CommanderHeroIconRow.AllowsShortcutFocus(editable, active, ownTile, tab));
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
            Assert.AreEqual(applies, CommanderHeroIcon.Applies(BoardView.Focus, true, hello, state, local, 1));
            Assert.IsFalse(CommanderHeroIcon.Applies(BoardView.Focus, true, hello, state, local, 0));
            Assert.IsFalse(CommanderHeroIcon.Applies(BoardView.Focus, true, null, state, local, 1));
            Assert.IsFalse(CommanderHeroIcon.Applies(BoardView.Focus, true, hello, null, local, 1));
        }

        [Test]
        public void NoSpectatorsSharedClientsOrStaleSeats()
        {
            var hello = new HelloMessage { gameType = "Commander" };
            var state = Table();
            var local = new HashSet<int>();
            Assert.IsFalse(CommanderHeroIcon.Applies(BoardView.Focus, true, hello, state, null, 0));
            Assert.IsFalse(CommanderHeroIcon.Applies(BoardView.Focus, true, hello, state, local, 0));
            local.Add(0);
            Assert.IsTrue(CommanderHeroIcon.Applies(BoardView.Focus, true, hello, state, local, 0));
            local.Add(1);
            Assert.IsFalse(CommanderHeroIcon.Applies(BoardView.Focus, true, hello, state, local, 0));
            local.Remove(0);
            Assert.IsFalse(CommanderHeroIcon.Applies(BoardView.Focus, true, hello, state, local, 0));
            Assert.IsTrue(CommanderHeroIcon.Applies(BoardView.Focus, true, hello, state, local, 1));
            state.players.RemoveAt(1);
            Assert.IsFalse(CommanderHeroIcon.Applies(BoardView.Focus, true, hello, state, local, 1));
        }

        [Test]
        public void OnlyEliminatingTheOwnerRemovesTheirPin()
        {
            var hello = new HelloMessage { gameType = "Commander" };
            var state = Table(3);
            var local = new HashSet<int> { 2 };
            state.players[0].lost = true;
            Assert.IsTrue(CommanderHeroIcon.Applies(BoardView.Focus, true, hello, state, local, 2));
            state.players[2].lost = true;
            Assert.IsFalse(CommanderHeroIcon.Applies(BoardView.Focus, true, hello, state, local, 2));
        }

        [Test]
        public void NoAmbiguousOrMalformedTables()
        {
            var hello = new HelloMessage { gameType = "Commander" };
            var state = Table();
            var local = new HashSet<int> { 2 };
            state.players[1].id = 2;
            Assert.IsFalse(CommanderHeroIcon.Applies(BoardView.Focus, true, hello, state, local, 2));
            state.players[1].id = 3;
            Assert.IsFalse(CommanderHeroIcon.Applies(BoardView.Focus, true, hello, state, local, 2));
            state.players[1].id = -1;
            Assert.IsFalse(CommanderHeroIcon.Applies(BoardView.Focus, true, hello, state, local, 2));
            state.players[1] = null;
            Assert.IsFalse(CommanderHeroIcon.Applies(BoardView.Focus, true, hello, state, local, 2));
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
