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
