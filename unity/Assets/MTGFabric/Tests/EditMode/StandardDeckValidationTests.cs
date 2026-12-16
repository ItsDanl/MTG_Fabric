using System;
using System.IO;
using MTGFabric.Cards;
using MTGFabric.Engine;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

namespace MTGFabric.Tests
{
    public class StandardDeckValidationTests
    {
        string root, deck, catalog, jar, archive, edition;
        ForgeServerSettings engine;

        [SetUp]
        public void CreateFixture()
        {
            root = Path.Combine(Path.GetTempPath(), "mtg-fabric-standard-" + Guid.NewGuid().ToString("N"));
            deck = Path.Combine(root, "sample deck.txt");
            catalog = Path.Combine(root, "forge", "res", "formats", "Sanctioned", "Standard.txt");
            jar = Path.Combine(root, "bridge", "mtg-bridge.jar");
            archive = Path.Combine(root, "forge", "res", "cardsfolder", "cardsfolder.zip");
            edition = Path.Combine(root, "forge", "res", "editions", "One.txt");
            Write(deck, "Deck\r\n60 Forest\r\n");
            Write(catalog, "catalog A");
            Write(jar, "bridge contents");
            Write(archive, "card database");
            Write(edition, "editions");
            foreach (string module in new[] { "ai", "core", "game", "gui" })
                Write(Path.Combine(root, "bridge", "lib", "forge-" + module + "-test.jar"), module);
            engine = new ForgeServerSettings { RootDirectory = root, ForgeGuiDirectory = Path.Combine(root, "forge"), BridgeJar = jar };
        }

        [TearDown]
        public void RemoveFixture()
        {
            if (root != null && Directory.Exists(root)) Directory.Delete(root, true); // only the unique test directory
        }

        [Test]
        public void RequestUsesExplicitFormatAndOnlyPackagedData()
        {
            var request = Capture();
            Assert.IsTrue(request.CanCache);
            CollectionAssert.AreEqual(new[] { "--format", "Standard", Path.Combine(root, "forge", "res"), deck }, request.Arguments());
            Assert.IsTrue(request.SameInput(Capture()));
            File.Delete(archive);
            Assert.IsFalse(Capture().CanCache, "loose card scripts are never cached");
        }

        [TestCase("deck")]
        [TestCase("catalog")]
        [TestCase("bridge")]
        [TestCase("forge module")]
        [TestCase("card database")]
        [TestCase("edition")]
        public void StaleInputDoesNotMatch(string changed)
        {
            var request = Capture();
            string file = changed == "deck" ? deck : changed == "catalog" ? catalog : changed == "bridge" ? jar
                : changed == "forge module" ? Path.Combine(root, "bridge", "lib", "forge-game-test.jar")
                : changed == "edition" ? edition : archive;
            File.AppendAllText(file, " new");
            Assert.IsFalse(request.SameInput(Capture()));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void AcceptsOnlyARealVerdict(bool legal)
        {
            var request = Capture();
            var reply = MakeReply(request, legal);
            var result = request.ReadReply(reply.ToString(Formatting.None));
            Assert.AreEqual(legal, result.Legal);
            Assert.AreEqual(legal ? 0 : 1, result.Problems.Count);
            Assert.IsNull(result.Error);
            Assert.AreEqual(request.CatalogSha256, result.CatalogSha256);
        }

        [TestCase("legacy")]
        [TestCase("format")]
        [TestCase("catalog")]
        [TestCase("file")]
        [TestCase("deck bytes")]
        [TestCase("type")]
        [TestCase("inconsistent")]
        [TestCase("malformed")]
        [TestCase("error")]
        [TestCase("file error")]
        [TestCase("wrong batch")]
        public void UnsupportedInvalidOrStaleRepliesAreNotDeckVerdicts(string change)
        {
            var request = Capture();
            var reply = MakeReply(request, true);
            var row = (JObject)reply["decks"][0];
            switch (change)
            {
                case "legacy": reply = row; break;
                case "format": reply["format"] = "Commander"; break;
                case "catalog": reply["catalogSha256"] = "old-catalog"; break;
                case "file": row["file"] = deck + ".different"; break;
                case "deck bytes": row["deckSha256"] = "old-deck"; break;
                case "type": row["ok"] = "true"; break;
                case "inconsistent": row["problems"] = new JArray("This was not accepted."); break;
                case "error": reply["error"] = "No installed catalog"; break;
                case "file error": row["error"] = "Cannot read the deck"; break;
                case "wrong batch": ((JArray)reply["decks"]).Add(row.DeepClone()); break;
            }
            var result = request.ReadReply(change == "malformed" ? "not a JSON reply" : reply.ToString(Formatting.None));
            Assert.IsNull(result.Legal);
            Assert.IsFalse(string.IsNullOrWhiteSpace(result.Error));
            Assert.IsNull(result.CatalogSha256);
        }

        StandardDeckValidation Capture() => StandardDeckValidation.Capture(deck, engine);

        static JObject MakeReply(StandardDeckValidation request, bool legal) => new JObject
        {
            ["format"] = StandardDeckValidation.Format, ["catalogSha256"] = request.CatalogSha256,
            ["decks"] = new JArray(new JObject
            {
                ["file"] = request.File, ["deckSha256"] = request.DeckSha256, ["ok"] = legal, ["cards"] = 60,
                ["problems"] = legal ? new JArray() : new JArray("Forge did not accept this deck."),
            }),
        };

        static void Write(string file, string text)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(file));
            File.WriteAllText(file, text);
        }
    }
}