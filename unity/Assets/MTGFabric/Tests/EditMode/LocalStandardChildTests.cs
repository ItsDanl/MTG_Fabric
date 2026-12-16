using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using MTGFabric.App;
using MTGFabric.Engine;
using MTGFabric.Protocol;
using NUnit.Framework;

namespace MTGFabric.Tests
{
    /// <summary>In-memory transport and disposable filesystem only. No executable or listener is started.</summary>
    public sealed class LocalStandardChildTests
    {
        // Keep the production launch seam internal; no arbitrary endpoint or mock server in the app API.
        static readonly Type Child = typeof(ForgeConnection).Assembly.GetType("MTGFabric.Engine.LocalStandardChild", true);
        const BindingFlags Private = BindingFlags.NonPublic | BindingFlags.Instance;
        const string Ready = "READY LOCAL-STANDARD 127.0.0.1:41973";
        const string Header = "{\"type\":\"hello\",\"gameType\":\"Standard\",\"protocolVersion\":2,\"seat\":1}\n";

        static object Call(object target, string method, params object[] args)
        {
            var flags = target == null ? BindingFlags.NonPublic | BindingFlags.Static : Private;
            try { return Child.GetMethod(method, flags).Invoke(target, args); }
            catch (TargetInvocationException error) { throw error.InnerException; }
        }

        static IDisposable NewChild(string root, string first, string second) =>
            (IDisposable)Activator.CreateInstance(Child, Private, null, new object[] { root, first, second }, null);

        static MemoryStream Input(string text) => new MemoryStream(Encoding.ASCII.GetBytes(text));

        sealed class OwnerPipe : MemoryStream
        {
            public byte[] Buffer;
            public bool Fail;
            public bool Canonical;

            public override void Write(byte[] buffer, int offset, int count)
            {
                Buffer = buffer;
                Canonical = offset == 0 && count == StandardChildHandshake.StartRecordLength
                    && buffer[0] == 'M' && buffer[count - 1] == '\n' && !buffer.Contains((byte)'\r');
                if (Fail) throw new IOException();
            }
        }

        [TestCase(false)]
        [TestCase(true)]
        public void StartUsesOneBinaryRecordAndWipesTheActualWriteBufferEvenOnFailure(bool fail)
        {
            using var pipe = new OwnerPipe { Fail = fail };
            using var proof = new StandardChildHandshake();
            if (fail) Assert.Throws<IOException>(() => Call(null, "WriteStart", pipe, proof));
            else Call(null, "WriteStart", pipe, proof);
            Assert.That(pipe.Canonical, Is.True);
            Assert.That(pipe.Buffer.All(b => b == 0), Is.True);
            Assert.That(pipe.CanWrite, Is.True, "closing the owner pipe revokes the child");
        }

        [Test]
        public void DiagnosticsDoNotSelectAnEndpointOrGrowTheLineBuffer()
        {
            using var proof = new StandardChildHandshake();
            Call(null, "WriteStart", Stream.Null, proof);
            using var input = Input("diagnostic " + Ready + "\n" + new string('x', 65536) + "\n" + Ready + "\r\n");
            Assert.That(Call(null, "ReadReady", input, proof), Is.EqualTo(41973));
            Assert.That(proof.IsAuthenticated, Is.False);
        }

        [TestCase("READY - waiting for clients")]
        [TestCase("READY LOCAL-STANDARD 0.0.0.0:41973")]
        [TestCase(Ready + "\r\r")]
        [TestCase(Ready + "  ")]
        public void MalformedReadyCannotFallBackToAnotherServer(string unexpected)
        {
            using var proof = new StandardChildHandshake();
            Call(null, "WriteStart", Stream.Null, proof);
            using var input = Input(unexpected + "\n" + Ready + "\n");
            Assert.Throws<InvalidDataException>(() => Call(null, "ReadReady", input, proof));
            Assert.That(proof.IsAuthenticated, Is.False);
        }

        [Test]
        public void MissingLfOrOversizedFrameFailsClosed()
        {
            using var incomplete = Input("ACCEPT");
            Assert.Throws<EndOfStreamException>(() => Call(null, "ReadFrame", incomplete));
            using var oversized = Input(new string('X', StandardChildHandshake.MaxFrameBytes) + "\n" + Header);
            Assert.Throws<InvalidDataException>(() => Call(null, "ReadFrame", oversized));
            Assert.That(oversized.Position, Is.EqualTo(StandardChildHandshake.MaxFrameBytes));
        }

