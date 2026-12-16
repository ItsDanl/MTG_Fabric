using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading;
using MTGFabric.Engine;
using MTGFabric.Game;
using MTGFabric.Protocol;
using NUnit.Framework;

namespace MTGFabric.Tests
{
    public class LobbyChatTests
    {
        const BindingFlags PrivateInstance = BindingFlags.Instance | BindingFlags.NonPublic;
        const string Hello = "{\"type\":\"hello\",\"protocolVersion\":2,\"gameType\":\"Commander\",\"seat\":7}";
        const string Advertisement = "{\"type\":\"lobby\",\"you\":1,\"chatVersion\":1,\"seats\":[{\"seat\":1,\"connected\":true}]}";
        const string Acknowledgement = "{\"type\":\"lobbyChatAck\",\"version\":1}";
        const string Invalid = "{\"type\":\"lobbyChatStatus\",\"reason\":\"invalid\"}";
        const string RateLimited = "{\"type\":\"lobbyChatStatus\",\"reason\":\"rateLimited\"}";
        const string OptIn = "{\"type\":\"lobbyChatOptIn\",\"version\":1}";
        const string Ready = "{\"type\":\"ready\",\"ready\":true}";
        const string LobbyStart = "{\"type\":\"lobbyStart\"}";
        const string FirstState = "{\"type\":\"state\",\"turn\":1}";
        const string HostLeft = "{\"type\":\"error\",\"title\":\"The host left\",\"message\":\"The host closed the lobby.\",\"lobbyClosed\":true}";
        const string Receipt = "{\"type\":\"lobbyChat\",\"seat\":2,\"name\":\"Ada\",\"text\":\"synthetic private text\"}";

        [Test]
        public void V2AdvertisementAndNegotiationRequireExactVersion()
        {
            Assert.AreEqual(1, ((LobbyMessage)ProtocolParser.Parse(Advertisement)).chatVersion);
            Assert.AreEqual(0, ((LobbyMessage)ProtocolParser.Parse(Advertisement.Replace("\"chatVersion\":1", "\"chatVersion\":\"1\""))).chatVersion);
            Assert.IsInstanceOf<LobbyChatAckMessage>(ProtocolParser.Parse(Acknowledgement));
            Assert.IsNull(ProtocolParser.Parse(Acknowledgement.Replace(":1", ":2")));
            Assert.IsNull(ProtocolParser.Parse(Acknowledgement.Replace(":1", ":\"1\"")));
            Assert.IsInstanceOf<LobbyStartedMessage>(ProtocolParser.Parse("{\"type\":\"lobbyStart\"}"));
            Assert.IsInstanceOf<UnknownMessage>(ProtocolParser.Parse("{\"type\":\"unrelated\"}"));
        }

        [Test]
        public void ReceiptsUseHostFieldsNeverKeepRawAndRejectNonTextOrUnsafeNames()
        {
            var chat = (LobbyChatMessage)ProtocolParser.Parse(Receipt);
            Assert.AreEqual(2, chat.seat);
            Assert.AreEqual("Ada", chat.name);
            Assert.AreEqual("synthetic private text", chat.text);
            Assert.IsNull(chat.Raw);
            Assert.AreEqual("Player 2", ((LobbyChatMessage)ProtocolParser.Parse(Receipt.Replace("Ada", @"Ada\\u000aFake"))).name);
            Assert.IsNull(ProtocolParser.Parse(Receipt.Replace("\"synthetic private text\"", "123")));
            Assert.IsNull(ProtocolParser.Parse(Receipt.Replace("\"synthetic private text\"", "\"Ada\\\\u000aFake\"")));
            Assert.IsNull(ProtocolParser.Parse(Receipt.Replace("\"seat\":2", "\"seat\":\"2\"")));
            Assert.IsNull(ProtocolParser.Parse(Receipt.Replace("lobbyChat", "lobbyCHATFuture")));
            Assert.IsInstanceOf<LobbyChatStatusMessage>(ProtocolParser.Parse("{\"type\":\"lobbyChatStatus\",\"reason\":\"invalid\"}"));
            Assert.IsNull(ProtocolParser.Parse("{\"type\":\"lobbyChatStatus\",\"reason\":\"arbitrary text\"}"));
        }

