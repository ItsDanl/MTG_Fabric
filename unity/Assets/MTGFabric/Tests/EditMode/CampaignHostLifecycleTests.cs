using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Threading;
using MTGFabric.Campaign;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

namespace MTGFabric.Tests
{
    /// <summary>The actual campaign host, with guests on loopback and a disposable checkpoint.</summary>
    public class CampaignHostLifecycleTests
    {
        const string HostId = "ana", Ben = "ben", Cam = "cam";
        string folder, path, code;

        [SetUp]
        public void SetUp()
        {
            string suffix = Guid.NewGuid().ToString("N");
            folder = Path.Combine(Path.GetTempPath(), "MTGFabric-CampaignHost-" + suffix);
            path = Path.Combine(folder, "run.json");
            code = suffix.Substring(0, 8);
        }

        [TearDown]
        public void TearDown()
        {
            if (Directory.Exists(folder)) Directory.Delete(folder, true);
        }

        static RunState Fixture(string status) => new RunState
        {
            status = status,
            seed = 17,
            heroes =
            {
                new Hero { id = HostId, name = "Ana", gold = 31 },
                new Hero { id = Ben, name = "Ben", gold = 20 },
                new Hero { id = Cam, name = "Cam", gold = 12 },
            },
            // Do not depend on disk content or external card searches to deal the next floor.
            hand = { new Encounter { id = 1, kind = Encounter.Kinds.Campfire } },
        };

        CampaignHost Start(RunState resume, out int port)
        {
            // Test setup persists only the initial fixture. Reopens use the real on-disk checkpoint.
            if (!File.Exists(path))
            {
                resume.joinCode = code;
                RunStore.Save(resume, path);
            }
            var selected = RunCatalog.Discover(folder).Checkpoints.Single(c => c.IsLegacy);
            // CampaignHost does not expose its bound port. Use an OS-assigned one and retry a bind race only.
            Exception last = null;
            for (int i = 0; i < 4; i++)
            {
                var probe = new TcpListener(IPAddress.Loopback, 0);
                try
                {
                    probe.Start();
                    port = ((IPEndPoint)probe.LocalEndpoint).Port;
                }
                finally { probe.Stop(); }
                try { return CampaignHost.OpenSlot(port, folder, selected, code, "Ana", folder, bindAddress: IPAddress.Loopback); }
                catch (SocketException e) when (e.SocketErrorCode == SocketError.AddressAlreadyInUse) { last = e; }
            }
            throw new InvalidOperationException("Could not bind the test campaign host.", last);
        }

        Guest Join(int port, string heroId, bool allowSaveFailure = false)
        {
            var tcp = new TcpClient();
            try
            {
                tcp.Connect(IPAddress.Loopback, port);
                var guest = new Guest(new LineLink(tcp), allowSaveFailure);
                guest.Send("hello", ("code", code), ("heroId", heroId));
                return guest;
            }
            catch
            {
                tcp.Dispose();
                throw;
            }
        }

        sealed class Guest : IDisposable
        {
            readonly LineLink link;
            readonly bool allowSaveFailure;
            public Guest(LineLink link, bool allowSaveFailure)
            {
                this.link = link;
                this.allowSaveFailure = allowSaveFailure;
            }
            public bool Open => link.Open;
            public string Problem { get; private set; }
            public readonly List<string> Messages = new List<string>();
            public string HeroId { get; private set; }
            public RunState View { get; private set; }

            public void Send(string type, params (string field, string value)[] args)
            {
                var message = new JObject { ["type"] = type };
                foreach (var arg in args) message[arg.field] = arg.value;
                link.Send(message.ToString(Formatting.None));
            }

            public void Pump()
            {
                while (link.Incoming.TryDequeue(out string line))
                {
                    var message = JObject.Parse(line);
                    string type = (string)message["type"];
                    Messages.Add(type);
                    switch (type)
                    {
                        case "welcome": HeroId = (string)message["heroId"]; break;
                        case "run": View = message["run"].ToObject<RunState>(); break;
                        case "error":
                            Problem = (string)message["message"];
                            if (!allowSaveFailure) Assert.Fail(Problem);
                            break;
                    }
                }
            }

