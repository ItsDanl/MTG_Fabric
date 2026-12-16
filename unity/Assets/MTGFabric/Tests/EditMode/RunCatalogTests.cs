using System;
using System.IO;
using System.Linq;
using MTGFabric.Campaign;
using NUnit.Framework;

namespace MTGFabric.Tests
{
    public class RunCatalogTests
    {
        const string FirstId = "74d11f6112344c36ad05f216185c1d9a";
        const string SecondId = "b71b5f7dbb924bb5b7d543b95c68afdf";
        const string ThirdId = "78c4fbc733e04ab0a697cb1736e2075c";
        static readonly DateTime Then = new DateTime(2026, 11, 27, 14, 15, 16, DateTimeKind.Utc);
        string root;

        [SetUp]
        public void SetUp() =>
            root = Path.Combine(Path.GetTempPath(), "MTGFabric-RunCatalog-" + Guid.NewGuid().ToString("N"));

        [TearDown]
        public void TearDown()
        {
            if (Directory.Exists(root)) Directory.Delete(root, true);
        }

        string Write(string relative, string text, DateTime? lastWrite = null)
        {
            string file = Path.Combine(root, relative);
            Directory.CreateDirectory(Path.GetDirectoryName(file));
            File.WriteAllText(file, text);
            if (lastWrite.HasValue) File.SetLastWriteTimeUtc(file, lastWrite.Value);
            return file;
        }

        static RunState Active(string name = "Ana") => new RunState
        {
            status = RunState.Status.Room, room = "shop", act = 2, floor = 4, difficulty = "Hard",
            current = new Encounter { kind = Encounter.Kinds.Elite, enemy = "Goblin" },
            joinCode = "not-for-catalog",
            heroes =
            {
                new Hero { id = "ana", name = name, hp = 6, maxHp = 12, deck = { "Forest" } },
                new Hero { id = "ally", name = "Ally", ai = true, hp = 9, maxHp = 13 },
            },
        };

        string Slot(string id) => Path.Combine(RunCatalog.SlotsFolder, id + ".json");

        [Test]
        public void DiscoveringAnEmptyLibraryDoesNotCreateIt()
        {
            var catalog = RunCatalog.Discover(root);

            Assert.IsEmpty(catalog.Checkpoints);
            Assert.IsFalse(catalog.SlotsDirectoryUnavailable);
            Assert.IsFalse(Directory.Exists(root));
        }

        [Test]
        public void LegacyRunIsDiscoverableInPlaceWithoutMigratingIt()
        {
            const string old = "{\"version\":2,\"gold\":80,\"heroes\":[{\"id\":\"ana\",\"name\":\"Ana\"}]}";
            string legacy = Write("run.json", old, Then);

            var entry = RunCatalog.Discover(root).Checkpoints.Single();

            Assert.AreEqual(RunCatalog.LegacyId, entry.Id);
            Assert.IsTrue(entry.IsLegacy);
            Assert.AreEqual(RunCheckpointAvailability.Resumable, entry.Availability);
            Assert.AreEqual(RunState.Status.Lobby, entry.Status);
            Assert.AreEqual(1, entry.Act);
            Assert.AreEqual(0, entry.Floor);
            Assert.IsNull(entry.Difficulty, "legacy saves can omit it");
            Assert.AreEqual("Ana", entry.Party.Single().Name);
            Assert.AreEqual(Then, entry.LastWriteUtc);
            Assert.AreEqual(old, File.ReadAllText(legacy));
            Assert.AreEqual(Then, File.GetLastWriteTimeUtc(legacy));
            Assert.IsFalse(Directory.Exists(Path.Combine(root, RunCatalog.SlotsFolder)));
            Assert.AreEqual(80, RunStore.Load(legacy).Hero("ana").gold, "existing resume still upgrades this in memory");
        }