        [Test]
        public void DateLookingChatFieldsAndOrdinaryStringsStayLiteral()
        {
            const string iso = "2026-12-16T15:04:03.000+03:30";
            const string isoName = "2025-01-02T03:04:05Z";
            var chat = ProtocolParser.Parse(Receipt.Replace("synthetic private text", iso).Replace("Ada", isoName)) as LobbyChatMessage;
            Assert.IsNotNull(chat);
            Assert.AreEqual(iso, chat.text);
            Assert.AreEqual(isoName, chat.name);
            Assert.IsNull(chat.Raw);

            var ordinary = (NoticeMessage)ProtocolParser.Parse("{\"type\":\"message\",\"title\":\"Ordinary string\",\"message\":\"" + iso + "\"}");
            Assert.AreEqual("Ordinary string", ordinary.title);
            Assert.AreEqual(iso, ordinary.message);
            Assert.AreEqual(Newtonsoft.Json.Linq.JTokenType.String, ordinary.Raw["message"].Type);
        }

        [Test]
        public void ParsingRequiresOneCompleteProtocolObject()
        {
            Assert.Throws<FormatException>(() => ProtocolParser.Parse("[" + Receipt + "]"));
            Assert.Throws<FormatException>(() => ProtocolParser.Parse(Receipt + " " + FirstState));
            Assert.Throws<FormatException>(() => ProtocolParser.Parse(Receipt + " trailing"));
            Assert.IsInstanceOf<StateMessage>(ProtocolParser.Parse(FirstState + " "));
            Assert.IsInstanceOf<StateMessage>(ProtocolParser.Parse(FirstState + " /* existing trailing-comment tolerance */"));
        }

        [Test]
        public void AcceptedTextIsOneBoundedLiteralUnicodeLine()
        {
            Assert.IsTrue(ProtocolParser.TryLobbyChatText("  日本語 😀 <b>literal</b>  ", 280, out string normalized));
            Assert.AreEqual("日本語 😀 <b>literal</b>", normalized);
            Assert.IsTrue(ProtocolParser.TryLobbyChatText(new string('界', 280), 280, out _));
            Assert.IsFalse(ProtocolParser.TryLobbyChatText(new string('x', 281), 280, out _));
            Assert.IsFalse(ProtocolParser.TryLobbyChatText(new string('x', 25), 24, out _));
            foreach (string invalid in new[] { "  ", "\tpolite", "\r\ntext", "first\u2028second", "first\u2029second",
                "emoji removed\u200d", "unpaired\uD800", "unpaired\uDC00", @"literal\n", @"literal\u000A", @"path\foo" })
                Assert.IsFalse(ProtocolParser.TryLobbyChatText(invalid, 280, out _), invalid);
        }

        [Test]
        public void TransportWritesPrivateFramesButNeverRawLogsThem()
        {
            using var connection = SimulatedConnection(ConnectionStatus.Connected);
            var raw = new List<string>();
            connection.RawLog = raw.Add;
            var session = new GameSession(connection);
            var playerLog = new List<string>();
            session.Log += playerLog.Add;
            Apply(session, Hello);
            Apply(session, Advertisement);
            using var wire = new FirstFlushMemoryStream(() =>
            {
                ApplyTransportAck(connection, session);
                Assert.IsTrue(session.SendLobbyChat("synthetic outgoing private text"));
                Assert.IsTrue(connection.Send(Ready));
                CompleteOutgoing(connection);
            });
            WriteTo(connection, wire);
            string frames = Encoding.UTF8.GetString(wire.ToArray());
            StringAssert.StartsWith(OptIn + "\n", frames);
            StringAssert.Contains("synthetic outgoing private text", frames);
            CollectionAssert.AreEqual(new[] { "> " + Ready }, raw);
            Assert.IsEmpty(playerLog);
        }

