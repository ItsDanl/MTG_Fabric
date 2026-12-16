using System;
using System.Collections.Generic;
using MTGFabric.Game;
using MTGFabric.Protocol;
using MTGFabric.UI;
using NUnit.Framework;

namespace MTGFabric.Tests
{
    public sealed class CommanderSleeveTests
    {
        [TestCase(null, "compass")]
        [TestCase("", "compass")]
        [TestCase("../Tideweave", "compass")]
        [TestCase("Tideweave", "compass")]
        [TestCase("tideweave ", "compass")]
        [TestCase("compass", "compass")]
        [TestCase("tideweave", "tideweave")]
        public void RestoreOnlyBuiltInIdsWithoutWriting(string input, string expected)
        {
            var choice = new CommanderSleeveChoice(input, _ => throw new Exception("unexpected write"));
            Assert.That(choice.Selected, Is.EqualTo(expected));
        }

        [Test]
        public void EquipSaveRefreshResetAndFailedWrite()
        {
            var writes = new List<string>();
            var choice = new CommanderSleeveChoice(null, id => { writes.Add(id); return writes.Count != 2; });
            foreach (string invalid in new[] { null, "", "COMPASS", "card.jpg" })
                Assert.That(choice.TryEquip(invalid), Is.False);
            Assert.That(choice.TryEquip("compass"), Is.True);
            Assert.That(writes, Is.Empty);
            Assert.That(choice.TryEquip("tideweave"), Is.True);
            Assert.That(choice.TryEquip("tideweave"), Is.True);
            Assert.That(new CommanderSleeveChoice(writes[0], _ => false).Selected, Is.EqualTo("tideweave"));
            Assert.That(choice.TryEquip("compass"), Is.False);
            Assert.That(choice.Selected, Is.EqualTo("tideweave"));
            Assert.That(choice.TryEquip("compass"), Is.True);
            Assert.That(choice.Selected, Is.EqualTo("compass"));
            CollectionAssert.AreEqual(new[] { "tideweave", "compass", "compass" }, writes);
        }

        [TestCase("Commander", 3, 1, true)]
        [TestCase("Commander", 4, 99, true)]
        [TestCase("Commander", 5, 60, true)]
        [TestCase("Commander", 2, 99, false)]
        [TestCase("Commander", 4, 0, false)]
        [TestCase("Commander", 4, -2, false)]
        [TestCase("Standard", 4, 60, false)]
        [TestCase("Campaign", 4, 60, false)]
        [TestCase(null, 4, 60, false)]
        public void OnlyMultiplayerCommanderOwnLibrary(string mode, int seats, int count, bool applied)
        {
            var state = new StateMessage();
            for (int i = 0; i < seats; ++i)
                state.players.Add(new PlayerState { id = i, libraryCount = count });
            var hello = new HelloMessage { gameType = mode };
            var local = new HashSet<int> { 1 };
            foreach (var p in state.players)
                Assert.That(CommanderSleeveChoice.Applies(hello, state, local, p.id), Is.EqualTo(p.id == 1 && applied));
        }

        [Test]
        public void RevealCloseAmbiguousAndReassignedSeatsCannotRetainTheSelectedBack()
        {
            var hello = new HelloMessage { gameType = "Commander" };
            var me = new PlayerState { id = 0, libraryCount = 90 };
            var local = new HashSet<int> { 0 };
            var state = new StateMessage { players = { me, new PlayerState { id = 1 }, new PlayerState { id = 2 } } };
            bool Shown() => CommanderSleeveChoice.Applies(hello, state, local, 0);
            Assert.That(Shown(), Is.True);
            me.libraryTopId = 0; // existence, never identity, controls the veto
            Assert.That(Shown(), Is.False);
            me.libraryTopId = null;
            Assert.That(Shown(), Is.True);
            me.lost = true;
            Assert.That(Shown(), Is.False);
            me.lost = false;
            local.Add(1);
            Assert.That(Shown(), Is.False);
            local.Remove(0);
            Assert.That(Shown(), Is.False);
            local.Clear();
            Assert.That(Shown(), Is.False);
            local.Add(0);
            state.players.Add(new PlayerState { id = 0, libraryCount = 40 });
            Assert.That(Shown(), Is.False);
            state.players.RemoveAt(3);
            me.id = 9;
            Assert.That(Shown(), Is.False);
            Assert.That(CommanderSleeveChoice.Applies(hello, null, local, 0), Is.False);
            Assert.That(CommanderSleeveChoice.Applies(null, state, local, 0), Is.False);
        }

        [Test]
        public void SinglePrintHasRoundedOutlineAndTwoVisibleThreadsAtLibraryScale()
        {
            var px = CommanderSleeveArt.Raster();
            const int w = CommanderSleeveArt.Width, h = CommanderSleeveArt.Height;
            Assert.That(px.Length, Is.EqualTo(w * h));
            CollectionAssert.AreEqual(px, CommanderSleeveArt.Raster());
            Assert.That(px[0].a, Is.Zero);
            Assert.That(px[w * h - 1].a, Is.Zero);
            // Box-filter into the displayed 40 x 56 library at 720p. Both colored
            // bands must survive downsampling in the center above the count chip.
            int gold = 0, teal = 0;
            for (int y = 14; y < 42; ++y)
            for (int x = 7; x < 33; ++x)
            {
                int n = 0, r = 0, g = 0, b = 0;
                for (int j = y * h / 56; j < (y + 1) * h / 56; ++j)
                for (int i = x * w / 40; i < (x + 1) * w / 40; ++i)
                {
                    var c = px[j * w + i];
                    if (c.a != 255) Assert.Fail("translucent center");
                    n++; r += c.r; g += c.g; b += c.b;
                }
                if (r > 140 * n && r - b > 50 * n) gold++;
                if (g > 140 * n && g - r > 50 * n) teal++;
            }
            Assert.That(gold, Is.GreaterThan(36));
            Assert.That(teal, Is.GreaterThan(36));
        }

        [TestCase("sleeves")]
        [TestCase("card back")]
        [TestCase("reset compass")]
        [TestCase("personalization tideweave")]
        public void SearchFindsTheEquippedLibraryRow(string query)
        {
            var search = new SettingsSearch<string>();
            search.Section("style", "Personalization");
            search.Add("sleeve", CommanderSleeveRow.Search);
            var visible = new List<string>();
            search.Apply(query, (name, on) => { if (on) visible.Add(name); });
            CollectionAssert.AreEquivalent(new[] { "style", "sleeve" }, visible);
        }
    }
}
