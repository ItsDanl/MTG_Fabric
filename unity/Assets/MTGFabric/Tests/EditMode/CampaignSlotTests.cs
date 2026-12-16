using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using MTGFabric.Campaign;
using NUnit.Framework;

namespace MTGFabric.Tests
{
    /// <summary>Exercises real campaign hosts on ephemeral local ports, using only a fresh temp directory.</summary>
    public class CampaignSlotTests
    {
        string root;
        string Legacy => Path.Combine(root, "run.json");
        string Slot(string id) => Path.Combine(root, RunCatalog.SlotsFolder, id + ".json");

        [SetUp]
        public void SetUp()
        {
            root = Path.GetFullPath(Path.Combine(Path.GetTempPath(), "MTGFabric-Slots-" + Guid.NewGuid().ToString("N")));
            Directory.CreateDirectory(root);
        }

        [TearDown]
        public void TearDown()
        {
            string temp = Path.GetFullPath(Path.GetTempPath()).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            Assert.AreEqual(temp, Path.GetDirectoryName(root));
            Assert.IsTrue(Path.GetFileName(root).StartsWith("MTGFabric-Slots-", StringComparison.Ordinal));
            if (Directory.Exists(root)) Directory.Delete(root, true);
        }

        CampaignHost Host(RunCheckpoint selected = null, string code = "new-code", string name = "New Host") =>
            CampaignHost.OpenSlot(0, root, selected, code, name, null, "Hard");

        RunCheckpoint Read(string id) => RunCatalog.Discover(root).Checkpoints.Single(c => c.Id == id);

        static RunState Lobby(string name, string code) => new RunState
        {
            difficulty = "Easy",
            joinCode = code,
            heroes = new List<Hero> { new Hero { id = "original", name = name, gold = 11 } },
        };

        [Test]
        public void CreatesTwoNewSlotsWithoutReplacingLegacyAndUpdatesOnlyTheChosenOne()
        {
            RunStore.Save(Lobby("Legacy Host", "legacy-code"), Legacy);
            string legacyBefore = File.ReadAllText(Legacy);
            using var a = Host(code: "one");
            var first = RunCatalog.Discover(root).Checkpoints.Single(c => !c.IsLegacy);
            Assert.AreEqual(RunCheckpointAvailability.Resumable, first.Availability, "new lobby is saved before showing");
            Assert.IsTrue(Guid.TryParseExact(first.Id, "N", out _));
            Assert.AreEqual("one", RunStore.Load(Slot(first.Id)).joinCode);
            Assert.AreEqual("Hard", RunStore.Load(Slot(first.Id)).difficulty);

            using var b = Host(code: "two");
            var second = RunCatalog.Discover(root).Checkpoints.Single(c => !c.IsLegacy && c.Id != first.Id);
            string secondBefore = File.ReadAllText(Slot(second.Id));
            a.Rename(a.MyHeroId, "Renamed first");
            Assert.AreEqual("Renamed first", RunStore.Load(Slot(first.Id)).heroes[0].name);
            Assert.AreEqual(secondBefore, File.ReadAllText(Slot(second.Id)));
            Assert.AreEqual(legacyBefore, File.ReadAllText(Legacy));
            Assert.AreEqual(2, Directory.GetFiles(Path.GetDirectoryName(Slot(first.Id))).Length, "no abandoned staging files");
        }

        [Test]
        public void ResumesLegacyInPlacePreservingInviteSeatDifficultyAndOldGold()
        {
            var original = Lobby("Original Host", "legacy-code");
            original.version = 2;
            original.gold = 77;
            RunStore.Save(original, Legacy);
            string before = File.ReadAllText(Legacy);

            using var host = Host(Read(RunCatalog.LegacyId));
            Assert.AreEqual("original", host.MyHeroId);
            Assert.AreEqual("legacy-code", host.Run.joinCode);
            Assert.AreEqual("Easy", host.Run.difficulty);
            Assert.AreEqual(77, host.Run.heroes[0].gold);
            Assert.AreEqual(before, File.ReadAllText(Legacy), "resume itself is not a migration on disk");
            host.Rename(host.MyHeroId, "Legacy still here");
            Assert.IsFalse(Directory.Exists(Path.Combine(root, RunCatalog.SlotsFolder)));
            Assert.AreEqual("Legacy still here", RunStore.Load(Legacy).heroes[0].name);
            Assert.AreEqual(77, RunStore.Load(Legacy).heroes[0].gold);
        }