        [Test]
        public void TextCannotEnterTransportWhileAckIsStillAwaited()
        {
            using var connection = SimulatedConnection(ConnectionStatus.Connected);
            Assert.IsTrue(OptInRequest(connection));
            Assert.IsFalse((bool)typeof(ForgeConnection).GetMethod("SendPrivateLobbyChat", PrivateInstance).Invoke(connection,
                new object[] { ProtocolParser.LobbyChatSend("synthetic before ACK") }));
            Assert.That(Outgoing(connection).Count, Is.EqualTo(1));
        }

        [TestCase(LobbyStart)]
        [TestCase(FirstState)]
        [TestCase(HostLeft)]
        public void TerminalStopsRenderedLobbyAndQueuedTextBeforeMainThreadPump(string terminal)
        {
            using var connection = SimulatedConnection(ConnectionStatus.Connected);
            var raw = new List<string>();
            connection.RawLog = raw.Add;
            var session = new GameSession(connection);
            Apply(session, Hello);
            Apply(session, Advertisement);
            using var wire = new FirstFlushMemoryStream(() =>
            {
                ApplyTransportAck(connection, session);
                Assert.IsTrue(session.SendLobbyChat("synthetic private queued before terminal"));
                ReadTerminalWithoutPumping(connection, terminal);
                Assert.IsTrue(session.LobbyChatReady, "the main thread has not yet applied the terminal frame");
                Assert.IsFalse(session.SendLobbyChat("synthetic stale UI after terminal"));
                Assert.IsTrue(connection.Send(Ready));
                CompleteOutgoing(connection);
            });
            WriteTo(connection, wire);
            Assert.AreEqual(OptIn + "\n" + Ready + "\n", Encoding.UTF8.GetString(wire.ToArray()));
            CollectionAssert.AreEqual(new[] { "> " + Ready }, raw);
            Assert.IsNotEmpty(connection.Incoming);
        }

        [TestCase(LobbyStart)]
        [TestCase(FirstState)]
        [TestCase(HostLeft)]
        public void TerminalDropsAnUndrainedOptInButKeepsOrdinaryWrites(string terminal)
        {
            using var connection = SimulatedConnection(ConnectionStatus.Connected);
            var raw = new List<string>();
            connection.RawLog = raw.Add;
            Assert.IsTrue(OptInRequest(connection));
            ReadTerminalWithoutPumping(connection, terminal);
            Assert.IsTrue(connection.Send(Ready));
            CompleteOutgoing(connection);
            using var wire = new MemoryStream();
            WriteTo(connection, wire);
            Assert.AreEqual(Ready + "\n", Encoding.UTF8.GetString(wire.ToArray()));
            CollectionAssert.AreEqual(new[] { "> " + Ready }, raw);
        }

        [Test]
        public void HostLeftRevokesAtReceiptBeforeNoticeLoggingOrEof()
        {
            using var connection = SimulatedConnection(ConnectionStatus.Connecting, awaitingAcknowledgement: true);
            var raw = new List<string>();
            string notTerminal = HostLeft.Replace(":true", ":\"true\"");
            const string nextOrdinary = "{\"type\":\"message\",\"message\":\"synthetic ordinary notice\"}";
            connection.RawLog = line =>
            {
                raw.Add(line);
                if (line != "< " + HostLeft) return;
                Assert.AreEqual(ConnectionStatus.Connected, connection.Status, "no EOF yet");
                Assert.AreEqual(1, connection.Incoming.OfType<NoticeMessage>().Count(), "the terminal notice is not yet queued");
                Assert.IsFalse(Admit(connection, ProtocolParser.Parse(Receipt)), "chat is already revoked before the log callback");
            };
            RunMemoryReader(connection, Acknowledgement + "\n" + notTerminal + "\n" + Receipt + "\n" +
                HostLeft + "\n" + Receipt + "\n" + nextOrdinary + "\n");
            CollectionAssert.AreEqual(new[] { "< " + notTerminal, "< " + HostLeft, "< " + nextOrdinary }, raw);
            Assert.AreEqual(1, connection.Incoming.OfType<LobbyChatMessage>().Count(), "only the pre-terminal receipt survives");
            Assert.AreEqual(3, connection.Incoming.OfType<NoticeMessage>().Count(), "ordinary notices are still delivered");
        }

