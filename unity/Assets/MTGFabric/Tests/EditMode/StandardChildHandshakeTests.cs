using System;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using MTGFabric.Engine;
using NUnit.Framework;

namespace MTGFabric.Tests
{
    public sealed class StandardChildHandshakeTests
    {
        const string Magic = "MTGFABRIC-LOCAL-STANDARD/1";
        const string Session = "00112233445566778899aabbccddeeff";
        const string Key = "000102030405060708090a0b0c0d0e0f101112131415161718191a1b1c1d1e1f";
        const string ClientNonce = "202122232425262728292a2b2c2d2e2f303132333435363738393a3b3c3d3e3f";
        const string ServerNonce = "404142434445464748494a4b4c4d4e4f505152535455565758595a5b5c5d5e5f";
        const int Port = 41973;
        const string Ready = "READY LOCAL-STANDARD 127.0.0.1:41973";

        // Generated with the integrated Java LocalStandardServer.proof via the JDK, not this C# helper.
        const string ServerProof = "c6a8d27966f4291c330cc4dd4b156733d7ff188c9fef2841026fcf075bb39265";
        const string ClientProof = "f2dc8c4288aabba75df7a3208d7d1472a3a3a800ed1e0c1df2b0f700bb430461";
        const string AcceptProof = "db361f4f52b4482e81b7c9cfd282c24766f0cefed84066489cb8b0b63b5bb9dd";
        const string Challenge = Magic + " CHALLENGE " + Session + " " + ClientNonce + " " + ServerNonce + " " + ServerProof + "\n";
        const string Accept = Magic + " ACCEPT " + Session + " " + AcceptProof + "\n";

        [Test]
        public void JavaKnownAnswerAuthenticatesOnlyAfterAcceptAndClearsKey()
        {
            using var client = FixedClient();
            byte[] key = InternalKey(client);
            byte[] start = new byte[StandardChildHandshake.StartRecordLength];
            Assert.That(client.TryWriteStartRecord(start), Is.True);
            Assert.That(Encoding.ASCII.GetString(start), Is.EqualTo(Magic + " START " + Session + " " + Key + "\n"));
            CryptographicOperations.ZeroMemory(start);
            Assert.That(client.TryReadReady(Ready, out int port), Is.True);
            Assert.That(port, Is.EqualTo(Port));
            Assert.That(client.IsAuthenticated, Is.False, "READY is only an endpoint hint");
            Assert.That(client.TryCreateHello(out string hello), Is.True);
            Assert.That(hello, Is.EqualTo(Magic + " HELLO " + Session + " " + ClientNonce + "\n"));
            Assert.That(client.TryCreateClientProof(Bytes(Challenge), out string prove), Is.True);
            Assert.That(prove, Is.EqualTo(Magic + " PROVE " + Session + " " + ClientProof + "\n"));
            Assert.That(client.IsAuthenticated, Is.False, "challenge is not seat admission");
            Assert.That(client.TryVerifyAccept(Bytes(Accept)), Is.True);
            Assert.That(client.IsAuthenticated, Is.True);
            AssertWiped(client, key);
            client.Dispose();
            Assert.That(client.IsAuthenticated, Is.False);
        }

        [Test]
        public void RealConstructorsGenerateDistinctPrivateStartsAndNonces()
        {
            using var first = new StandardChildHandshake();
            using var second = new StandardChildHandshake();
            var a = new byte[StandardChildHandshake.StartRecordLength];
            var b = new byte[StandardChildHandshake.StartRecordLength];
            try
            {
                Assert.That(first.TryWriteStartRecord(a), Is.True);
                Assert.That(second.TryWriteStartRecord(b), Is.True);
                Assert.That(a[a.Length - 1], Is.EqualTo((byte)'\n'));
                Assert.That(b[b.Length - 1], Is.EqualTo((byte)'\n'));
                int sessionOffset = (Magic + " START ").Length;
                int keyOffset = sessionOffset + 33;
                Assert.That(a.AsSpan(sessionOffset, 32).SequenceEqual(b.AsSpan(sessionOffset, 32)), Is.False);
                Assert.That(a.AsSpan(keyOffset, 64).SequenceEqual(b.AsSpan(keyOffset, 64)), Is.False);
                Assert.That(InternalKey(first).Any(value => value != 0), Is.True);
                Assert.That(first.TryReadReady(Ready, out _), Is.True);
                Assert.That(second.TryReadReady(Ready, out _), Is.True);
                Assert.That(first.TryCreateHello(out string helloA), Is.True);
                Assert.That(second.TryCreateHello(out string helloB), Is.True);
                Assert.That(string.Equals(helloA.Substring(helloA.Length - 65), helloB.Substring(helloB.Length - 65),
                    StringComparison.Ordinal), Is.False);
            }
            finally
            {
                CryptographicOperations.ZeroMemory(a);
                CryptographicOperations.ZeroMemory(b);
            }
        }

