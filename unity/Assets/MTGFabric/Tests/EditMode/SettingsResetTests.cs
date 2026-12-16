using System.Collections.Generic;
using MTGFabric.Game;
using NUnit.Framework;

namespace MTGFabric.Tests
{
    public class SettingsResetTests
    {
        readonly List<string> writes = new();
        SettingsReset reset;
        float volume;
        bool fullscreen, showFps;
        int frameLimit;

        [SetUp]
        public void SetUp()
        {
            writes.Clear();
            volume = 0.72f;
            fullscreen = false;
            frameLimit = 3;
            showFps = true;
            reset = new SettingsReset(
                v => { volume = v; writes.Add("volume"); },
                v => { fullscreen = v; writes.Add("window"); },
                v => { frameLimit = v; writes.Add("frame limit"); },
                v => { showFps = v; writes.Add("fps counter"); },
                () => writes.Add("save"));
        }

        GameSession.YieldOptions stops;
        bool autoPass, afterCast;
        int speed;

        void EnablePlayResets()
        {
            stops = new GameSession.YieldOptions { opponentSpell = false, triggers = true };
            autoPass = afterCast = false;
            speed = 3;
            reset = new SettingsReset(
                _ => Assert.Fail("volume"), _ => Assert.Fail("window"),
                _ => Assert.Fail("frame limit"), _ => Assert.Fail("fps counter"),
                () => writes.Add("save"), v => { speed = v; writes.Add("speed"); },
                () => { writes.Add("read stops"); return stops; },
                (a, b, y) => { autoPass = a; afterCast = b; stops = y; writes.Add("passing"); });
        }

