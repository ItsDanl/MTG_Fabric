using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.Serialization;
using MTGFabric.Engine;
using MTGFabric.Game;
using MTGFabric.Protocol;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

namespace MTGFabric.Tests
{
    public sealed class ProtocolLogSummaryTests
    {
        const string Secret = "SYNTHETIC_PRIVATE_VALUE";
        const BindingFlags Instance = BindingFlags.NonPublic | BindingFlags.Instance;

        [TestCase("hello", "handshake")]
        [TestCase("join", "handshake")]
        [TestCase("rejoin", "handshake")]
        [TestCase("lobbyDeck", "lobby")]
        [TestCase("state", "table")]
        [TestCase("request", "decision")]
        [TestCase("reply", "input")]
        [TestCase("action", "input")]
        [TestCase("deckReport", "notice")]
        [TestCase("error", "notice")]
        [TestCase("log", "event")]
        [TestCase("gameOver", "end")]
        [TestCase(Secret, "unclassified")]
        public void BothDirectionsOnlyEmitKnownCategoryAndSize(string type, string expected)
        {
            string raw = "{\"type\":\"" + type + "\",\"code\":\"" + Secret + "\",\"token\":\"" +
                Secret + "\",\"deckText\":\"" + Secret + "\\n" + Secret + "\"}";
            string metadata = expected + " (" + raw.Length + " chars)";
            Assert.AreEqual("< " + metadata, ProtocolLogSummary.Wire("< " + raw));
            Assert.AreEqual("> " + metadata, ProtocolLogSummary.Wire("> " + raw));
            Assert.AreEqual("send " + metadata, ProtocolLogSummary.Send(raw));
        }

        [Test]
        public void TruncationMalformedOrReorderedInputNeverGetsEchoed()
        {
            string[] inputs = { "", "{", Secret, "{\"type\":\"", "{\"type\":\"" + Secret,
                "{\"type\":\"state\",\"hidden\":\"" + Secret, Secret + "\r\n" + Secret,
                "{\"type\":\"" + new string('x', 99999) + Secret + "\"}",
                ProtocolParser.ReplyValue(41, Secret) };
            foreach (string raw in inputs)
            {
                foreach (string text in new[] { ProtocolLogSummary.Wire("< " + raw), ProtocolLogSummary.Send(raw),
                    ProtocolLogSummary.Unreadable(raw.Length) })
                {
                    Assert.Less(text.Length, 90);
                    StringAssert.DoesNotContain(Secret, text);
                    Assert.AreEqual(-1, text.IndexOfAny(new[] { '\n', '\r', '{', '"' }));
                }
            }
            foreach (string frame in new[] { null, "", ">", "X " + Secret, "<" + Secret })
                Assert.AreEqual("Unrecognized protocol frame.", ProtocolLogSummary.Wire(frame));
            Assert.AreEqual("send unclassified (0 chars)", ProtocolLogSummary.Send(null));
        }

        [Test]
        public void SessionKeepsPayloadsOffDebugSinkEvenWhenQueueRejects()
        {
            // An idle transport never opens a socket. Avoid the unrelated PlayerPrefs initializers.
            var session = (GameSession)FormatterServices.GetUninitializedObject(typeof(GameSession));
            using var conn = new ForgeConnection();
            typeof(GameSession).GetField("connection", Instance).SetValue(session, conn);
            var output = new List<string>();
            session.Log += output.Add;
            var apply = typeof(GameSession).GetMethod("Apply", Instance);
            session.JoinMessage = new JObject { ["type"] = "join", ["code"] = Secret, ["deckText"] = Secret };
            var hello = ProtocolParser.Parse("{\"type\":\"hello\",\"protocolVersion\":2,\"token\":\"" + Secret + "\"}");
            apply.Invoke(session, new object[] { hello });
            Assert.IsNull(session.JoinMessage);
            Assert.AreEqual(Secret, (string)JObject.Parse(session.RejoinMessage)["token"]);
            Assert.False(session.SendLobbyDeck(Secret, Secret, Secret));
            var unknown = ProtocolParser.Parse("{\"type\":\"" + Secret + "\",\"data\":\"" + Secret + "\"}");
            apply.Invoke(session, new object[] { unknown });
            Assert.AreEqual(3, output.Count);
            StringAssert.StartsWith("send handshake (", output[0]);
            StringAssert.StartsWith("send lobby (", output[1]);
            Assert.AreEqual("Unknown Forge message (ignored).", output[2]);
            foreach (string logged in output) StringAssert.DoesNotContain(Secret, logged);
            Assert.AreEqual(Secret, (string)unknown.Raw["data"]);
            Assert.AreEqual(ConnectionStatus.Idle, conn.Status);
        }
    }
}
