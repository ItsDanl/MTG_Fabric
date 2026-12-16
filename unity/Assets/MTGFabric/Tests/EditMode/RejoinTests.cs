using System;
using System.IO;
using MTGFabric.Engine;
using MTGFabric.Protocol;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

namespace MTGFabric.Tests
{
    /// <summary>
    /// Rejoining a game: the saved seat (rejoin.json) and the messages around it (hello's gameId, presence, concedeFor).
    /// The presence message is the one a real engine sent in tools/away_test.py (2026-12-12).
    /// </summary>
    public class RejoinTests
    {
        sealed class FramePacing : MTGFabric.Game.IPacing
        {
            public float Before(StateMessage current, StateMessage next) => 0;
            public float After(StateMessage before, StateMessage now) => 0;
            public bool Quiet(StateMessage current, StateMessage next) => false;
        }

        [Test]
        public void ClosedSocketDrainsPacedCombatBeforeReportingLoss()
        {
            var connection = new ForgeConnection();
            var session = new MTGFabric.Game.GameSession(connection) { Pace = new FramePacing() };
            connection.Incoming.Enqueue(new StateMessage());
            connection.Incoming.Enqueue(new GameOverMessage { winner = "Player" });
            connection.Dispose();
            session.Pump();
            Assert.IsNull(session.FatalError);
            Assert.IsNull(session.GameOver);
            session.Pump();
            Assert.AreEqual("Player", session.GameOver.winner);
            Assert.IsNull(session.FatalError);
        }

        const string Presence =
            "{\"type\":\"presence\",\"you\":1,\"canConcedeAway\":true,\"seats\":[" +
            "{\"seat\":1,\"name\":\"Player 1 (green-omnath)\",\"connected\":true,\"conceded\":false,\"awaySeconds\":0}," +
            "{\"seat\":2,\"name\":\"Player 2 (eldrazi-kozilek)\",\"connected\":false,\"conceded\":false,\"awaySeconds\":42}]}";
        const string Hello =
            "{\"type\":\"hello\",\"protocolVersion\":2,\"gameType\":\"Commander\",\"seat\":2,\"token\":\"abc\"," +
            "\"gameId\":\"f61b4ce2-72d5-4996-81d9-f48744688ef2\",\"enginePid\":1555}";

        string folder;
        string Path_ => Path.Combine(folder, "rejoin.json");

        [SetUp]
        public void MakeFolder()
        {
            folder = Path.Combine(Path.GetTempPath(), "mtgfabric-rejoin-" + Guid.NewGuid().ToString("N"));
        }

        [TearDown]
        public void RemoveFolder()
        {
            if (Directory.Exists(folder)) Directory.Delete(folder, true);
        }

        static RejoinTicket Sample() => new RejoinTicket
        {
            Host = "192.168.1.20,100.64.0.7", Port = 7777, Seat = 2, Token = "abc",
            GameId = "game-1", GameType = "Commander", LocalEngine = false,
            SavedAtUtc = new DateTime(2026, 12, 12, 3, 0, 0, DateTimeKind.Utc),
        };

        [Test]
        public void SavedSeatLoadsBack()
        {
            Sample().Save(Path_);
            var t = RejoinTicket.Load(Path_);
            Assert.IsNotNull(t);
            Assert.AreEqual("192.168.1.20,100.64.0.7", t.Host);
            Assert.AreEqual(7777, t.Port);
            Assert.AreEqual(2, t.Seat);
            Assert.AreEqual("abc", t.Token);
            Assert.AreEqual("game-1", t.GameId);
            Assert.IsFalse(t.LocalEngine);
            Assert.IsFalse(File.Exists(Path_ + ".tmp"), "the temporary file is swapped in, not left behind");
        }

        [Test]
        public void NoFileOrBrokenFileMeansNoSavedGame()
        {
            Assert.IsNull(RejoinTicket.Load(Path_));
            Directory.CreateDirectory(folder);
            File.WriteAllText(Path_, "{ not json");
            Assert.IsNull(RejoinTicket.Load(Path_));
            File.WriteAllText(Path_, "{\"Host\":\"127.0.0.1\",\"Port\":7777}"); // no token: can't prove the seat
            Assert.IsNull(RejoinTicket.Load(Path_));
        }

        [Test]
        public void DeleteForgetsIt()
        {
            Sample().Save(Path_);
            RejoinTicket.Delete(Path_);
            Assert.IsNull(RejoinTicket.Load(Path_));
            RejoinTicket.Delete(Path_); // twice is fine
        }

        [Test]
        public void RejoinMessageCarriesSeatAndToken()
        {
            var m = JObject.Parse(Sample().RejoinMessage());
            Assert.AreEqual("rejoin", (string)m["type"]);
            Assert.AreEqual(2, (int)m["seat"]);
            Assert.AreEqual("abc", (string)m["token"]);
        }

        [Test]
        public void ARemoteGameNeverStopsAProcess()
        {
            var t = Sample();
            t.EnginePid = System.Diagnostics.Process.GetCurrentProcess().Id; // even pointing at this very process
            Assert.IsFalse(t.StopLocalEngine());
            t.LocalEngine = true; // this process isn't Java: still left alone
            Assert.IsFalse(t.StopLocalEngine());
        }

        [Test]
        public void ParsesHelloGameIdAndEnginePid()
        {
            var h = (HelloMessage)ProtocolParser.Parse(Hello);
            Assert.AreEqual("f61b4ce2-72d5-4996-81d9-f48744688ef2", h.gameId);
            Assert.AreEqual(1555, h.enginePid);
            Assert.AreEqual("abc", h.token);
        }

        [Test]
        public void ParsesPresence()
        {
            var p = (PresenceMessage)ProtocolParser.Parse(Presence);
            Assert.AreEqual(1, p.you);
            Assert.IsTrue(p.canConcedeAway);
            Assert.AreEqual(2, p.seats.Count);
            Assert.IsTrue(p.seats[0].connected);
            Assert.IsFalse(p.seats[1].connected);
            Assert.AreEqual(42, p.seats[1].awaySeconds);
            Assert.AreEqual("Player 2 (eldrazi-kozilek)", p.seats[1].name);
        }

        [Test]
        public void ConcedeForMessage()
        {
            var m = JObject.Parse(ProtocolParser.ConcedeFor(2));
            Assert.AreEqual("concedeFor", (string)m["type"]);
            Assert.AreEqual(2, (int)m["seat"]);
        }
    }
}