        [Test]
        public void OpponentsOnlyRestoresNormalSpeed()
        {
            EnablePlayResets();
            Assert.That(reset.Request(SettingsReset.Section.Opponents, true), Is.True);
            Assert.That(writes, Is.Empty);
            Assert.That(reset.Confirm(SettingsReset.Section.Opponents, true), Is.True);
            Assert.That(Preferences.SpeedNames[speed], Is.EqualTo("Normal"));
            Assert.That(autoPass || afterCast, Is.False);
            Assert.That(stops.opponentSpell, Is.False);
            CollectionAssert.AreEqual(new[] { "speed", "save" }, writes);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void PassingRestoresOnlyVisibleSwitchesAndKeepsLatestHiddenChoice(bool ignoreAlways)
        {
            EnablePlayResets();
            stops.disableAutoYields = !ignoreAlways;
            Assert.That(reset.Request(SettingsReset.Section.Passing, true), Is.True);
            Assert.That(writes, Is.Empty);
            var previous = stops;
            previous.disableAutoYields = ignoreAlways;
            Assert.That(reset.Confirm(SettingsReset.Section.Passing, true), Is.True);
            Assert.That(reset.Confirm(SettingsReset.Section.Passing, true), Is.False);
            Assert.That(stops, Is.Not.SameAs(previous));
            Assert.That(previous.opponentSpell, Is.False);
            Assert.That(stops.disableAutoYields, Is.EqualTo(ignoreAlways));
            Assert.That(speed, Is.EqualTo(3));
            Assert.That(autoPass && afterCast, Is.True);
            Assert.That(stops.opponentSpell && stops.attackers && stops.targeting && stops.massRemoval, Is.True);
            Assert.That(stops.reveal || stops.triggers, Is.False);
            Assert.That(SettingsReset.PassingChanged(autoPass, afterCast, stops), Is.False);
            CollectionAssert.AreEqual(new[] { "read stops", "passing", "save" }, writes);
        }

        [TestCase(nameof(GameSession.YieldOptions.opponentSpell))]
        [TestCase(nameof(GameSession.YieldOptions.attackers))]
        [TestCase(nameof(GameSession.YieldOptions.targeting))]
        [TestCase(nameof(GameSession.YieldOptions.massRemoval))]
        [TestCase(nameof(GameSession.YieldOptions.reveal))]
        [TestCase(nameof(GameSession.YieldOptions.triggers))]
        public void EachVisibleInterruptCanIndependentlyEnableReset(string field)
        {
            var y = new GameSession.YieldOptions { disableAutoYields = true };
            Assert.That(SettingsReset.PassingChanged(true, true, y), Is.False);
            var f = typeof(GameSession.YieldOptions).GetField(field);
            f.SetValue(y, !(bool)f.GetValue(y));
            Assert.That(SettingsReset.PassingChanged(true, true, y), Is.True);
        }

        [Test]
        public void BothPriorityOptionsIndependentlyEnableReset()
        {
            var y = new GameSession.YieldOptions();
            Assert.That(SettingsReset.PassingChanged(false, true, y), Is.True);
            Assert.That(SettingsReset.PassingChanged(true, false, y), Is.True);
            Assert.That(SettingsReset.PassingChanged(true, true, y), Is.False);
            Assert.That(SettingsReset.PassingChanged(false, false, null), Is.False);
        }

        [TestCase(SettingsReset.Section.Opponents)]
        [TestCase(SettingsReset.Section.Passing)]
        public void UnsupportedCancelledOrStalePlayResetDoesNotTouchPreferences(SettingsReset.Section section)
        {
            Assert.That(reset.Request(section, true), Is.False, "Legacy caller has no gameplay setters");
            EnablePlayResets();
            Assert.That(reset.Request(section, false), Is.False);
            Assert.That(reset.Request(section, true), Is.True);
            reset.Cancel();
            Assert.That(reset.Confirm(section, true), Is.False);
            Assert.That(reset.Request(section, true), Is.True);
            Assert.That(reset.Confirm(section, false), Is.False);
            Assert.That(reset.Pending, Is.Null);
            Assert.That(reset.Confirm(section, true), Is.False);
            Assert.That(writes, Is.Empty);
        }

        [Test]
        public void LostStopDataDoesNotOverwriteAnUnknownHiddenChoice()
        {
            EnablePlayResets();
            Assert.That(reset.Request(SettingsReset.Section.Passing, true), Is.True);
            stops = null;
            Assert.That(reset.Confirm(SettingsReset.Section.Passing, true), Is.False);
            Assert.That(reset.Pending, Is.Null);
            CollectionAssert.AreEqual(new[] { "read stops" }, writes);
        }

        [Test]
        public void SoundResetRequiresConfirmationAndOnlyChangesVolume()
        {
            Assert.That(reset.Request(SettingsReset.Section.Sound, true), Is.True);
            Assert.That(writes, Is.Empty);
            Assert.That(reset.Confirm(SettingsReset.Section.Sound, true), Is.True);
            Assert.That(volume, Is.EqualTo(0.35f));
            Assert.That(fullscreen, Is.False);
            Assert.That(frameLimit, Is.EqualTo(3));
            Assert.That(showFps, Is.True);
            CollectionAssert.AreEqual(new[] { "volume", "save" }, writes);
        }

        [Test]
        public void DisplayResetChangesOnlyTheThreeListedPreferences()
        {
            Assert.That(reset.Request(SettingsReset.Section.Display, true), Is.True);
            Assert.That(writes, Is.Empty);
            Assert.That(reset.Confirm(SettingsReset.Section.Display, true), Is.True);
            Assert.That(fullscreen, Is.True);
            Assert.That(Preferences.FrameLimitNames[frameLimit], Is.EqualTo("Monitor"));
            Assert.That(showFps, Is.False);
            Assert.That(volume, Is.EqualTo(0.72f));
            CollectionAssert.AreEqual(new[] { "window", "frame limit", "fps counter", "save" }, writes);
        }

        [Test]
        public void ConfirmationWithoutRequestOrAfterCancellationDoesNotWrite()
        {
            Assert.That(reset.Confirm(SettingsReset.Section.Display, true), Is.False);
            Assert.That(reset.Request(SettingsReset.Section.Display, true), Is.True);
            reset.Cancel();
            Assert.That(reset.Pending, Is.Null);
            Assert.That(reset.Confirm(SettingsReset.Section.Display, true), Is.False);
            Assert.That(writes, Is.Empty);
        }

        [Test]
        public void SwitchingScopeCannotConfirmTheFormerScopeOrRepeatTheNewOne()
        {
            reset.Request(SettingsReset.Section.Sound, true);
            reset.Request(SettingsReset.Section.Display, true);
            Assert.That(reset.Confirm(SettingsReset.Section.Sound, true), Is.False);
            Assert.That(writes, Is.Empty);
            Assert.That(reset.Confirm(SettingsReset.Section.Display, true), Is.True);
            Assert.That(reset.Confirm(SettingsReset.Section.Display, true), Is.False);
            CollectionAssert.AreEqual(new[] { "window", "frame limit", "fps counter", "save" }, writes);
        }

        [Test]
        public void UnsupportedSectionsAndAlreadyDefaultSettingsRemainInactive()
        {
            var unsupported = (SettingsReset.Section)99;
            Assert.That(reset.Request(unsupported, true), Is.False);
            Assert.That(reset.Confirm(unsupported, true), Is.False);
            Assert.That(reset.Request(SettingsReset.Section.Sound, false), Is.False);
            Assert.That(reset.Pending, Is.Null);
            Assert.That(writes, Is.Empty);
        }

        [Test]
        public void SettingsAlreadyRestoredWhileWaitingDoNotWriteOrStayArmed()
        {
            Assert.That(reset.Request(SettingsReset.Section.Sound, true), Is.True);
            Assert.That(reset.Confirm(SettingsReset.Section.Sound, false), Is.False);
            Assert.That(reset.Pending, Is.Null);
            Assert.That(reset.Confirm(SettingsReset.Section.Sound, true), Is.False);
            Assert.That(writes, Is.Empty);
        }
    }
}