        [Test]
        public void OnlyAnExactHostLeftFlagEndsSessionChatAndTheErrorRemainsVisible()
        {
            using var connection = SimulatedConnection(ConnectionStatus.Connected);
            var session = new GameSession(connection);
            NoticeMessage displayed = null;
            session.Notice += notice => displayed = notice;
            Apply(session, Hello);
            Apply(session, Advertisement);
            ApplyTransportAck(connection, session);
            Apply(session, Receipt);
            Apply(session, RateLimited);
            var roster = session.Lobby;
            foreach (string ordinary in new[] {
                HostLeft.Replace(",\"lobbyClosed\":true", ""),
                HostLeft.Replace(":true", ":false"),
                HostLeft.Replace(":true", ":\"true\""),
                HostLeft.Replace(":true", ":1"),
                HostLeft.Replace("lobbyClosed", "LobbyClosed"),
                HostLeft.Replace("\"type\":\"error\"", "\"type\":\"message\"") })
            {
                Apply(session, ordinary);
                Assert.IsTrue(session.LobbyChatReady, ordinary);
                Assert.That(session.LobbyChat.Count, Is.EqualTo(1));
                Assert.AreEqual("rateLimited", session.LobbyChatStatus);
            }
            int revision = session.LobbyChatRevision;
            Apply(session, HostLeft);
            Assert.IsFalse(session.LobbyChatAvailable);
            Assert.IsEmpty(session.LobbyChat);
            Assert.IsNull(session.LobbyChatStatus);
            Assert.That(session.LobbyChatRevision, Is.GreaterThan(revision));
            Assert.AreSame(roster, session.Lobby, "only chat ends; normal lobby and error handling keep their existing route");
            Assert.IsNull(session.FatalError, "normal connection close handling stays separate");
            Assert.AreSame(displayed, session.LastError);
            Assert.AreEqual("The host left", displayed.title);
            Assert.AreEqual("The host closed the lobby.", displayed.message);
        }

        [Test]
        public void TransportDoesNotLogValidUnknownOrUnreadablePrivateIncomingPayloads()
        {
            using var connection = SimulatedConnection(ConnectionStatus.Connecting, awaitingAcknowledgement: true);
            var raw = new List<string>();
            connection.RawLog = raw.Add;
            const string ordinary = "{\"type\":\"state\",\"turn\":1}";
            string frames = Acknowledgement + "\n" + Receipt + "\n" +
                "{\"type\":\"lobbyChatFuture\",\"text\":\"synthetic future private text\"}\n" +
                "{\"type\":\"lobbyChat\",\"text\":\"synthetic malformed private text\" STOP}\n" + ordinary + "\n";
            using var wire = new MemoryStream(Encoding.UTF8.GetBytes(frames));
            typeof(ForgeConnection).GetMethod("ReadProtocol", PrivateInstance).Invoke(connection, new object[] { wire, null });
            var writer = (Thread)typeof(ForgeConnection).GetField("writer", PrivateInstance).GetValue(connection);
            Assert.IsTrue(writer.Join(2000));
            CollectionAssert.AreEqual(new[] { "< " + ordinary }, raw);
            var delivered = connection.Incoming.ToArray();
            Assert.AreEqual(3, delivered.Length);
            Assert.IsInstanceOf<LobbyChatAckMessage>(delivered[0]);
            Assert.IsInstanceOf<LobbyChatMessage>(delivered[1]);
            Assert.IsNull(delivered[1].Raw);
            Assert.IsInstanceOf<StateMessage>(delivered[2]);
            StringAssert.DoesNotContain("private text", string.Join("\n", connection.Diagnostics));
            StringAssert.Contains("Ignored an unreadable protocol message.", string.Join("\n", connection.Diagnostics));
        }