        [TestCase(1)]
        [TestCase(65535)]
        public void ReadyPortUsesCanonicalDecimalBoundaries(int port)
        {
            using var client = FixedClient();
            WriteStart(client);
            Assert.That(client.TryReadReady("READY LOCAL-STANDARD 127.0.0.1:" + port.ToString(CultureInfo.InvariantCulture),
                out int selected), Is.True);
            Assert.That(selected, Is.EqualTo(port));
            Assert.That(client.IsAuthenticated, Is.False);
        }

        [TestCase(null)]
        [TestCase("READY LOCAL-STANDARD 127.0.0.1:")]
        [TestCase("READY LOCAL-STANDARD 127.0.0.1:0")]
        [TestCase("READY LOCAL-STANDARD 127.0.0.1:04197")]
        [TestCase("READY LOCAL-STANDARD 127.0.0.1:65536")]
        [TestCase("READY LOCAL-STANDARD 127.0.0.1:+41973")]
        [TestCase("READY LOCAL-STANDARD 127.0.0.1:4 1973")]
        [TestCase("READY LOCAL-STANDARD 127.0.0.1:41973 ")]
        [TestCase(" READY LOCAL-STANDARD 127.0.0.1:41973")]
        [TestCase("READY  LOCAL-STANDARD 127.0.0.1:41973")]
        [TestCase("READY LOCAL-STANDARD 127.0.0.1:41973\r")]
        [TestCase("READY LOCAL-STANDARD 127.0.0.1:41973\n")]
        [TestCase("READY LOCAL-STANDARD 127.0.0.1:٤١٩٧٣")]
        [TestCase("READY LOCAL-STANDARD localhost:41973")]
        [TestCase("READY LOCAL-STANDARD 127.0.0.2:41973")]
        [TestCase("READY LOCAL-STANDARD [::1]:41973")]
        [TestCase("READY COMMANDER 127.0.0.1:41973")]
        public void InvalidReadyFailsClosed(string line)
        {
            using var client = FixedClient();
            byte[] key = InternalKey(client);
            WriteStart(client);
            Assert.That(client.TryReadReady(line, out int port), Is.False);
            Assert.That(port, Is.Zero);
            Assert.That(client.TryReadReady(Ready, out _), Is.False, "a failed child cannot recover");
            AssertWiped(client, key);
        }

        [TestCase("version")]
        [TestCase("mode")]
        [TestCase("session")]
        [TestCase("echo-nonce")]
        [TestCase("changed-server-nonce")]
        [TestCase("upper-hex")]
        [TestCase("wrong-proof")]
        [TestCase("role-reflection")]
        [TestCase("missing-lf")]
        [TestCase("crlf")]
        [TestCase("tab")]
        [TestCase("double-space")]
        [TestCase("non-ascii")]
        [TestCase("same-read-json")]
        [TestCase("oversized")]
        public void MalformedOrMismatchedChallengeNeverEmitsClientProof(string mutation)
        {
            using var client = FixedClient();
            byte[] key = InternalKey(client);
            ReachedChallenge(client);
            string bad = mutation switch
            {
                "version" => Challenge.Replace("/1 ", "/2 "),
                "mode" => Challenge.Replace("LOCAL-STANDARD", "COMMANDER"),
                "session" => Challenge.Replace(Session, new string('0', 32)),
                "echo-nonce" => Challenge.Replace(ClientNonce, new string('0', 64)),
                "changed-server-nonce" => Challenge.Replace(ServerNonce, new string('1', 64)),
                "upper-hex" => Challenge.Replace(ServerProof, ServerProof.ToUpperInvariant()),
                "wrong-proof" => Challenge.Replace(ServerProof, "0" + ServerProof.Substring(1)),
                "role-reflection" => Challenge.Replace(ServerProof, ClientProof),
                "missing-lf" => Challenge.TrimEnd('\n'),
                "crlf" => Challenge.Replace("\n", "\r\n"),
                "tab" => Challenge.Replace(" CHALLENGE ", "\tCHALLENGE "),
                "double-space" => Challenge.Replace(" CHALLENGE ", " CHALLENGE  "),
                "non-ascii" => Challenge.Replace(" CHALLENGE ", "\u00a0CHALLENGE "),
                "same-read-json" => Challenge + "{\"type\":\"hello\"}\n",
                _ => new string('a', StandardChildHandshake.MaxFrameBytes) + "\n"
            };
            Assert.That(client.TryCreateClientProof(Encoding.UTF8.GetBytes(bad), out string prove), Is.False);
            Assert.That(prove, Is.Null);
            Assert.That(client.TryCreateClientProof(Bytes(Challenge), out _), Is.False);
            Assert.That(client.TryVerifyAccept(Bytes(Accept)), Is.False);
            Assert.That(client.IsAuthenticated, Is.False);
            AssertWiped(client, key);
        }

