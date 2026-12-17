using System;
using System.Collections.Generic;
using MTGFabric.Game;
using MTGFabric.UI;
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

        [TestCase("stone", CommanderDeckBackdrop.Mat.Astral, true, true, "Deck override: Astral.", "1 / 2 set the default.")]
        [TestCase("astral", CommanderDeckBackdrop.Mat.Astral, true, true, "Deck override: Astral.", "1 / 2 set the default.")]
        [TestCase("astral", CommanderDeckBackdrop.Mat.Stone, true, false, "Deck override: Stone.", "Astral art unavailable.")]
        [TestCase("stone", CommanderDeckBackdrop.Mat.Astral, true, false, "Deck override: Astral.", "No Astral art. Uses Stone.")]
        [TestCase("astral", null, true, false, "For decks that inherit.", "No Astral art. Uses Stone.")]
        [TestCase("stone", null, true, false, "For decks that inherit.", "Astral art unavailable.")]
        [TestCase("astral", CommanderDeckBackdrop.Mat.Astral, false, true, "Deck override: Astral.", "Usual table; no built-in art.")]
        public void ProfileScopeExplainsTheBoundDeckAndTheSameFallbackAsTheTable(string profile,
            CommanderDeckBackdrop.Mat? deck, bool stone, bool astral, string owner, string detail)
        {
            var (scope, caption) = CommanderBackdropRow.Describe(profile, deck, stone, astral);
            Assert.That(scope.Split('\n'), Is.EqualTo(new[] { owner, "Commander Focus (3+).", detail }));
            if (!stone || !astral)
            {
                Assert.That(scope, Does.Not.Contain("1 / 2"));
                Assert.That(caption, Is.EqualTo(profile == "astral" ? "Astral saved (no art)" : "Astral unavailable"));
            }
        }

        [Test]
        public void SearchCanFindTheProfileDefaultAndDeckOverrideWithoutFindingSleeves()
        {
            var search = new SettingsSearch<string>();
            search.Section("Heading", "Personalization");
            search.Add("Row", CommanderBackdropRow.Search);
            Assert.IsTrue(search.Apply("profile tabletop", (_, _) => { }));
            Assert.IsTrue(search.Apply("deck override", (_, _) => { }));
            Assert.IsTrue(search.Apply("inherit default", (_, _) => { }));
            Assert.IsFalse(search.Apply("sleeve", (_, _) => { }));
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