        [Test]
        public void IndependentSlotIdsAndWriteTimesControlOrderingNotPartyNames()
        {
            var run = Active();
            Write(Slot(SecondId), RunStore.ToJson(run), Then.AddMinutes(1));
            Write(Slot(FirstId), RunStore.ToJson(run), Then.AddMinutes(1));
            Write("run.json", RunStore.ToJson(Active("Former run")), Then);

            var entries = RunCatalog.Discover(root).Checkpoints;
            CollectionAssert.AreEqual(new[] { FirstId, SecondId, RunCatalog.LegacyId }, entries.Select(c => c.Id));
            var entry = entries[0];
            Assert.IsFalse(entry.IsLegacy);
            Assert.AreEqual(RunCheckpointAvailability.Resumable, entry.Availability);
            Assert.AreEqual(RunCheckpointProblem.None, entry.Problem);
            Assert.AreEqual(RunState.Status.Room, entry.Status);
            Assert.AreEqual("shop", entry.Room);
            Assert.AreEqual(2, entry.Act);
            Assert.AreEqual(4, entry.Floor);
            Assert.AreEqual("Hard", entry.Difficulty);
            Assert.AreEqual(Encounter.Kinds.Elite, entry.EncounterKind);
            Assert.AreEqual("Goblin", entry.EncounterEnemy);
            CollectionAssert.AreEqual(new[] { "Ana", "Ally" }, entry.Party.Select(h => h.Name));
            Assert.IsFalse(entry.Party[0].IsAi);
            Assert.IsTrue(entry.Party[1].IsAi);
            Assert.AreEqual(6, entry.Party[0].Health);
            Assert.AreEqual(12, entry.Party[0].MaxHealth);

            run.heroes[0].name = "Renamed";
            Write(Slot(FirstId), RunStore.ToJson(run), Then.AddMinutes(2));
            var renamed = RunCatalog.Discover(root).Checkpoints[0];
            Assert.AreEqual(FirstId, renamed.Id);
            Assert.AreEqual("Renamed", renamed.Party[0].Name);
            Assert.AreEqual("Ana", entry.Party[0].Name, "catalog snapshots are independent");
        }

        [TestCase(RunState.Status.Won)]
        [TestCase(RunState.Status.Lost)]
        public void FinishedRunsStayVisibleButCannotBeResumed(string status)
        {
            var run = Active();
            run.status = status;
            Write(Slot(FirstId), RunStore.ToJson(run), Then);

            var entry = RunCatalog.Discover(root).Checkpoints.Single();

            Assert.AreEqual(RunCheckpointAvailability.Completed, entry.Availability);
            Assert.AreEqual(status, entry.Status);
            Assert.AreEqual(RunCheckpointProblem.None, entry.Problem);
            Assert.AreEqual(2, entry.Party.Count);
        }

        [Test]
        public void InvalidOrFutureSavesAreReportedWithoutHidingAnIntactNeighbor()
        {
            const string broken = "{\"heroes\":[";
            string brokenPath = Write(Slot(FirstId), broken, Then.AddHours(2));
            Write(Slot(SecondId), RunStore.ToJson(Active()), Then);
            Write(Slot(ThirdId), "{\"version\":999,\"heroes\":[{\"id\":\"ana\"}]}", Then.AddHours(1));
            Write("run.json", "{\"version\":3,\"heroes\":[{\"id\":\"ana\",\"deck\":false}]}", Then.AddMinutes(30));

            var entries = RunCatalog.Discover(root).Checkpoints;

            CollectionAssert.AreEqual(new[] { FirstId, ThirdId, RunCatalog.LegacyId, SecondId }, entries.Select(c => c.Id));
            CollectionAssert.AreEqual(new[]
            {
                RunCheckpointAvailability.Unavailable, RunCheckpointAvailability.Unavailable,
                RunCheckpointAvailability.Unavailable, RunCheckpointAvailability.Resumable,
            }, entries.Select(c => c.Availability));
            Assert.AreEqual(RunCheckpointProblem.InvalidSave, entries[0].Problem);
            Assert.AreEqual(RunCheckpointProblem.UnsupportedVersion, entries[1].Problem);
            Assert.AreEqual(RunCheckpointProblem.InvalidSave, entries[2].Problem);
            Assert.IsEmpty(entries[0].Party);
            Assert.AreEqual(broken, File.ReadAllText(brokenPath));
        }

        [TestCase("{}")]
        [TestCase("{\"heroes\":[{\"id\":\"ana\"}],\"status\":\"unknown\"}")]
        [TestCase("{\"heroes\":[{\"id\":\"ana\"},{\"id\":\"ana\"}]}")]
        [TestCase("{\"heroes\":[{\"id\":\"ally\",\"ai\":true}]}")]
        [TestCase("{\"heroes\":[null]}")]
        [TestCase("{\"heroes\":[{\"id\":\"not/an/id\"}]}")]
        [TestCase("{\"status\":\"fight\",\"heroes\":[{\"id\":\"ana\"}]}")]
        public void InvalidHeadersNeverLookLikeAnEmptyLobby(string json)
        {
            Write("run.json", json);

            var entry = RunCatalog.Discover(root).Checkpoints.Single();

            Assert.AreEqual(RunCheckpointAvailability.Unavailable, entry.Availability);
            Assert.AreEqual(RunCheckpointProblem.InvalidSave, entry.Problem);
        }

        [Test]
        public void TemporaryOrNestedFilesAndInvalidIdsAreNotSlots()
        {
            string active = RunStore.ToJson(Active());
            Write(Slot(FirstId), active);
            Write(Slot(SecondId) + ".tmp", active);
            Write(Slot(SecondId) + ".previous", active);
            Write(RunCatalog.SlotsFolder + "/ordinary-filename.json", active);
            Write(RunCatalog.SlotsFolder + "/nested/" + SecondId + ".json", active);
            Write(Slot(ThirdId.ToUpperInvariant()), active);
            Write(SecondId + ".json", active);

            var entries = RunCatalog.Discover(root).Checkpoints;
            Assert.AreEqual(FirstId, entries.Single().Id);
        }