        sealed class Duplex : MemoryStream
        {
            public int Writes;
            public Duplex(string incoming) : base(Encoding.ASCII.GetBytes(incoming)) { }
            public override void Write(byte[] buffer, int offset, int count) => Writes++;
        }

        [TestCase(false)]
        [TestCase(true)]
        public void CoalescedAcceptHelloAndStatePreserveExactBoundaries(bool badAccept)
        {
            // Same Java vector as StandardChildHandshakeTests. One read-ahead would swallow game JSON.
            const string prefix = StandardChildHandshake.ProtocolMagic;
            const string session = "00112233445566778899aabbccddeeff";
            const string challenge = prefix + " CHALLENGE " + session
                + " 202122232425262728292a2b2c2d2e2f303132333435363738393a3b3c3d3e3f"
                + " 404142434445464748494a4b4c4d4e4f505152535455565758595a5b5c5d5e5f"
                + " c6a8d27966f4291c330cc4dd4b156733d7ff188c9fef2841026fcf075bb39265\n";
            string accept = prefix + " ACCEPT " + session + " " + (badAccept ? "0" : "d")
                + "b361f4f52b4482e81b7c9cfd282c24766f0cefed84066489cb8b0b63b5bb9dd\n";
            var material = Enumerable.Range(0, 16).Select(i => (byte)(i * 17))
                .Concat(Enumerable.Range(0, 64).Select(i => (byte)i)).ToArray();
            using var proof = (StandardChildHandshake)Activator.CreateInstance(typeof(StandardChildHandshake),
                Private, null, new object[] { material }, null);
            Call(null, "WriteStart", Stream.Null, proof);
            Assert.That(proof.TryReadReady(Ready, out _), Is.True);
            const string state = "{\"type\":\"state\",\"turn\":1}";
            using var peer = new Duplex(challenge + accept + Header + state + "\n");
            if (badAccept) Assert.Throws<InvalidDataException>(() => Call(null, "Authenticate", peer, proof));
            else Call(null, "Authenticate", peer, proof);
            Assert.That(peer.Writes, Is.EqualTo(2), "only HELLO and PROVE");
            Assert.That(proof.IsAuthenticated, Is.EqualTo(!badAccept));
            Assert.That(peer.Position, Is.EqualTo(challenge.Length + accept.Length));
            if (badAccept) return;
            var hello = (HelloMessage)Call(null, "ReadHello", peer);
            Assert.That(hello.gameType, Is.EqualTo("Standard"));
            Assert.That(peer.Position, Is.EqualTo(challenge.Length + accept.Length + Header.Length));
            using var json = new StreamReader(peer);
            Assert.That(json.ReadLine(), Is.EqualTo(state));
            Assert.That(json.ReadLine(), Is.Null);
        }

        [TestCase("gameType", "\"Commander\"")]
        [TestCase("protocolVersion", "999")]
        [TestCase("seat", "2")]
        [TestCase("token", "\"invalid\"")]
        [TestCase("gameId", "\"other\"")]
        [TestCase("enginePid", "9")]
        [TestCase("type", "\"state\"")]
        public void RejectsIncompatibleOrRejoinableFirstMessage(string key, string value)
        {
            var message = Newtonsoft.Json.Linq.JObject.Parse(Header);
            message[key] = Newtonsoft.Json.Linq.JToken.Parse(value);
            using var input = Input(message.ToString(Newtonsoft.Json.Formatting.None) + "\n");
            Assert.Throws<InvalidDataException>(() => Call(null, "ReadHello", input));
        }

        [Test]
        public void CancelledOrExpiredAttemptCannotLaunchOrReuseAnEndpoint()
        {
            using var child = NewChild(null, null, null);
            Call(child, "Cancel", true); // callback used by the absolute startup/authentication deadline
            Call(child, "Cancel", false);
            Assert.Throws<OperationCanceledException>(() => Call(child, "Open", new object[] { null }));
            Assert.That(Child.GetField("process", Private).GetValue(child), Is.Null);
        }

        [Test]
        public void ShutdownWaitsForOwnedReaderSignalsWithoutAMainThreadContinuation()
        {
            var finishing = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            var workers = new List<Task<bool>> { Task.FromResult(true), finishing.Task };
            var reader = new Thread(() => finishing.SetResult(true)) { IsBackground = true };
            reader.Start();
            Assert.That(Call(null, "WaitForCleanup", workers, 2000), Is.True);
            Assert.That(workers, Is.Empty);
            Assert.That(Call(null, "WaitForCleanup", workers, 0), Is.True, "OnDestroy may follow OnApplicationQuit");
        }

