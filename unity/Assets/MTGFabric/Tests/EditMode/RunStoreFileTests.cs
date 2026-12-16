using System;
using System.Collections.Generic;
using System.IO;
using MTGFabric.Campaign;
using NUnit.Framework;

namespace MTGFabric.Tests
{
    public class RunStoreFileTests
    {
        string folder, path;

        [SetUp]
        public void SetUp()
        {
            folder = Path.Combine(Path.GetTempPath(), "MTGFabric-RunStore-" + Guid.NewGuid().ToString("N"));
            path = Path.Combine(folder, "run.json");
        }

        [TearDown]
        public void TearDown()
        {
            if (Directory.Exists(folder)) Directory.Delete(folder, true);
        }

        [Test]
        public void FirstSaveCreatesItsFolderAndPreservesTheParty()
        {
            var run = new RunState { floor = 4, status = RunState.Status.Map };
            run.heroes.Add(new Hero { id = "ana", name = "Ana \u2605", gold = 31 });
            run.heroes.Add(new Hero { id = "ben", name = "Ben", gold = 7 });
            Assert.IsNull(RunStore.Load(path));

            RunStore.Save(run, path);

            var saved = RunStore.Load(path);
            Assert.AreEqual(4, saved.floor);
            Assert.AreEqual("Ana \u2605", saved.Hero("ana").name);
            Assert.AreEqual(31, saved.Hero("ana").gold);
            Assert.AreEqual(7, saved.Hero("ben").gold);
            CollectionAssert.AreEquivalent(new[] { path }, Directory.GetFiles(folder));
        }

        [Test]
        public void ReplacingACheckpointKeepsRewardsClaimedAndLeavesUnrelatedFilesAlone()
        {
            var run = new RunState { status = RunState.Status.Reward };
            run.heroes.Add(new Hero { id = "ana" });
            run.rewards["ana"] = new List<string> { "Forest", "Island" };
            RunStore.Save(run, path);
            File.WriteAllText(path + ".tmp", "not this save's temporary file");

            var resumed = RunStore.Load(path);
            Assert.IsTrue(CampaignRules.PickReward(resumed, "ana", "Island"));
            RunStore.Save(resumed, path);

            var next = RunStore.Load(path);
            Assert.IsFalse(CampaignRules.PickReward(next, "ana", "Forest"));
            CollectionAssert.AreEqual(new[] { "Island" }, next.Hero("ana").cards);
            Assert.AreEqual(RunState.Status.Map, next.status);
            Assert.AreEqual("not this save's temporary file", File.ReadAllText(path + ".tmp"));
            CollectionAssert.AreEquivalent(new[] { path, path + ".tmp" }, Directory.GetFiles(folder));
        }

        [Test]
        public void FailedFirstPublishCleansUpWithoutReplacingADirectory()
        {
            Directory.CreateDirectory(path);
            Assert.That(() => RunStore.Save(new RunState(), path),
                Throws.InstanceOf<IOException>().Or.InstanceOf<UnauthorizedAccessException>());
            Assert.IsTrue(Directory.Exists(path));
            Assert.IsEmpty(Directory.GetFiles(folder));
        }

        [Test]
        public void LockedCheckpointSurvivesFailedReplacementAndCanBeRetried()
        {
            if (Path.DirectorySeparatorChar != '\\')
                Assert.Ignore("Windows sharing rules prevent renaming a locked file; Unix allows it.");

            RunStore.Save(new RunState { floor = 3 }, path);
            byte[] before = File.ReadAllBytes(path);
            var next = new RunState { floor = 4 };
            using (File.Open(path, FileMode.Open, FileAccess.Read, FileShare.None))
                Assert.That(() => RunStore.Save(next, path),
                    Throws.InstanceOf<IOException>().Or.InstanceOf<UnauthorizedAccessException>());

            CollectionAssert.AreEqual(before, File.ReadAllBytes(path));
            CollectionAssert.AreEquivalent(new[] { path }, Directory.GetFiles(folder));
            RunStore.Save(next, path);
            Assert.AreEqual(4, RunStore.Load(path).floor);
        }

        [Test]
        public void NullRunCannotEraseTheOnlyCheckpoint()
        {
            RunStore.Save(new RunState { floor = 3 }, path);
            Assert.Throws<ArgumentNullException>(() => RunStore.Save(null, path));
            Assert.AreEqual(3, RunStore.Load(path).floor);
            CollectionAssert.AreEquivalent(new[] { path }, Directory.GetFiles(folder));
        }
    }
}