        [Test]
        public void FightCompletionSavesOnlyTheSelectedSlotAndCompletedRunCannotResume()
        {
            RunStore.Save(Lobby("Other", "legacy-code"), Legacy);
            string legacyBefore = File.ReadAllText(Legacy);
            string id = Guid.NewGuid().ToString("N");
            var fight = Lobby("Fighter", "existing-code");
            fight.status = RunState.Status.Fight;
            fight.difficulty = "Hard";
            fight.current = new Encounter { id = 25, kind = Encounter.Kinds.Battle, enemy = "Test opponent" };
            RunStore.Save(fight, Slot(id));
            using (var host = Host(Read(id)))
            {
                Assert.AreEqual("existing-code", host.Run.joinCode);
                Assert.AreEqual(RunState.Status.Fight, host.Run.status);
                host.FightOver(false, new Dictionary<string, int> { ["original"] = 0 });
            }
            var checkpoint = Read(id);
            Assert.AreEqual(RunCheckpointAvailability.Completed, checkpoint.Availability);
            Assert.AreEqual(RunState.Status.Lost, RunStore.Load(Slot(id)).status);
            Assert.AreEqual(1, RunStore.Load(Slot(id)).stats.fights.Count);
            Assert.AreEqual(legacyBefore, File.ReadAllText(Legacy));
            Assert.Throws<InvalidDataException>(() => { using var rejected = Host(checkpoint); });
        }

        [Test]
        public void StaleMissingAndCorruptChoicesAreNeverReplacedWithNewRuns()
        {
            string id = Guid.NewGuid().ToString("N");
            RunStore.Save(Lobby("Original", "original-code"), Slot(id));
            var selected = Read(id);
            RunStore.Save(Lobby("New generation", "updated-code"), Slot(id));
            string newer = File.ReadAllText(Slot(id));
            Assert.Throws<InvalidDataException>(() => { using var rejected = Host(selected); });
            Assert.AreEqual(newer, File.ReadAllText(Slot(id)));

            File.WriteAllText(Slot(id), "{not JSON");
            var corrupt = Read(id);
            Assert.AreEqual(RunCheckpointAvailability.Unavailable, corrupt.Availability);
            Assert.Throws<InvalidDataException>(() => { using var rejected = Host(corrupt); });
            Assert.AreEqual("{not JSON", File.ReadAllText(Slot(id)));

            File.Delete(Slot(id)); // fixture only
            Assert.Throws<InvalidDataException>(() => { using var rejected = Host(selected); });
            Assert.IsEmpty(RunCatalog.Discover(root).Checkpoints, "refusing resume never creates a new lobby");
        }

        [Test]
        public void AClosedHostCannotRewriteItsOldCheckpointAfterTheSameSlotIsResumed()
        {
            using var old = Host();
            var checkpoint = RunCatalog.Discover(root).Checkpoints.Single();
            old.Dispose();
            using var current = Host(checkpoint);
            current.Rename(current.MyHeroId, "Fresh session");
            old.Rename(old.MyHeroId, "Late callback");
            Assert.AreEqual("Fresh session", RunStore.Load(Slot(checkpoint.Id)).heroes[0].name);
        }

        [Test]
        public void AnUnavailableSlotFolderDoesNotFallBackToLegacy()
        {
            RunStore.Save(Lobby("Legacy", "legacy-code"), Legacy);
            string before = File.ReadAllText(Legacy);
            File.WriteAllText(Path.Combine(root, RunCatalog.SlotsFolder), "not a folder");
            Assert.Throws<IOException>(() => { using var rejected = Host(); });
            Assert.AreEqual(before, File.ReadAllText(Legacy));
            Assert.IsTrue(RunCatalog.Discover(root).SlotsDirectoryUnavailable);
        }

        [Test]
        public void AnInitialCheckpointCollisionCannotReplaceTheExistingFile()
        {
            string path = Slot(Guid.NewGuid().ToString("N"));
            RunStore.Save(Lobby("Retained", "retained-code"), path);
            string before = File.ReadAllText(path);
            var write = typeof(CampaignHost).GetMethod("WriteFirstCheckpoint", BindingFlags.Static | BindingFlags.NonPublic);
            var error = Assert.Throws<TargetInvocationException>(() => write.Invoke(null, new object[] { Lobby("Other", "other-code"), path }));
            Assert.IsInstanceOf<IOException>(error.InnerException);
            Assert.AreEqual(before, File.ReadAllText(path));
            Assert.AreEqual(new[] { path }, Directory.GetFiles(Path.GetDirectoryName(path)));
        }
    }
}