        [Test]
        public void ExpiredBudgetOrIncompleteDeletionIsNotReportedAsClean()
        {
            var stalled = new TaskCompletionSource<bool>();
            var workers = new List<Task<bool>> { Task.FromResult(true), stalled.Task };
            Assert.That(Call(null, "WaitForCleanup", workers, 0), Is.False);
            Assert.That(workers, Is.Empty);
            workers.Add(Task.FromResult(false));
            Assert.That(Call(null, "WaitForCleanup", workers, 100), Is.False);
            Assert.That(workers, Is.Empty);
        }

        static string RetryNotice(List<Task<bool>> owned) => (string)typeof(FabricApp)
            .GetMethod("LocalStandardRetryNotice", BindingFlags.NonPublic | BindingFlags.Static)
            .Invoke(null, new object[] { owned });

        [Test]
        public void ImmediateRetryDoesNotWaitForThePreviousOwnedReader()
        {
            // Never complete on a worker or within the guard: it must return while the owned
            // cleanup is still pending. Only a later click after completion may prune the task.
            var delayed = new TaskCompletionSource<bool>();
            var owned = new List<Task<bool>> { delayed.Task };
            Assert.That(RetryNotice(owned), Is.EqualTo("Finishing the previous game; try again."));
            Assert.That(owned, Is.EqualTo(new[] { delayed.Task }));
            Assert.That(delayed.Task.IsCompleted, Is.False);
            delayed.SetResult(true);
            Assert.That(RetryNotice(owned), Is.Null);
            Assert.That(owned, Is.Empty);
            Assert.That(RetryNotice(owned), Is.Null);
        }

        [TestCase("false")]
        [TestCase("faulted")]
        [TestCase("canceled")]
        public void FailedCleanupRefusesReplacementWithAnExplicitRestartNotice(string failure)
        {
            var delayed = new TaskCompletionSource<bool>();
            var owned = new List<Task<bool>> { delayed.Task };
            switch (failure)
            {
                case "false": delayed.SetResult(false); break;
                case "faulted": delayed.SetException(new IOException("private path must not escape")); break;
                case "canceled": delayed.SetCanceled(); break;
            }
            Assert.That(RetryNotice(owned), Is.EqualTo(
                "The previous Standard game could not finish cleanup. Restart MTG Fabric before trying again."));
            Assert.That(owned, Is.EqualTo(new[] { delayed.Task }));
            _ = delayed.Task.Exception; // observe synthetic fault without surfacing details
        }

        sealed class Fixture : IDisposable
        {
            public readonly string Root = Path.Combine(Path.GetTempPath(), "local game test " + Guid.NewGuid().ToString("N"));
            public string Human => Path.Combine(Root, "private-file-A.txt");
            public string Ai => Path.Combine(Root, "private-file-B.txt");

            public const string Entry = "mtgbridge/human/LocalStandardServer.class";
            public const string Bounds = "mtgbridge/human/LocalStandardDeckBounds.class";
            public string Jar => Path.Combine(Root, "bridge", "target", "mtg-bridge.jar");
            public string Standard => Path.Combine(Root, "build", "forge-gui", "res", "formats", "Sanctioned", "Standard.txt");
            // The reviewed Forge fixture, intentionally independent of the machine's real game installation.
            public const string Catalog =
                "[format]\n" +
                "Name:Standard\n" +
                "Order:101\n" +
                "Subtype:Standard\n" +
                "Type:Sanctioned\n" +
                "Sets:WOE, LCI, MKM, OTJ, BIG, BLB, DSK, FDN, DFT, TDM, FIN, EOE, SPM, TLA, ECL, TMT, SOS, MSH, HOB, FRA, TRK\n" +
                "Banned:Abuelo's Awakening; Badgermole Cub; Cori-Steel Cutter; Gran-Gran; Heartfire Hero; Hopeless Nightmare; Monstrous Rage; Proft's Eidetic Memory; Screaming Nemesis; Stormchaser's Talent; This Town Ain't Big Enough; Up the Beanstalk; Vivi Ornitier\n";