            public void Dispose() => link.Dispose();
        }

        static void PumpUntil(CampaignHost host, string waitingFor, Func<bool> done, params Guest[] guests)
        {
            var timeout = Stopwatch.StartNew();
            while (timeout.Elapsed < TimeSpan.FromSeconds(5))
            {
                host.Pump();
                foreach (var guest in guests) guest.Pump();
                if (done()) return;
                Thread.Sleep(5);
            }
            Assert.Fail("Timed out waiting for " + waitingFor);
        }

        static string OnlyOwner(RunState run, string card)
        {
            Assert.That(run.inventory, Does.Not.Contain(card), "The shared copy must be gone");
            Assert.That(run.heroes.Sum(h => h.cards.Count(c => c == card)), Is.EqualTo(1),
                "Exactly one hero should get the existing single copy");
            return run.heroes.Single(h => h.cards.Contains(card)).id;
        }

        [Test]
        public void TwoGuestsCannotBothGrabTheSameDepositedCopy()
        {
            const string card = "Opt";
            var run = Fixture(RunState.Status.Map);
            run.Hero(HostId).cards.Add(card);
            using var host = Start(run, out int port);
            using var ben = Join(port, Ben);
            using var cam = Join(port, Cam);
            PumpUntil(host, "both returned seats", () => ben.HeroId == Ben && cam.HeroId == Cam
                && ben.View != null && cam.View != null, ben, cam);

            host.Share(CampaignRules.Kinds.Card, card);
            PumpUntil(host, "both guests to see the same shared copy", () =>
                ben.View.inventory.Count(c => c == card) == 1 && cam.View.inventory.Count(c => c == card) == 1, ben, cam);

            ben.Send("grab", ("kind", CampaignRules.Kinds.Card), ("what", card));
            cam.Send("grab", ("kind", CampaignRules.Kinds.Card), ("what", card));
            // A later accepted command on each TCP stream proves both preceding grabs were processed.
            ben.Send("name", ("name", "Ben done"));
            cam.Send("name", ("name", "Cam done"));
            bool Processed(RunState state) =>
                state.Hero(Ben).name == "Ben done" && state.Hero(Cam).name == "Cam done";
            PumpUntil(host, "both processed attempts to be broadcast", () =>
                Processed(host.Run) && Processed(ben.View) && Processed(cam.View), ben, cam);

            string winner = OnlyOwner(host.Run, card);
            Assert.That(winner, Is.EqualTo(Ben).Or.EqualTo(Cam));
            Assert.That(OnlyOwner(ben.View, card), Is.EqualTo(winner));
            Assert.That(OnlyOwner(cam.View, card), Is.EqualTo(winner));
            Assert.That(OnlyOwner(RunStore.Load(path), card), Is.EqualTo(winner));
        }

        [Test]
        public void AReplacedCheckpointPausesTheHostAndDoesNotBroadcastUnsavedState()
        {
            var fixture = Fixture(RunState.Status.Lobby);
            using var host = Start(fixture, out int port);
            using var ben = Join(port, Ben, allowSaveFailure: true);
            PumpUntil(host, "the guest to see the committed host", () => ben.View?.Hero(HostId)?.name == "Ana", ben);

            var restored = Fixture(RunState.Status.Lobby);
            restored.Hero(HostId).name = "External restore";
            RunStore.Save(restored, path);
            host.Rename(HostId, "Unsaved host change");
            PumpUntil(host, "the guest to get an explicit pause notice", () => ben.Problem != null, ben);

            Assert.AreEqual("External restore", RunStore.Load(path).Hero(HostId).name);
            Assert.AreEqual("Ana", ben.View.Hero(HostId).name, "the guest still has the last published state");
            StringAssert.Contains("paused", ben.Problem);
        }

