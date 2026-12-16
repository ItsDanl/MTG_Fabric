using System;
using System.Collections.Concurrent;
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
        const string Advertisement = "{\"type\":\"lobby\",\"you\":1,\"chatVersion\":1,\"seats\":[]}";
        const string Acknowledgement = "{\"type\":\"lobbyChatAck\",\"version\":1}";
        const string Receipt = "{\"type\":\"lobbyChat\",\"seat\":2,\"name\":\"Ada\",\"text\":\"synthetic private text\"}";

        [Test]
        public void V2AdvertisementAndNegotiationRequireExactVersion()
        {
            Assert.AreEqual(1, ((LobbyMessage)ProtocolParser.Parse(Advertisement)).chatVersion);
            Assert.AreEqual(0, ((LobbyMessage)ProtocolParser.Parse(Advertisement.Replace(":1,\"seats\"", ":\"1\",\"seats\""))).chatVersion);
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
            Apply(session, Advertisement);
            Apply(session, Acknowledgement);
            Assert.IsTrue(session.SendLobbyChat("synthetic outgoing private text"));
            Assert.IsTrue(connection.Send("{\"type\":\"ready\",\"ready\":true}"));
            Outgoing(connection).CompleteAdding();
            using var wire = new MemoryStream();
            typeof(ForgeConnection).GetMethod("WriteLoop", PrivateInstance).Invoke(connection, new object[] { wire });
            string frames = Encoding.UTF8.GetString(wire.ToArray());
            StringAssert.Contains("{\"type\":\"lobbyChatOptIn\",\"version\":1}", frames);
            StringAssert.Contains("synthetic outgoing private text", frames);
            CollectionAssert.AreEqual(new[] { "> {\"type\":\"ready\",\"ready\":true}" }, raw);
            Assert.IsEmpty(playerLog);
        }

        [Test]
        public void TransportDoesNotLogValidUnknownOrUnreadablePrivateIncomingPayloads()
        {
            using var connection = SimulatedConnection(ConnectionStatus.Connecting);
            var raw = new List<string>();
            connection.RawLog = raw.Add;
            const string ordinary = "{\"type\":\"state\",\"turn\":1}";
            string frames = Receipt + "\n" +
                "{\"type\":\"lobbyChatFuture\",\"text\":\"synthetic future private text\"}\n" +
                "{\"type\":\"lobbyChat\",\"text\":\"synthetic malformed private text\" STOP}\n" + ordinary + "\n";
            using var wire = new MemoryStream(Encoding.UTF8.GetBytes(frames));
            typeof(ForgeConnection).GetMethod("ReadProtocol", PrivateInstance).Invoke(connection, new object[] { wire, null });
            var writer = (Thread)typeof(ForgeConnection).GetField("writer", PrivateInstance).GetValue(connection);
            Assert.IsTrue(writer.Join(2000));
            CollectionAssert.AreEqual(new[] { "< " + ordinary }, raw);
            var delivered = connection.Incoming.ToArray();
            Assert.AreEqual(2, delivered.Length);
            Assert.IsInstanceOf<LobbyChatMessage>(delivered[0]);
            Assert.IsNull(delivered[0].Raw);
            Assert.IsInstanceOf<StateMessage>(delivered[1]);
            StringAssert.DoesNotContain("private text", string.Join("\n", connection.Diagnostics));
            StringAssert.Contains("Ignored an unreadable protocol message.", string.Join("\n", connection.Diagnostics));
        }

        [Test]
        public void UnreadPrivateReceiptsAreBoundedButOrdinaryIncomingFramesStillPass()
        {
            using var connection = SimulatedConnection(ConnectionStatus.Connecting);
            byte[] bytes = Encoding.UTF8.GetBytes(string.Concat(Enumerable.Repeat(Receipt + "\n", 30)) +
                "{\"type\":\"state\",\"turn\":1}\n");
            using var wire = new MemoryStream(bytes);
            typeof(ForgeConnection).GetMethod("ReadProtocol", PrivateInstance).Invoke(connection, new object[] { wire, null });
            var writer = (Thread)typeof(ForgeConnection).GetField("writer", PrivateInstance).GetValue(connection);
            Assert.IsTrue(writer.Join(2000));
            var delivered = connection.Incoming.ToArray();
            Assert.AreEqual(16, delivered.OfType<LobbyChatMessage>().Count());
            Assert.IsInstanceOf<StateMessage>(delivered.Last());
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
            Apply(session, Advertisement);
            Apply(session, Receipt);
            Assert.That(Outgoing(connection).Count, Is.EqualTo(1), "only one opt-in");
            Assert.IsEmpty(session.LobbyChat);
            Assert.IsFalse(session.SendLobbyChat("not yet acknowledged"));
            Apply(session, Acknowledgement);
            Apply(session, Receipt);
            Assert.IsTrue(session.LobbyChatReady);
            Assert.That(session.LobbyChat.Count, Is.EqualTo(1));
        }

        [Test]
        public void AcceptedHistoryIsBoundedAndLobbyStartDiscardsItPermanently()
        {
            using var connection = SimulatedConnection(ConnectionStatus.Connected);
            var session = new GameSession(connection);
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
            Apply(session, Advertisement);
            Apply(session, Acknowledgement);
            Assert.IsFalse(session.SendLobbyChat(@"literal\u0000"));
            for (int i = 0; i < 15; i++) Assert.IsTrue(session.SendLobbyChat("synthetic"));
            Assert.IsFalse(session.SendLobbyChat("bounded queue"));
            Assert.IsTrue(connection.Send("{\"type\":\"ready\",\"ready\":true}"));
            Assert.That(Outgoing(connection).Count, Is.EqualTo(17));
        }

        static ForgeConnection SimulatedConnection(ConnectionStatus state)
        {
            var connection = new ForgeConnection();
            typeof(ForgeConnection).GetField("status", PrivateInstance).SetValue(connection, state);
            return connection;
        }

        static BlockingCollection<(string line, bool privateLobby)> Outgoing(ForgeConnection connection) =>
            (BlockingCollection<(string, bool)>)typeof(ForgeConnection).GetField("outgoing", PrivateInstance).GetValue(connection);

        static void Apply(GameSession session, string json) =>
            typeof(GameSession).GetMethod("Apply", PrivateInstance).Invoke(session, new object[] { ProtocolParser.Parse(json) });
    }
}