            public Fixture()
            {
                foreach (string relative in new[] { ForgeServerSettings.PackageMarker, "runtime/bin/java.exe",
                    "bridge/target/lib/forge-core-test.jar", "bridge/target/lib/forge-ai-test.jar",
                    "bridge/target/lib/forge-gui-test.jar", "bridge/target/lib/forge-game-test.jar",
                    "build/forge-gui/res/cardsfolder/cardsfolder.zip", "build/forge-gui/res/formats/Sanctioned/Standard.txt" })
                {
                    string file = Path.Combine(Root, relative);
                    Directory.CreateDirectory(Path.GetDirectoryName(file));
                    File.WriteAllText(file, "inert fixture");
                }
                Bridge(Entry, Bounds);
                File.WriteAllText(Standard, Catalog);
                File.WriteAllText(Human, "Deck\n60 Mountain\n");
                File.WriteAllText(Ai, "Deck\n60 Plains\n");
            }

            public void Bridge(params string[] entries)
            {
                using var file = File.Create(Jar);
                using var archive = new ZipArchive(file, ZipArchiveMode.Create);
                foreach (string entry in entries)
                {
                    using var output = archive.CreateEntry(entry).Open();
                    byte[] header = { 0xca, 0xfe, 0xba, 0xbe, 0, 0, 0, 61 };
                    output.Write(header, 0, header.Length);
                }
            }

            public void Dispose() => Directory.Delete(Root, true);
        }

        static bool Available(string root) => (bool)Call(null, "IsAvailable", root);

        [Test]
        public void PassiveMarkerCheckNeedsNoPomOrDecksAndWritesNothing()
        {
            using var fixture = new Fixture();
            File.Delete(fixture.Human);
            File.Delete(fixture.Ai);
            string[] Before() => Directory.GetFileSystemEntries(fixture.Root, "*", SearchOption.AllDirectories)
                .OrderBy(p => p).ToArray();
            var original = Before();
            Assert.That(Available(fixture.Root), Is.True);
            Assert.That(Before(), Is.EqualTo(original));
            File.WriteAllText(fixture.Standard, Fixture.Catalog.Replace("\n", "\r\n"));
            Assert.That(Available(fixture.Root), Is.True, "Java canonicalizes CRLF");
            File.AppendAllText(fixture.Standard, "unexpected change");
            Assert.That(Available(fixture.Root), Is.False, "an earlier verdict cannot mask an updated catalog");
        }

        [TestCase("bridge/target/mtg-bridge.jar")]
        [TestCase("bridge/target/lib/forge-ai-test.jar")]
        [TestCase("bridge/target/lib/forge-core-test.jar")]
        [TestCase("bridge/target/lib/forge-gui-test.jar")]
        [TestCase("bridge/target/lib/forge-game-test.jar")]
        [TestCase("runtime/bin/java.exe")]
        [TestCase("package.txt")]
        [TestCase("build/forge-gui/res/cardsfolder/cardsfolder.zip")]
        [TestCase("build/forge-gui/res/formats/Sanctioned/Standard.txt")]
        public void MissingInstalledInputsFailBothChecksBeforeAnySnapshots(string relative)
        {
            using var fixture = new Fixture();
            File.Delete(Path.Combine(fixture.Root, relative));
            AssertUnavailable(fixture);
        }

        [TestCase("ordinary")]
        [TestCase("unbounded-experimental")]
        [TestCase("different-case")]
        [TestCase("different-case-bounds")]
        [TestCase("duplicate")]
        [TestCase("duplicate-bounds")]
        [TestCase("corrupt")]
        [TestCase("oversize")]
        [TestCase("oversize-catalog")]
        [TestCase("different-catalog")]
        public void RejectsStaleOrAmbiguousEngineMetadata(string scenario)
        {
            using var fixture = new Fixture();
            switch (scenario)
            {
                case "ordinary": fixture.Bridge("mtgbridge/human/HumanGameServer.class"); break;
                case "unbounded-experimental": fixture.Bridge(Fixture.Entry); break;
                case "different-case": fixture.Bridge(Fixture.Entry.ToLowerInvariant(), Fixture.Bounds); break;
                case "different-case-bounds": fixture.Bridge(Fixture.Entry, Fixture.Bounds.ToLowerInvariant()); break;
                case "duplicate": fixture.Bridge(Fixture.Entry, Fixture.Entry, Fixture.Bounds); break;
                case "duplicate-bounds": fixture.Bridge(Fixture.Entry, Fixture.Bounds, Fixture.Bounds); break;
                case "corrupt": File.WriteAllText(fixture.Jar, "invalid ZIP"); break;
                case "oversize":
                    using (var file = File.OpenWrite(fixture.Jar)) file.SetLength(4 * 1024 * 1024 + 1);
                    break;
                case "oversize-catalog": File.WriteAllText(fixture.Standard, new string('X', 16385)); break;
                case "different-catalog": File.WriteAllText(fixture.Standard, Fixture.Catalog.Replace("WOE,", "C21,")); break;
            }
            AssertUnavailable(fixture);
        }