        [TestCase("port")]
        [TestCase("other-client-nonce")]
        public void ReplayedChallengeFromOtherTranscriptIsRejected(string mismatch)
        {
            using var client = FixedClient(changeClientNonce: mismatch == "other-client-nonce");
            byte[] key = InternalKey(client);
            ReachedChallenge(client, mismatch == "port" ? "READY LOCAL-STANDARD 127.0.0.1:41974" : Ready);
            Assert.That(client.TryCreateClientProof(Bytes(Challenge), out var response), Is.False);
            Assert.That(response, Is.Null);
            AssertWiped(client, key);
        }

        [TestCase("mode")]
        [TestCase("session")]
        [TestCase("role-reflection")]
        [TestCase("uppercase")]
        [TestCase("corrupt")]
        [TestCase("embedded-content")]
        [TestCase("crlf")]
        public void InvalidAcceptCannotAdmitOrBeRetried(string mutation)
        {
            using var client = FixedClient();
            byte[] key = InternalKey(client);
            ReachedChallenge(client);
            Assert.That(client.TryCreateClientProof(Bytes(Challenge), out _), Is.True);
            string bad = mutation switch
            {
                "mode" => Accept.Replace("LOCAL-STANDARD", "COMMANDER"),
                "session" => Accept.Replace(Session, new string('0', 32)),
                "role-reflection" => Accept.Replace(AcceptProof, ServerProof),
                "uppercase" => Accept.Replace(AcceptProof, AcceptProof.ToUpperInvariant()),
                "corrupt" => Accept.Replace(AcceptProof, "0" + AcceptProof.Substring(1)),
                "embedded-content" => Accept + "{\"type\":\"state\"}\n",
                _ => Accept.Replace("\n", "\r\n")
            };
            Assert.That(client.TryVerifyAccept(Bytes(bad)), Is.False);
            Assert.That(client.TryVerifyAccept(Bytes(Accept)), Is.False);
            Assert.That(client.IsAuthenticated, Is.False);
            AssertWiped(client, key);
        }

        [TestCase("start")]
        [TestCase("ready")]
        [TestCase("hello")]
        [TestCase("proof")]
        [TestCase("accept")]
        public void EveryDuplicateFrameAbortsTheHandshake(string target)
        {
            using var client = FixedClient();
            var key = InternalKey(client);
            var buffer = new byte[StandardChildHandshake.StartRecordLength];
            try
            {
                Assert.That(client.TryWriteStartRecord(buffer), Is.True);
                if (target == "start")
                {
                    Assert.That(client.TryWriteStartRecord(buffer), Is.False);
                    Assert.That(buffer.All(b => b == 0), Is.True, "duplicate START must erase a reused caller buffer");
                }
                else
                {
                    Assert.That(client.TryReadReady(Ready, out _), Is.True);
                    if (target == "ready") Assert.That(client.TryReadReady(Ready, out _), Is.False);
                    else
                    {
                        Assert.That(client.TryCreateHello(out _), Is.True);
                        if (target == "hello") Assert.That(client.TryCreateHello(out _), Is.False);
                        else
                        {
                            Assert.That(client.TryCreateClientProof(Bytes(Challenge), out _), Is.True);
                            if (target == "proof") Assert.That(client.TryCreateClientProof(Bytes(Challenge), out _), Is.False);
                            else
                            {
                                Assert.That(client.TryVerifyAccept(Bytes(Accept)), Is.True);
                                Assert.That(client.TryVerifyAccept(Bytes(Accept)), Is.False);
                            }
                        }
                    }
                }
                Assert.That(client.IsAuthenticated, Is.False);
                AssertWiped(client, key);
            }
            finally
            {
                CryptographicOperations.ZeroMemory(buffer);
            }
        }

