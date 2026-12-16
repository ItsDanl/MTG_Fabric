using System;
using System.Collections.Generic;
using System.IO;
using MTGFabric.App;
using NUnit.Framework;

namespace MTGFabric.Tests
{
    public class ShowcaseOfflineStandardTests
    {
        const string Flag = "MTGFABRIC_OFFLINE_STANDARD_RIG", Board = "MTGFABRIC_SHOWCASE",
            Port = "MTGFABRIC_SERVER_PORT", Human = "MTGFABRIC_DECK", Ai = "MTGFABRIC_AI_DECK";
        readonly Dictionary<string, string> saved = new Dictionary<string, string>();
        string root, human, ai;

        [SetUp]
        public void MakeFixture()
        {
            foreach (string key in new[] { Flag, Board, Port, Human, Ai })
            {
                saved[key] = Environment.GetEnvironmentVariable(key);
                Set(key, null);
            }
            root = Path.Combine(Path.GetTempPath(), "mtg-fabric-local-rig-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            human = Path.Combine(root, "human.txt");
            ai = Path.Combine(root, "ai.txt");
            File.WriteAllText(human, "Deck\n60 Mountain\n");
            File.WriteAllText(ai, "Deck\n60 Mountain\n");
        }

        [TearDown]
        public void RestoreFixture()
        {
            foreach (var p in saved) Set(p.Key, p.Value);
            saved.Clear();
            if (root != null && Directory.Exists(root)) Directory.Delete(root, true);
        }

        [Test]
        public void DefaultAndExistingShowcaseOptionsAreUntouched()
        {
            Assert.IsFalse(Showcase.Enabled);
            Assert.IsNull(Showcase.Setup(root));
            Set(Board, "test-board.txt");
            Set(Port, "0");
            var setup = Showcase.Setup(root);
            Assert.IsTrue(Showcase.Enabled);
            Assert.IsTrue(setup.dev);
            Assert.AreEqual("test-board.txt", setup.board);
            Assert.AreEqual("Commander", setup.mode);
            Assert.AreEqual(Path.Combine(root, "bridge", "test-decks", "green-omnath.txt"), setup.seats[0].deck);
            Set(Board, "game");
            Assert.IsNull(Showcase.Setup(root).board);
        }

        [Test]
        public void ExplicitRigRequiresExistingExternalPortAndOneHuman()
        {
            Valid();
            var setup = Showcase.Setup(root);
            Assert.IsTrue(Showcase.Enabled);
            Assert.AreEqual(42_129, Showcase.Port);
            Assert.AreEqual("Standard", setup.mode);
            Assert.AreEqual(2, setup.seats.Count);
            Assert.AreEqual(1, setup.seats.FindAll(s => s.human).Count);
            Assert.AreEqual(human, setup.seats[0].deck);
            Assert.AreEqual(ai, setup.seats[1].deck);
            Assert.AreEqual(0, setup.HostPort);
            Assert.AreEqual(0, setup.Friends);
            Assert.IsNull(setup.JoinCode);
            Assert.IsFalse(setup.dev);
        }

        [TestCase(null)]
        [TestCase("0")]
        [TestCase("-1")]
        [TestCase("65536")]
        [TestCase("127.0.0.1:43123")]
        [TestCase(" 41230")]
        public void InvalidPortNeverStartsLegacyShowcase(string port)
        {
            Valid();
            Set(Board, "game");
            Set(Port, port);
            Refused();
        }

        [TestCase("yes")]
        [TestCase("0")]
        [TestCase("1 ")]
        public void MalformedFlagNeverStartsLegacyShowcase(string flag)
        {
            Valid();
            Set(Board, "game");
            Set(Flag, flag);
            Refused();
        }

        [Test]
        public void RefusesMissingRelativeNonTextAndNetworkFiles()
        {
            Valid();
            Set(Board, "game");
            foreach (string bad in new[] { null, "human.txt", Path.Combine(root, "missing.txt"),
                         Path.Combine(root, "deck.dck"), @"\\test.invalid\never-open.txt", "//test.invalid/never-open.txt" })
            {
                Set(Human, bad);
                Refused();
            }
        }

        void Valid()
        {
            Set(Flag, "1");
            Set(Port, "42129");
            Set(Human, human);
            Set(Ai, ai);
        }

        void Refused()
        {
            Assert.IsFalse(Showcase.Enabled);
            Assert.IsNull(Showcase.Setup(root));
        }

        static void Set(string key, string value) => Environment.SetEnvironmentVariable(key, value);
    }
}