using System;
using System.Collections.Generic;
using MTGFabric.Game;
using NUnit.Framework;

namespace MTGFabric.Tests
{
    public sealed class CommanderBackdropChoiceTests
    {
        [TestCase(null, "stone")]
        [TestCase("", "stone")]
        [TestCase("Stone", "stone")]
        [TestCase("ASTRAL", "stone")]
        [TestCase(" astral", "stone")]
        [TestCase("../Mats/Seat0", "stone")]
        [TestCase("stone", "stone")]
        [TestCase("astral", "astral")]
        public void RestoreIsAllowlistedAndReadOnly(string stored, string expected)
        {
            var profile = new CommanderBackdropChoice(stored, _ => Assert.Fail("Opening Settings must not write"));
            Assert.That(profile.Selected, Is.EqualTo(expected));
        }

        [Test]
        public void SaveOncePerChangeRestoreAcrossSessionsAndResetOnlyThisProfile()
        {
            var writes = new List<string>();
            string stored = null;
            CommanderBackdropChoice Open() => new CommanderBackdropChoice(stored, id => { writes.Add(id); stored = id; });
            var local = Open();
            var other = new CommanderBackdropChoice("astral", _ => Assert.Fail("Wrote to another profile"));
            Assert.That(local.Equip("stone"), Is.False);
            Assert.That(local.Equip("astral"), Is.True);
            Assert.That(local.Equip("astral"), Is.False);
            local = Open();
            Assert.That(local.Selected, Is.EqualTo("astral"));
            foreach (var bad in new[] { null, "", "ASTRAL", "Mats/Default", "https://example.invalid" })
                Assert.That(local.Equip(bad), Is.False);
            Assert.That(local.Selected, Is.EqualTo("astral"));
            Assert.That(local.Equip("stone"), Is.True);
            Assert.That(Open().Selected, Is.EqualTo("stone"));
            Assert.That(other.Selected, Is.EqualTo("astral"));
            CollectionAssert.AreEqual(new[] { "astral", "stone" }, writes);
        }

        [Test]
        public void AFailedSaveDoesNotClaimAChange()
        {
            var profile = new CommanderBackdropChoice("stone", _ => throw new InvalidOperationException());
            Assert.Throws<InvalidOperationException>(() => profile.Equip("astral"));
            Assert.That(profile.Selected, Is.EqualTo("stone"));
        }

        [TestCase("stone", true, true, "stone")]
        [TestCase("stone", true, false, "stone")]
        [TestCase("astral", true, true, "astral")]
        [TestCase("astral", true, false, "stone")]
        [TestCase("astral", false, false, null)]
        [TestCase("astral", false, true, null)]
        [TestCase("stone", false, true, null)]
        [TestCase("Mats/Default", true, true, "stone")]
        [TestCase(null, true, true, "stone")]
        public void NeverActivateSharedGeometryWithoutTheExistingStockGuard(string id, bool stone, bool astral, string expected) =>
            Assert.That(CommanderBackdropChoice.Effective(id, stone, astral), Is.EqualTo(expected));
    }
}