        static void AssertUnavailable(Fixture fixture)
        {
            Assert.That(Available(fixture.Root), Is.False);
            using var child = NewChild(fixture.Root, fixture.Human, fixture.Ai);
            Assert.Catch<Exception>(() => Call(child, "Prepare"));
            Assert.That(Child.GetField("scratch", Private).GetValue(child), Is.Null);
        }

        [TestCase(null)]
        [TestCase("")]
        [TestCase("relative/engine")]
        public void InvalidRootCannotAdvertiseStandard(string root) => Assert.That(Available(root), Is.False);

        [Test]
        public void DedicatedLaunchUsesOnlyOwnedCopiesAndAnEmptyPrivateProfileThenCleansUp()
        {
            using var fixture = new Fixture();
            using var child = NewChild(fixture.Root, fixture.Human, fixture.Ai);
            var start = (ProcessStartInfo)Call(child, "Prepare");
            string scratch = start.WorkingDirectory;
            Assert.That(start.UseShellExecute, Is.False);
            Assert.That(start.RedirectStandardInput && start.RedirectStandardOutput && start.RedirectStandardError, Is.True);
            Assert.That(start.Arguments, Does.Contain("mtgbridge.human.LocalStandardServer --local-standard-v1 --bind 127.0.0.1 --port 0"));
            Assert.That(start.Arguments, Does.Not.Contain("private-file-").And.Not.Contain("--config")
                .And.Not.Contain("--code").And.Not.Contain(StandardChildHandshake.ProtocolMagic));
            foreach (string name in new[] { "HOME", "TEMP", "USERPROFILE", "APPDATA", "LOCALAPPDATA" })
            {
                string path = Path.Combine(scratch, "profile", name);
                Assert.That(start.EnvironmentVariables[name], Is.EqualTo(path));
                Assert.That(Directory.GetFileSystemEntries(path), Is.Empty);
            }
            foreach (string name in new[] { "JAVA_TOOL_OPTIONS", "JDK_JAVA_OPTIONS", "_JAVA_OPTIONS", "CLASSPATH" })
                Assert.That(start.EnvironmentVariables.ContainsKey(name), Is.False);
            Assert.That(start.EnvironmentVariables["TMP"], Is.EqualTo(start.EnvironmentVariables["TEMP"]));
            File.WriteAllText(fixture.Human, "changed after launch");
            Assert.That(File.ReadAllText(Path.Combine(scratch, "human.txt")), Is.EqualTo("Deck\n60 Mountain\n"));
            Assert.That(File.ReadAllBytes(Path.Combine(scratch, "ai.txt")), Is.EqualTo(File.ReadAllBytes(fixture.Ai)));
            File.WriteAllText(Path.Combine(scratch, "profile", "HOME", "test-setting"), "test");
            Assert.Throws<InvalidOperationException>(() => Call(child, "Prepare"));
            child.Dispose();
            Assert.That(Directory.Exists(scratch), Is.False);
            Assert.That(File.ReadAllText(fixture.Human), Is.EqualTo("changed after launch"));
            Assert.That(File.Exists(fixture.Ai), Is.True);
        }

        [TestCase(0)]
        [TestCase(262145)]
        public void BadSecondSnapshotDoesNotStrandPrivateFirstSnapshot(int length)
        {
            using var fixture = new Fixture();
            File.WriteAllBytes(fixture.Ai, new byte[length]);
            using var child = NewChild(fixture.Root, fixture.Human, fixture.Ai);
            Assert.Throws<InvalidDataException>(() => Call(child, "Prepare"));
            var scratch = (string)Child.GetField("scratch", Private).GetValue(child);
            Assert.That(File.Exists(Path.Combine(scratch, "human.txt")), Is.True);
            child.Dispose();
            Assert.That(Directory.Exists(scratch), Is.False);
            Assert.That(File.Exists(fixture.Human), Is.True);
        }

        [Test]
        public void RefusesProfileOverridesBeforeCreatingAnyScratch()
        {
            using var fixture = new Fixture();
            File.WriteAllText(Path.Combine(fixture.Root, "build", "forge-gui", "forge.profile.properties"), "override");
            Assert.That(Available(fixture.Root), Is.False);
            using var child = NewChild(fixture.Root, fixture.Human, fixture.Ai);
            Assert.Throws<InvalidDataException>(() => Call(child, "Prepare"));
            Assert.That(Child.GetField("scratch", Private).GetValue(child), Is.Null);
        }
    }
}