        [Test]
        public void AStaleHostDoesNotWelcomeAReplacementForTheGuestsSavedIdentity()
        {
            var oldLobby = Fixture(RunState.Status.Lobby);
            oldLobby.heroes.RemoveAll(hero => hero.id == Ben);
            using var stale = Start(oldLobby, out int port);
            var current = Fixture(RunState.Status.Map);
            current.joinCode = code;
            RunStore.Save(current, path);
            string before = File.ReadAllText(path);

            // The client remembers Ben; the old lobby would allocate a different id, but must not tell it to.
            using var guest = Join(port, Ben, allowSaveFailure: true);
            PumpUntil(stale, "the stale lobby to give a failure and close the unaccepted connection",
                () => guest.Problem != null && !guest.Open, guest);
            Assert.IsNull(guest.HeroId, "a rejected welcome must not overwrite the client's saved seat");
            Assert.IsNull(guest.View, "no uncommitted lobby may be sent to the guest");
            CollectionAssert.AreEqual(new[] { "error" }, guest.Messages);
            Assert.AreEqual(before, File.ReadAllText(path));
            Assert.IsNotNull(RunStore.Load(path).Hero(Ben), "the durable session still has the actual returned hero");
        }

        [Test]
        public void NewAndReturningGuestsReceiveWelcomeBeforeTheirCommittedRun()
        {
            using var host = Start(Fixture(RunState.Status.Lobby), out int port);
            using var newcomer = Join(port, null);
            PumpUntil(host, "the new guest to see their saved lobby", () => newcomer.View != null, newcomer);
            string id = newcomer.HeroId;
            Assert.IsNotNull(id);
            CollectionAssert.AreEqual(new[] { "welcome", "run" }, newcomer.Messages.Take(2));
            Assert.IsNotNull(RunStore.Load(path).Hero(id));
            Assert.IsNotNull(newcomer.View.Hero(id));
            int count = newcomer.View.heroes.Count;

            using var returning = Join(port, id);
            PumpUntil(host, "the guest to get the same reserved seat back", () => returning.View != null, returning);
            Assert.AreEqual(id, returning.HeroId);
            CollectionAssert.AreEqual(new[] { "welcome", "run" }, returning.Messages.Take(2));
            Assert.AreEqual(count, returning.View.heroes.Count);
            Assert.AreEqual(count, RunStore.Load(path).heroes.Count);
        }

        [Test]
        public void AReplacedGuestCannotSpendBufferedActionsAfterASameFrameCheckpoint()
        {
            var room = Fixture(RunState.Status.Room);
            room.room = Encounter.Kinds.Shop;
            room.current = new Encounter { id = 21, kind = Encounter.Kinds.Battle };
            foreach (var hero in room.heroes) room.choices[hero.id] = new List<string> { "reroll", "leave" };
            foreach (var (key, _) in Rooms.Stalls) room.shelves[key] = new List<string> { "Opt" };
            using var host = Start(room, out int port);
            using var first = Join(port, Ben);
            using var second = Join(port, Cam);
            PumpUntil(host, "both guests to get their shop view", () => first.View != null && second.View != null, first, second);

            var links = HostField<Dictionary<string, LineLink>>(host, "links");
            var listener = HostField<LobbyListener>(host, "listener");
            string actorId = links.Keys.First(), oldId = links.Keys.Last();
            var actor = actorId == Ben ? first : second;
            var old = oldId == Ben ? first : second;
            string oldName = room.Hero(oldId).name;
            var actorLink = links[actorId];
            var oldLink = links[oldId];
            using var returning = Join(port, oldId);
            actor.Send("choose", ("option", "reroll"));
            old.Send("name", ("name", "Buffered old action"));

            // Wait for all three real TCP messages without pumping. The neighbour's synchronous stock completion
            // publishes during Pump, so the returning socket takes over while the old link is still in the loop snapshot.
            var wait = Stopwatch.StartNew();
            bool Queued() => !actorLink.Incoming.IsEmpty && !oldLink.Incoming.IsEmpty &&
                listener.NewLinks.TryPeek(out var incoming) && !incoming.Incoming.IsEmpty;
            while (!Queued() && wait.Elapsed < TimeSpan.FromSeconds(5)) Thread.Sleep(5);
            Assert.IsTrue(Queued(), "reroll, old action and replacement hello must all be queued");
            int synchronousLookups = 0;
            host.FindCards = (_, reply) =>
            {
                synchronousLookups++;
                reply(new List<(string name, string rarity)>());
            };

            host.Pump();
            Assert.Greater(synchronousLookups, 0);
            Assert.AreEqual(1, host.Run.rerolls);
            Assert.AreNotSame(oldLink, links[oldId], "the reroll checkpoint already switched the guest's link");
            Assert.AreEqual(oldName, RunStore.Load(path).Hero(oldId).name, "a disposed former link's queued action was ignored");

            returning.Send("name", ("name", "New active action"));
            PumpUntil(host, "the new owner's legitimate action", () => returning.View?.Hero(oldId)?.name == "New active action", returning);
            Assert.AreEqual("New active action", RunStore.Load(path).Hero(oldId).name);
        }

