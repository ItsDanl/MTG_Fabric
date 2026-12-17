using System.Collections.Generic;
using MTGFabric.Game;
using MTGFabric.UI;
using NUnit.Framework;
using UnityEngine;

namespace MTGFabric.Tests
{
    public sealed class CommanderSleeveKeyboardTests
    {
        [TestCase(KeyCode.Alpha5, CommanderSleeveChoice.Compass)]
        [TestCase(KeyCode.Keypad5, CommanderSleeveChoice.Compass)]
        [TestCase(KeyCode.Alpha6, CommanderSleeveChoice.Tideweave)]
        [TestCase(KeyCode.Keypad6, CommanderSleeveChoice.Tideweave)]
        public void OnlyAdvertisedKeyDownEquips(KeyCode key, string sleeve)
        {
            bool Pressed(KeyCode k) => k == key;
            Assert.That(CommanderSleeveRow.Shortcut(Pressed, Pressed), Is.EqualTo(sleeve));
            Assert.That(CommanderSleeveRow.Shortcut(_ => false, Pressed), Is.Null, "Held keys must not repeat");
        }

        [Test]
        public void DoesNotClaimOtherDigitsOrCommands()
        {
            for (int i = 0; i < 10; ++i)
            {
                if (i == 5 || i == 6) continue;
                Assert.That(CommanderSleeveRow.Shortcut(k => k == KeyCode.Alpha0 + i || k == KeyCode.Keypad0 + i, _ => false), Is.Null);
            }
            Assert.That(CommanderSleeveRow.Shortcut(k => k == KeyCode.Space || k == KeyCode.Return, _ => false), Is.Null);
        }

        [Test]
        public void RejectsModifiedOrCompetingPressesEvenIfReleasedThisFrame()
        {
            foreach (var other in new[] { KeyCode.LeftShift, KeyCode.RightShift, KeyCode.LeftControl, KeyCode.RightControl,
                KeyCode.LeftAlt, KeyCode.RightAlt, KeyCode.LeftCommand, KeyCode.RightCommand, KeyCode.LeftWindows, KeyCode.RightWindows,
                KeyCode.Mouse0, KeyCode.Mouse1, KeyCode.Mouse2, KeyCode.F2, KeyCode.Escape, KeyCode.Tab, KeyCode.Space, KeyCode.Return,
                KeyCode.KeypadEnter, KeyCode.Alpha1, KeyCode.Keypad2, KeyCode.Alpha3, KeyCode.Keypad4, KeyCode.Keypad6 })
            {
                Assert.That(CommanderSleeveRow.Shortcut(k => k == KeyCode.Alpha5, k => k == other), Is.Null, "Held " + other);
                Assert.That(CommanderSleeveRow.Shortcut(k => k == KeyCode.Alpha5 || k == other, _ => false), Is.Null, "Down " + other);
            }
        }

        [Test]
        public void BothDirectionsMapToExistingProfileAndNeverWriteTwice()
        {
            var writes = new List<string>();
            var profile = new CommanderSleeveChoice(null, id => { writes.Add(id); return CommanderSleeveChoice.WriteResult.Saved; });
            foreach (var key in new[] { KeyCode.Keypad6, KeyCode.Alpha6, KeyCode.Alpha5 })
                Assert.That(profile.TryEquip(CommanderSleeveRow.Shortcut(k => k == key, _ => false)), Is.True);
            CollectionAssert.AreEqual(new[] { "tideweave", "compass" }, writes);
        }
    }
}