        [TestCase("ready-without-start")]
        [TestCase("hello-without-ready")]
        [TestCase("proof-without-hello")]
        [TestCase("accept-without-proof")]
        [TestCase("small-start-buffer")]
        public void SkippedOrInvalidStepsCannotExposeCredentials(string scenario)
        {
            using var client = FixedClient();
            byte[] key = InternalKey(client);
            switch (scenario)
            {
                case "ready-without-start":
                    Assert.That(client.TryReadReady(Ready, out _), Is.False);
                    break;
                case "hello-without-ready":
                    WriteStart(client);
                    Assert.That(client.TryCreateHello(out _), Is.False);
                    break;
                case "proof-without-hello":
                    WriteStart(client);
                    Assert.That(client.TryReadReady(Ready, out _), Is.True);
                    Assert.That(client.TryCreateClientProof(Bytes(Challenge), out _), Is.False);
                    break;
                case "accept-without-proof":
                    ReachedChallenge(client);
                    Assert.That(client.TryVerifyAccept(Bytes(Accept)), Is.False);
                    break;
                default:
                    var shortBuffer = new byte[StandardChildHandshake.StartRecordLength - 1];
                    shortBuffer[0] = 17;
                    Assert.That(client.TryWriteStartRecord(shortBuffer), Is.False);
                    Assert.That(shortBuffer.All(b => b == 0), Is.True);
                    break;
            }
            Assert.That(client.IsAuthenticated, Is.False);
            AssertWiped(client, key);
        }

        [Test]
        public void DisposingDuringHandshakeWipesKeyAndCannotBeReopened()
        {
            var client = FixedClient();
            byte[] key = InternalKey(client);
            ReachedChallenge(client);
            client.Dispose();
            client.Dispose();
            Assert.That(client.TryCreateClientProof(Bytes(Challenge), out var response), Is.False);
            Assert.That(response, Is.Null);
            Assert.That(client.IsAuthenticated, Is.False);
            AssertWiped(client, key);
        }

        static byte[] Bytes(string value) => Encoding.ASCII.GetBytes(value);

        static StandardChildHandshake FixedClient(bool changeClientNonce = false)
        {
            // Deterministic injection is test-only: the public constructor always uses the standard CSPRNG.
            var constructor = typeof(StandardChildHandshake).GetConstructor(BindingFlags.NonPublic | BindingFlags.Instance,
                null, new [] { typeof(byte[]) }, null);
            var hex = Session + Key + ClientNonce;
            var material = Enumerable.Range(0, hex.Length / 2).Select(i => Convert.ToByte(hex.Substring(i * 2, 2), 16)).ToArray();
            if (changeClientNonce) material[material.Length - 1] ^= 1;
            var client = (StandardChildHandshake)constructor.Invoke(new object[] { material });
            Assert.That(material.All(b => b == 0), Is.True);
            return client;
        }

        static byte[] InternalKey(StandardChildHandshake client) => (byte[])typeof(StandardChildHandshake)
            .GetField("key", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(client);

        static void AssertWiped(StandardChildHandshake client, byte[] reference)
        {
            Assert.That(reference.All(b => b == 0), Is.True, "retained key array was erased");
            Assert.That(InternalKey(client), Is.Null);
        }

        static void WriteStart(StandardChildHandshake client)
        {
            var buffer = new byte[StandardChildHandshake.StartRecordLength];
            try { Assert.That(client.TryWriteStartRecord(buffer), Is.True); }
            finally { CryptographicOperations.ZeroMemory(buffer); }
        }

        static void ReachedChallenge(StandardChildHandshake client, string ready = Ready)
        {
            WriteStart(client);
            Assert.That(client.TryReadReady(ready, out _), Is.True);
            Assert.That(client.TryCreateHello(out _), Is.True);
        }
    }
}