        [Test]
        public void AmbiguousFramesNeverReachRawLoggingOrTheGame()
        {
            using var connection = SimulatedConnection(ConnectionStatus.Connecting);
            var raw = new List<string>();
            connection.RawLog = raw.Add;
            const string ordinary = "{\"type\":\"state\",\"turn\":1}";
            RunMemoryReader(connection,
                "{\"type\":\"lobbyChat\",\"text\":\"synthetic ambiguous label\",\"type\":\"state\"}\n" +
                "{\"Type\":\"lobbyChat\",\"text\":\"synthetic alternate label\",\"type\":\"state\"}\n" +
                ordinary + "\n");
            CollectionAssert.AreEqual(new[] { "< " + ordinary }, raw);
            Assert.That(connection.Incoming.Count, Is.EqualTo(1));
            Assert.IsInstanceOf<StateMessage>(connection.Incoming.Single());
            Assert.That(connection.Diagnostics.Count(line => line == "Ignored an unreadable protocol message."), Is.EqualTo(2));
            StringAssert.DoesNotContain("synthetic", string.Join("\n", connection.Diagnostics));
        }

        [Test]
        public void UnreadBurstCannotDisplaceFirstExactAckOrOrdinaryIncomingFrames()
        {
            using var connection = SimulatedConnection(ConnectionStatus.Connecting, awaitingAcknowledgement: true);
            RunMemoryReader(connection,
                string.Concat(Enumerable.Repeat(Invalid + "\n" + Receipt + "\n", 24)) +
                Acknowledgement.Replace(":1", ":2") + "\n" + Acknowledgement + "\n" + Invalid + "\n" +
                string.Concat(Enumerable.Repeat(Acknowledgement + "\n" + RateLimited + "\n" + Receipt + "\n", 30)) +
                "{\"type\":\"lobbyStart\"}\n" + Acknowledgement + "\n" + Invalid + "\n" + Receipt + "\n" +
                "{\"type\":\"state\",\"turn\":1}\n");
            var delivered = connection.Incoming.ToArray();
            Assert.IsInstanceOf<LobbyChatAckMessage>(delivered[0], "first exact admitted ACK owns an independent slot");
            Assert.AreEqual(1, delivered.OfType<LobbyChatAckMessage>().Count());
            Assert.AreEqual("invalid", delivered.OfType<LobbyChatStatusMessage>().Single().reason, "first unread status wins");
            Assert.IsInstanceOf<LobbyChatStatusMessage>(delivered[1]);
            Assert.AreEqual(16, delivered.OfType<LobbyChatMessage>().Count());
            Assert.IsInstanceOf<LobbyStartedMessage>(delivered[18]);
            Assert.IsInstanceOf<StateMessage>(delivered.Last());
            Assert.That(delivered.Length, Is.EqualTo(20));
        }

        [Test]
        public void UnsolicitedAckCannotMakeAnUnrequestedTransportReceiveChat()
        {
            using var connection = SimulatedConnection(ConnectionStatus.Connecting);
            RunMemoryReader(connection, Acknowledgement + "\n" + Receipt + "\n" + Invalid + "\n");
            Assert.IsEmpty(connection.Incoming);
        }