        [Test]
        public void ABlockedSlotDirectoryDoesNotHideTheLegacyRun()
        {
            Write("run.json", RunStore.ToJson(Active()));
            string occupied = Write(RunCatalog.SlotsFolder, "this path isn't a directory");

            var catalog = RunCatalog.Discover(root);

            Assert.AreEqual(RunCatalog.LegacyId, catalog.Checkpoints.Single().Id);
            Assert.IsTrue(catalog.SlotsDirectoryUnavailable);
            Assert.AreEqual("this path isn't a directory", File.ReadAllText(occupied));
        }

        [Test]
        public void SelectedLegacyRunLoadsAndUpgradesInMemoryWithoutWritingIt()
        {
            const string old = "{\"version\":2,\"gold\":80,\"joinCode\":\"party-code\",\"heroes\":[{\"id\":\"ana\"}]}";
            string original = Write("run.json", old, Then);
            var selection = RunCatalog.Discover(root).Checkpoints.Single();

            Assert.IsTrue(RunCatalog.TryReadResumable(root, selection, out var run, out string path));

            Assert.AreEqual(original, path);
            Assert.AreEqual(3, run.version);
            Assert.AreEqual(80, run.Hero("ana").gold);
            Assert.AreEqual("party-code", run.joinCode, "the normal host resume payload still has its invite identity");
            Assert.AreEqual(old, File.ReadAllText(original));
            Assert.AreEqual(Then, File.GetLastWriteTimeUtc(original));
            Assert.IsFalse(Directory.Exists(Path.Combine(root, RunCatalog.SlotsFolder)));
        }

        [Test]
        public void ReplacedSlotRequiresAReselectionEvenIfItsTimestampDidNotChange()
        {
            string original = Write(Slot(FirstId), RunStore.ToJson(Active("Ana")), Then);
            var selected = RunCatalog.Discover(root).Checkpoints.Single();
            Write(Slot(FirstId), RunStore.ToJson(Active("Ben")), Then);

            Assert.IsFalse(RunCatalog.TryReadResumable(root, selected, out var staleRun, out string stalePath));
            Assert.IsNull(staleRun);
            Assert.IsNull(stalePath);

            var refreshed = RunCatalog.Discover(root).Checkpoints.Single();
            Assert.AreEqual(selected.Id, refreshed.Id);
            Assert.AreEqual(selected.LastWriteUtc, refreshed.LastWriteUtc);
            Assert.IsTrue(RunCatalog.TryReadResumable(root, refreshed, out var run, out string path));
            Assert.AreEqual(original, path);
            Assert.AreEqual("Ben", run.Hero("ana").name);
        }

        [Test]
        public void DeletedOrFinishedCheckpointCannotResolveAsANewRun()
        {
            var finished = Active();
            finished.status = RunState.Status.Lost;
            Write(Slot(FirstId), RunStore.ToJson(finished), Then);
            string missing = Write(Slot(SecondId), RunStore.ToJson(Active()), Then);
            var rows = RunCatalog.Discover(root).Checkpoints;
            File.Delete(missing);

            foreach (var row in rows)
            {
                Assert.IsFalse(RunCatalog.TryReadResumable(root, row, out var run, out string path));
                Assert.IsNull(run);
                Assert.IsNull(path);
            }
            Assert.IsFalse(File.Exists(missing));
            Assert.IsFalse(File.Exists(Path.Combine(root, "run.json")), "no fallback writes or runs");
        }

        [Test]
        public void ASaveLockedOnWindowsIsUnavailableUntilTheNextScan()
        {
            if (Path.DirectorySeparatorChar != '\\') Assert.Ignore("Windows exclusive file sharing case.");
            string file = Write(Slot(FirstId), RunStore.ToJson(Active()));
            Write(Slot(SecondId), RunStore.ToJson(Active("Ben")));
            var selected = RunCatalog.Discover(root).Checkpoints.Single(c => c.Id == FirstId);

            using (File.Open(file, FileMode.Open, FileAccess.Read, FileShare.None))
            {
                Assert.IsFalse(RunCatalog.TryReadResumable(root, selected, out _, out _));
                var entries = RunCatalog.Discover(root).Checkpoints;
                Assert.AreEqual(RunCheckpointProblem.Unreadable, entries.Single(c => c.Id == FirstId).Problem);
                Assert.AreEqual(RunCheckpointAvailability.Resumable, entries.Single(c => c.Id == SecondId).Availability);
            }

            var recovered = RunCatalog.Discover(root).Checkpoints.Single(c => c.Id == FirstId);
            Assert.AreEqual(RunCheckpointAvailability.Resumable, recovered.Availability);
        }
    }
}
