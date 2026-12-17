using System;
using System.Collections.Generic;
using MTGFabric.Game;
using MTGFabric.Protocol;
using MTGFabric.UI;
using NUnit.Framework;
using Result = MTGFabric.Game.CommanderSleeveChoice.WriteResult;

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
            var choice = new CommanderSleeveChoice(null, id => { writes.Add(id); return writes.Count != 2 ? Result.Saved : Result.NotSaved; });
            foreach (string invalid in new[] { null, "", "COMPASS", "card.jpg" })
                Assert.That(choice.TryEquip(invalid), Is.False);
            Assert.That(choice.TryEquip("compass"), Is.True);
            Assert.That(writes, Is.Empty);
            Assert.That(choice.TryEquip("tideweave"), Is.True);
            Assert.That(choice.TryEquip("tideweave"), Is.True);
            Assert.That(new CommanderSleeveChoice(writes[0], _ => Result.NotSaved).Selected, Is.EqualTo("tideweave"));
            Assert.That(choice.TryEquip("compass"), Is.False);
            Assert.That(choice.Selected, Is.EqualTo("tideweave"));
            Assert.That(choice.TryEquip("compass"), Is.True);
            Assert.That(choice.Selected, Is.EqualTo("compass"));
            CollectionAssert.AreEqual(new[] { "tideweave", "compass", "compass" }, writes);
        }

        [TestCase(null, false)]
        [TestCase("", false)]
        [TestCase("compass", false)]
        [TestCase("tideweave", false)]
        [TestCase("old unrecognized value", false)]
        [TestCase(null, true)]
        [TestCase("tideweave", true)]
        public void FailedWriteRestoresRawSlotBeforeAnUnrelatedFlush(string previous, bool setterFailsAfterMutation)
        {
            var cache = new Dictionary<string, string> { ["other"] = "unrelated" };
            if (previous != null) cache["sleeve"] = previous;
            var persisted = new Dictionary<string, string>(cache);
            string Read() => cache.TryGetValue("sleeve", out var v) ? v : null;
            int writes = 0, flushes = 0;
            void Write(string value)
            {
                ++writes;
                if (value == null) cache.Remove("sleeve");
                else cache["sleeve"] = value;
                if (setterFailsAfterMutation && writes == 1) throw new InvalidOperationException("set");
            }

            void Flush()
            {
                if (++flushes == 1 && !setterFailsAfterMutation) throw new InvalidOperationException("save");
                persisted = new Dictionary<string, string>(cache);
            }

            string otherChoice = previous == "tideweave" ? "compass" : "tideweave";
            var choice = new CommanderSleeveChoice(previous,
                id => CommanderSleeveChoice.Store(id, Read, Write, Flush, e => e is InvalidOperationException));
            Assert.That(choice.TryEquip(otherChoice), Is.False);
            Assert.That(choice.Selected, Is.EqualTo(otherChoice == "tideweave" ? "compass" : "tideweave"));
            Assert.That(choice.SaveUncertain, Is.EqualTo(!setterFailsAfterMutation));
            Assert.That(writes, Is.EqualTo(2));
            Assert.That(flushes, Is.EqualTo(setterFailsAfterMutation ? 0 : 1), "Never implicitly retry a failed save");
            Assert.That(Read(), Is.EqualTo(previous));
            Flush(); // next normal or quit-time PlayerPrefs.Save
            Assert.That(persisted.ContainsKey("sleeve"), Is.EqualTo(previous != null));
            if (previous != null) Assert.That(persisted["sleeve"], Is.EqualTo(previous));
            Assert.That(persisted["other"], Is.EqualTo("unrelated"));
        }

        [Test]
        public void UnavailableSnapshotAndRejectedSetterDoNotFlush()
        {
            bool IsStoreError(Exception error) => error is InvalidOperationException;
            var unknown = CommanderSleeveChoice.Store("tideweave", () => throw new InvalidOperationException(),
                _ => Assert.Fail("Write without snapshot"), () => Assert.Fail("Unexpected flush"), IsStoreError);
            Assert.That(unknown, Is.EqualTo(Result.NotSaved));

            var rejected = CommanderSleeveChoice.Store("tideweave", () => "compass", _ => throw new InvalidOperationException(),
                () => Assert.Fail("Flush after refused write"), IsStoreError);
            Assert.That(rejected, Is.EqualTo(Result.NotSaved)); // old value confirmed despite refused rollback
        }

        [TestCase(false)]
        [TestCase(true)]
        public void UnconfirmedRollbackDoesNotClaimTheSavedChoiceAndAllowsExplicitRepair(bool refuseRollback)
        {
            bool firstWrite = true, firstSave = true;
            string slot = "compass";
            int flushes = 0;
            var choice = new CommanderSleeveChoice(slot, id => CommanderSleeveChoice.Store(id, () => slot, next =>
            {
                if (flushes == 1 && firstWrite)
                {
                    firstWrite = false;
                    if (refuseRollback) throw new InvalidOperationException("rollback rejected");
                    return; // simulated refusal without an exception; readback catches it
                }
                slot = next;
            }, () =>
            {
                ++flushes;
                if (firstSave) { firstSave = false; throw new InvalidOperationException("save"); }
            }, error => error is InvalidOperationException));

            Assert.That(choice.TryEquip("tideweave"), Is.False);
            Assert.That(choice.Selected, Is.EqualTo("compass"));
            Assert.That(choice.SaveUncertain, Is.True);
            Assert.That(slot, Is.EqualTo("tideweave"));
            Assert.That(flushes, Is.EqualTo(1));
            Assert.That(choice.TryEquip("compass"), Is.True, "A click on the still-equipped choice is an explicit repair");
            Assert.That(choice.SaveUncertain, Is.False);
            Assert.That(slot, Is.EqualTo("compass"));
            Assert.That(flushes, Is.EqualTo(2));
        }

        [Test]
        public void NoReadbackCannotConfirmSetterRollback()
        {
            int reads = 0, writes = 0;
            string slot = null;
            var result = CommanderSleeveChoice.Store("tideweave",
                () => ++reads == 1 ? slot : throw new InvalidOperationException("verification unavailable"),
                value =>
                {
                    slot = value;
                    if (++writes == 1) throw new InvalidOperationException("set failed");
                },
                () => Assert.Fail("Rejected setter must not flush"),
                error => error is InvalidOperationException);
            Assert.That(slot, Is.Null);
            Assert.That(result, Is.EqualTo(Result.RollbackUnconfirmed));
        }

        [TestCase(null, "compass")]
        [TestCase("old unrecognized value", "compass")]
        [TestCase("tideweave", "tideweave")]
        public void FlushCanCommitThenThrowAndTheStillEquippedChoiceCanExplicitlyRepair(string previous, string equipped)
        {
            string cache = previous, durable = previous;
            int flushes = 0;
            bool IsStoreError(Exception error) => error is InvalidOperationException;
            void Flush()
            {
                durable = cache;
                if (++flushes == 1) throw new InvalidOperationException("save committed then threw");
            }

            Result lastWrite = Result.Saved;
            var choice = new CommanderSleeveChoice(previous,
                id => lastWrite = CommanderSleeveChoice.Store(id, () => cache, value => cache = value, Flush, IsStoreError));
            string attempted = equipped == "compass" ? "tideweave" : "compass";
            Assert.That(choice.TryEquip(attempted), Is.False);
            Assert.That(lastWrite, Is.EqualTo(Result.FlushUnconfirmed));
            Assert.That(cache, Is.EqualTo(previous), "Restore the exact cached slot, including an absent key");
            Assert.That(durable, Is.EqualTo(attempted), "Cache restoration doesn't prove what the failing flush stored");
            Assert.That(flushes, Is.EqualTo(1));
            Assert.That(choice.Selected, Is.EqualTo(equipped));
            Assert.That(choice.SaveUncertain, Is.True);

            Assert.That(choice.TryEquip(equipped), Is.True, "An explicit click on the equipped choice must flush");
            Assert.That(flushes, Is.EqualTo(2));
            Assert.That(durable, Is.EqualTo(equipped));
            Assert.That(choice.SaveUncertain, Is.False);
            Assert.That(choice.TryEquip(equipped), Is.True);
            Assert.That(flushes, Is.EqualTo(2), "Once verified, reselecting the same choice is a no-op again");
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
                Assert.That(CommanderSleeveChoice.Applies(hello, state, local, p.id, liveView: true, ended: false),
                    Is.EqualTo(p.id == 1 && applied));
        }

        [Test]
        public void RetainedBoardFallsBackUntilTheCurrentConnectionHasAppliedItsView()
        {
            var hello = new HelloMessage { gameType = "Commander", seat = 1 };
            var local = new HashSet<int> { 0 };
            var state = new StateMessage { players =
                { new PlayerState { id = 0, libraryCount = 90 }, new PlayerState { id = 1 }, new PlayerState { id = 2 } } };

            string Draw(bool live) => CommanderSleeveChoice.Applies(hello, state, local, 0, live, ended: false)
                ? CommanderSleeveChoice.Tideweave : CommanderSleeveChoice.Compass;

            Assert.That(Draw(true), Is.EqualTo(CommanderSleeveChoice.Tideweave));
            // GameSession retains this same State/ownership while disconnected and while
            // the replacement connection is waiting for its applied OpenView and State.
            Assert.That(Draw(false), Is.EqualTo(CommanderSleeveChoice.Compass));
            Assert.That(Draw(true), Is.EqualTo(CommanderSleeveChoice.Tideweave));
        }

        [TestCase(true, false)]
        [TestCase(false, true)]
        public void EitherGameEndSignalDisablesPersonalizedBack(bool endedSnapshot, bool endedMessage)
        {
            var hello = new HelloMessage { gameType = "Commander" };
            var state = new StateMessage { gameOver = endedSnapshot, players =
                { new PlayerState { id = 0, libraryCount = 90 }, new PlayerState { id = 1 }, new PlayerState { id = 2 } } };

            Assert.That(CommanderSleeveChoice.Applies(hello, state, new HashSet<int> { 0 }, 0, true, endedMessage),
                Is.False);
        }

        [Test]
        public void NegotiatedLocalOwnershipWinsOverHostOrSpectatorLabels()
        {
            var hello = new HelloMessage { gameType = "Commander", seat = 1 };
            var state = new StateMessage { players =
                { new PlayerState { id = 0, libraryCount = 90 }, new PlayerState { id = 1, libraryCount = 80 },
                    new PlayerState { id = 2, libraryCount = 70 } } };

            Assert.That(CommanderSleeveChoice.Applies(hello, state, new HashSet<int>(), 0, true, false), Is.False);
            Assert.That(CommanderSleeveChoice.Applies(hello, state, new HashSet<int> { 2 }, 0, true, false), Is.False);
            Assert.That(CommanderSleeveChoice.Applies(hello, state, new HashSet<int> { 2 }, 2, true, false), Is.True);
        }

        [Test]
        public void RevealCloseAmbiguousAndReassignedSeatsCannotRetainTheSelectedBack()
        {
            var hello = new HelloMessage { gameType = "Commander" };
            var me = new PlayerState { id = 0, libraryCount = 90 };
            var local = new HashSet<int> { 0 };
            var state = new StateMessage { players = { me, new PlayerState { id = 1 }, new PlayerState { id = 2 } } };
            bool Shown() => CommanderSleeveChoice.Applies(hello, state, local, 0, liveView: true, ended: false);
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
            Assert.That(CommanderSleeveChoice.Applies(hello, null, local, 0, liveView: true, ended: false), Is.False);
            Assert.That(CommanderSleeveChoice.Applies(null, state, local, 0, liveView: true, ended: false), Is.False);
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
