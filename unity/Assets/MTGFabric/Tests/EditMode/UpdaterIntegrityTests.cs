using System;
using System.IO;
using System.Reflection;
using System.Text;
using MTGFabric.Engine;
using Newtonsoft.Json;
using NUnit.Framework;

namespace MTGFabric.Tests
{
    public sealed class UpdaterIntegrityTests
    {
        const string Good = "ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad";
        const string Other = "e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855";
        static readonly Func<string, Updater.Manifest> Parse = Bind<Func<string, Updater.Manifest>>("ParseManifest");
        static readonly Action<Stream, Updater.Part, string> Verify = Bind<Action<Stream, Updater.Part, string>>("VerifyArchive");

        static T Bind<T>(string name)
        {
            var method = typeof(Updater).GetMethod(name, BindingFlags.Static | BindingFlags.NonPublic);
            return (T)(object)Delegate.CreateDelegate(typeof(T), method);
        }

        static string Part(string additional, string size = "3")
        {
            return "{\"version\":\"v1\",\"url\":\"https://fixture.invalid/part.zip\",\"size\":" + size + additional + "}";
        }

        static string Hash(string digest) => ",\"sha256\":\"" + digest + "\"";
        static string Pair(string game, string engine) => "{\"game\":" + game + ",\"engine\":" + engine + "}";

        // Exact old reader shape/settings: additional JSON properties are ignored.
        sealed class LegacyPart { public string version, url; public long size; }
        sealed class LegacyManifest { public LegacyPart game, engine; }

        [Test]
        public void LegacyReaderIgnoresAdditiveChecksums()
        {
            var old = JsonConvert.DeserializeObject<LegacyManifest>(Pair(Part(Hash(Good)), Part(Hash(Other))));
            Assert.That(old.game.version, Is.EqualTo("v1"));
            Assert.That(old.engine.url, Is.EqualTo("https://fixture.invalid/part.zip"));
            Assert.That(old.engine.size, Is.EqualTo(3));
        }

        [Test]
        public void ExplicitLegacyMeansBothFieldsAbsent()
        {
            var manifest = Parse("\uFEFF" + Pair(Part(""), Part("")));
            Assert.That(manifest.game.sha256, Is.Null);
            Assert.That(manifest.engine.sha256, Is.Null);
        }

        [Test]
        public void KeepsDistinctGameAndEngineDigests()
        {
            var manifest = Parse(Pair(Part(Hash(Good)), Part(Hash(Other.ToUpperInvariant()))));
            Assert.That(manifest.game.sha256, Is.EqualTo(Good));
            Assert.That(manifest.engine.sha256, Is.EqualTo(Other.ToUpperInvariant()));
        }

        [TestCase(",\"sha256\":null")]
        [TestCase(",\"sha256\":123")]
        [TestCase(",\"sha256\":[]")]
        [TestCase(",\"sha256\":{}")]
        [TestCase(",\"sha256\":\"\"")]
        [TestCase(",\"sha256\":\"short\"")]
        [TestCase(",\"sha256\":\"ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ag\"")]
        [TestCase(",\"SHA256\":\"" + Good + "\"")]
        [TestCase(",\"sha256\":\"" + Good + "\",\"SHA256\":\"" + Good + "\"")]
        [TestCase(",\"sha256\":\"" + Good + "\",\"sha256\":\"" + Good + "\"")]
        public void PresentInvalidChecksumIsNotLegacy(string extra)
        {
            Assert.Catch<JsonException>(() => Parse(Pair(Part(extra), Part(Hash(Other)))));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void RejectsOneMissingDigest(bool game)
        {
            Assert.Catch<JsonException>(() => Parse(Pair(Part(game ? Hash(Good) : ""), Part(game ? "" : Hash(Other)))));
        }

        [TestCase("0")]
        [TestCase("-1")]
        [TestCase("\"3\"")]
        [TestCase("3.0")]
        public void ChecksummedPartRequiresPositiveIntegerSize(string size)
        {
            Assert.Catch<JsonException>(() => Parse(Pair(Part(Hash(Good), size), Part(Hash(Other)))));
        }

        [TestCase("abc", 3, Good, true)]
        [TestCase("abc", 3, "BA7816BF8F01CFEA414140DE5DAE2223B00361A396177A9CB410FF61F20015AD", true)]
        [TestCase("abd", 3, Good, false)]
        [TestCase("abc", 4, Good, false)]
        [TestCase("abc", 0, Good, false)]
        [TestCase("abc", 3, "", false)]
        [TestCase("", 3, Good, false)]
        [TestCase("abc", 3, null, true)]
        [TestCase("abc", 0, null, true)]
        [TestCase("abc", 4, null, false)]
        public void VerifiesCompletedStreamBeforeInstaller(string payload, int size, string hash, bool valid)
        {
            using var bytes = new MemoryStream(Encoding.UTF8.GetBytes(payload));
            var part = new Updater.Part { size = size, sha256 = hash };
            if (valid) Assert.DoesNotThrow(() => Verify(bytes, part, "game"));
            else Assert.Throws<IOException>(() => Verify(bytes, part, "game"));
        }
    }
}