        [Test]
        public void OldLobbyCannotOptInAndNewLobbyAcceptsOnlyAfterAck()
        {
            using var connection = SimulatedConnection(ConnectionStatus.Connected);
            var session = new GameSession(connection);
            Apply(session, "{\"type\":\"lobby\",\"you\":1,\"seats\":[]}");
            Apply(session, Acknowledgement);
            Apply(session, Receipt);
            Assert.IsFalse(session.LobbyChatAvailable);
            Assert.IsFalse(session.SendLobbyChat("ordinary old lobby"));
            Assert.That(Outgoing(connection).Count, Is.Zero);
            Assert.IsEmpty(session.LobbyChat);
            Apply(session, Advertisement);
            Apply(session, Acknowledgement);
            Assert.That(Outgoing(connection).Count, Is.Zero, "advertisement can precede Hello without opening chat");
            Apply(session, Hello);
            Apply(session, Advertisement);
            Apply(session, Receipt);
            Assert.That(Outgoing(connection).Count, Is.EqualTo(1), "one opt-in once both frames are valid");
            Assert.IsEmpty(session.LobbyChat);
            Assert.IsFalse(session.SendLobbyChat("not yet acknowledged"));
            Apply(session, Acknowledgement);
            Apply(session, Receipt);
            Assert.IsTrue(session.LobbyChatReady);
            Assert.That(session.LobbyChat.Count, Is.EqualTo(1));
        }

        [Test]
        public void RequiresV2HelloAndTheCurrentAdmittedHumanRosterSeat()
        {
            using var badVersionLink = SimulatedConnection(ConnectionStatus.Connected);
            var badVersion = new GameSession(badVersionLink);
            Apply(badVersion, Hello.Replace("protocolVersion\":2", "protocolVersion\":9"));
            Apply(badVersion, Advertisement);
            Assert.That(Outgoing(badVersionLink).Count, Is.Zero);
            Assert.IsFalse(badVersion.LobbyChatAvailable);

            using var waitingLink = SimulatedConnection(ConnectionStatus.Connected);
            var waiting = new GameSession(waitingLink);
            Apply(waiting, Hello);
            Apply(waiting, Advertisement.Replace("\"connected\":true", "\"connected\":false"));
            Apply(waiting, Advertisement.Replace("\"connected\":true", "\"connected\":true,\"ai\":true"));
            Assert.That(Outgoing(waitingLink).Count, Is.Zero);
            Assert.IsFalse(waiting.LobbyChatAvailable);
            Apply(waiting, Advertisement);
            Assert.That(Outgoing(waitingLink).Count, Is.EqualTo(1), "roster seat 1 need not match wire Hello's attempt identifier 7");
            Assert.IsTrue(waiting.LobbyChatAvailable);
        }

        [Test]
        public void AcceptedHistoryIsBoundedAndLobbyStartDiscardsItPermanently()
        {
            using var connection = SimulatedConnection(ConnectionStatus.Connected);
            var session = new GameSession(connection);
            Apply(session, Hello);
            Apply(session, Advertisement);
            Apply(session, Acknowledgement);
            for (int n = 0; n < 45; n++) Apply(session, Receipt.Replace("synthetic private text", "message " + n));
            Assert.That(session.LobbyChat.Count, Is.EqualTo(40));
            Assert.AreEqual("message 5", session.LobbyChat[0].text);
            Apply(session, "{\"type\":\"lobbyChatStatus\",\"reason\":\"rateLimited\"}");
            Assert.AreEqual("rateLimited", session.LobbyChatStatus);
            Apply(session, "{\"type\":\"lobbyStart\"}");
            Assert.IsFalse(session.LobbyChatAvailable);
            Assert.IsEmpty(session.LobbyChat);
            Assert.IsNull(session.LobbyChatStatus);
            Apply(session, Advertisement);
            Apply(session, Acknowledgement);
            Apply(session, Receipt);
            Assert.IsEmpty(session.LobbyChat);
            Assert.IsFalse(session.SendLobbyChat("after game start"));
        }