        static T HostField<T>(CampaignHost host, string name) =>
            (T)typeof(CampaignHost).GetField(name, BindingFlags.NonPublic | BindingFlags.Instance).GetValue(host);

        [Test]
        public void RejoinedGuestCannotClaimTheSameRewardAfterHostReload()
        {
            const string reward = "Duress";
            var run = Fixture(RunState.Status.Reward);
            run.rewards.Add(Ben, new List<string> { reward, "Opt" });
            run.rewards.Add(HostId, new List<string> { "Forest" });

            using (var host = Start(run, out int port))
            using (var ben = Join(port, Ben))
            {
                PumpUntil(host, "the guest's original offer", () => ben.HeroId == Ben
                    && ben.View?.rewards.ContainsKey(Ben) == true, ben);
                ben.Send("pick", ("card", reward));
                PumpUntil(host, "the first claim to be broadcast", () =>
                    !ben.View.rewards.ContainsKey(Ben) && ben.View.Hero(Ben).cards.Contains(reward), ben);
            }

            var saved = RunStore.Load(path);
            Assert.That(saved.status, Is.EqualTo(RunState.Status.Reward), "The other hero still has a choice");
            Assert.That(saved.rewards.Keys, Is.EquivalentTo(new[] { HostId }));
            using var resumed = Start(saved, out int resumePort);
            using var rejoined = Join(resumePort, Ben);
            PumpUntil(resumed, "the guest to rejoin the same saved seat", () => rejoined.HeroId == Ben
                && rejoined.View?.Hero(Ben)?.cards.Contains(reward) == true, rejoined);

            rejoined.Send("pick", ("card", reward));
            rejoined.Send("pick", ("card", "Opt"));
            rejoined.Send("name", ("name", "Ben returned"));
            PumpUntil(resumed, "both replays to be processed", () => rejoined.View.Hero(Ben).name == "Ben returned", rejoined);

            Assert.That(rejoined.View.rewards.Keys, Is.EquivalentTo(new[] { HostId }));
            Assert.That(rejoined.View.Hero(Ben).cards, Is.EqualTo(new[] { reward }));
            Assert.That(rejoined.View.stats.Of(Ben).cardsPicked, Is.EqualTo(1));
            resumed.PickReward(null);
            PumpUntil(resumed, "the party to return to the map", () => rejoined.View.status == RunState.Status.Map, rejoined);

            var completed = RunStore.Load(path);
            Assert.That(completed.status, Is.EqualTo(RunState.Status.Map));
            Assert.That(completed.rewards, Is.Empty);
            Assert.That(completed.Hero(Ben).cards, Is.EqualTo(new[] { reward }));
            Assert.That(completed.stats.Of(Ben).cardsPicked, Is.EqualTo(1));
            Assert.That(completed.Hero(Ben).gold, Is.EqualTo(20));
        }
    }
}