        [Test]
        public void ClientChatQueueIsBoundedAndDoesNotPreventOrdinaryGameTraffic()
        {
            using var connection = SimulatedConnection(ConnectionStatus.Connected);
            var session = new GameSession(connection);
            Apply(session, Hello);
            Apply(session, Advertisement);
            using var wire = new FirstFlushMemoryStream(() =>
            {
                ApplyTransportAck(connection, session);
                Assert.IsFalse(session.SendLobbyChat(@"literal\u0000"));
                // The opt-in being flushed still holds a private queue slot until its write returns.
                for (int i = 0; i < 15; i++) Assert.IsTrue(session.SendLobbyChat("synthetic"));
                Assert.IsFalse(session.SendLobbyChat("bounded queue"));
                Assert.IsTrue(connection.Send(Ready));
                Assert.That(Outgoing(connection).Count, Is.EqualTo(16));
                CompleteOutgoing(connection);
            });
            WriteTo(connection, wire);
        }

        static ForgeConnection SimulatedConnection(ConnectionStatus state, bool awaitingAcknowledgement = false)
        {
            var connection = new ForgeConnection();
            typeof(ForgeConnection).GetField("status", PrivateInstance).SetValue(connection, state);
            if (awaitingAcknowledgement)
                typeof(ForgeConnection).GetField("lobbyAckState", PrivateInstance).SetValue(connection, 1);
            return connection;
        }

        static void RunMemoryReader(ForgeConnection connection, string frames)
        {
            using var wire = new MemoryStream(Encoding.UTF8.GetBytes(frames));
            typeof(ForgeConnection).GetMethod("ReadProtocol", PrivateInstance).Invoke(connection, new object[] { wire, null });
            var writer = (Thread)typeof(ForgeConnection).GetField("writer", PrivateInstance).GetValue(connection);
            Assert.IsTrue(writer.Join(2000));
        }

        static ICollection Outgoing(ForgeConnection connection) =>
            (ICollection)typeof(ForgeConnection).GetField("outgoing", PrivateInstance).GetValue(connection);

        static void CompleteOutgoing(ForgeConnection connection)
        {
            var queue = Outgoing(connection);
            queue.GetType().GetMethod("CompleteAdding").Invoke(queue, null);
        }

        static void WriteTo(ForgeConnection connection, MemoryStream stream) =>
            typeof(ForgeConnection).GetMethod("WriteLoop", PrivateInstance).Invoke(connection, new object[] { stream });

        static bool OptInRequest(ForgeConnection connection) =>
            (bool)typeof(ForgeConnection).GetMethod("SendLobbyChatOptIn", PrivateInstance).Invoke(connection, null);

        static bool Admit(ForgeConnection connection, ServerMessage frame) =>
            (bool)typeof(ForgeConnection).GetMethod("AdmitLobbyFrame", PrivateInstance).Invoke(connection, new object[] { frame });

        static void ReadTerminalWithoutPumping(ForgeConnection connection, string line)
        {
            var frame = ProtocolParser.Parse(line);
            Assert.IsTrue(Admit(connection, frame));
            connection.Incoming.Enqueue(frame); // same reader gate and queue handoff, deliberately no GameSession.Pump
        }

        static void ApplyTransportAck(ForgeConnection connection, GameSession session)
        {
            Assert.IsTrue(Admit(connection, ProtocolParser.Parse(Acknowledgement)));
            Apply(session, Acknowledgement);
        }

        sealed class FirstFlushMemoryStream : MemoryStream
        {
            Action onFirstFlush;
            public FirstFlushMemoryStream(Action onFirstFlush) { this.onFirstFlush = onFirstFlush; }

            public override void Flush()
            {
                base.Flush();
                var callback = onFirstFlush;
                onFirstFlush = null;
                callback?.Invoke();
            }
        }

        static void Apply(GameSession session, string json) =>
            typeof(GameSession).GetMethod("Apply", PrivateInstance).Invoke(session, new object[] { ProtocolParser.Parse(json) });
    }
}
