using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using MTGFabric.Engine;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace MTGFabric.Cards
{
    /// <summary>
    /// Request identity and reply validation for the bundled Forge Standard check. This is not a rules engine,
    /// a live tournament catalog, or a declaration that the client can start Standard matches.
    /// </summary>
    public sealed class StandardDeckValidation
    {
        public const string Format = "Standard";
        public string File { get; }
        public string Resources { get; }
        public string DeckSha256 { get; }
        public string CatalogSha256 { get; }
        public bool CanCache { get; }
        readonly string rulesStamp;

        StandardDeckValidation(string file, string resources, string deckSha256, string catalogSha256,
            string rulesStamp, bool canCache)
        {
            File = file;
            Resources = resources;
            DeckSha256 = deckSha256;
            CatalogSha256 = catalogSha256;
            this.rulesStamp = rulesStamp;
            CanCache = canCache;
        }

        public sealed class Result
        {
            /// <summary>Null means Forge did not supply a usable verdict, not that the deck is illegal.</summary>
            public bool? Legal { get; }
            public IReadOnlyList<string> Problems { get; }
            public string Error { get; }
            public string CatalogSha256 { get; }

            internal Result(bool? legal, IReadOnlyList<string> problems, string error, string catalogSha256)
            {
                Legal = legal;
                Problems = problems;
                Error = error;
                CatalogSha256 = catalogSha256;
            }
        }

        static readonly string[] modules = { "ai", "core", "game", "gui" };

        /// <summary>Snapshot deck bytes and packaged format inputs off the UI thread, before invoking Forge.</summary>
        public static StandardDeckValidation Capture(string file, ForgeServerSettings settings)
        {
            string deck = Path.GetFullPath(file);
            if (!string.Equals(Path.GetExtension(deck), ".txt", StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException("The bundled Standard check takes a .txt deck list.", nameof(file));
            string resources = Path.GetFullPath(Path.Combine(settings.ForgeGuiDirectory, "res"));
            string catalog = Path.Combine(resources, "formats", "Sanctioned", "Standard.txt");
            string bridge = Path.GetFullPath(settings.BridgeJar);
            string lib = Path.Combine(Path.GetDirectoryName(bridge), "lib");
            string archive = Path.Combine(resources, "cardsfolder", "cardsfolder.zip");
            string[] forgeJars = Directory.Exists(lib) ? Directory.GetFiles(lib, "forge-*.jar") : Array.Empty<string>();
            bool packed = System.IO.File.Exists(bridge) && System.IO.File.Exists(archive)
                && modules.All(module => forgeJars.Any(jar => Path.GetFileName(jar).StartsWith("forge-" + module + "-", StringComparison.Ordinal)));

            // Format/catalog and deck are hashed byte-for-byte. Installed jars and data use file identities;
            // loose card folders are never cached, because individual scripts can be edited in place.
            var stamp = new StringBuilder();
            stamp.AppendLine(Format).AppendLine(resources).AppendLine(settings.RootDirectory);
            AppendStamp(stamp, bridge);
            AppendStamp(stamp, archive);
            AppendStamp(stamp, Path.Combine(resources, "lists", "TypeLists.txt"));
            foreach (string jar in forgeJars.OrderBy(p => p, StringComparer.Ordinal)) AppendStamp(stamp, jar);
            foreach (string part in new[] { "editions", "setlookup", "blockdata" })
            {
                string folder = Path.Combine(resources, part);
                if (!Directory.Exists(folder)) continue;
                foreach (string path in Directory.GetFiles(folder, "*", SearchOption.AllDirectories).OrderBy(p => p, StringComparer.Ordinal))
                    AppendStamp(stamp, path);
            }

            return new StandardDeckValidation(deck, resources, Sha256(System.IO.File.ReadAllBytes(deck)),
                Sha256(System.IO.File.ReadAllBytes(catalog)), Sha256(Encoding.UTF8.GetBytes(stamp.ToString())), packed);
        }

        static void AppendStamp(StringBuilder stamp, string path)
        {
            var info = new FileInfo(path);
            stamp.Append(path).Append('\t');
            if (info.Exists) stamp.Append(info.Length).Append('\t').Append(info.LastWriteTimeUtc.Ticks);
            stamp.AppendLine();
        }

        static string Sha256(byte[] bytes)
        {
            using (var sha = SHA256.Create()) return Convert.ToBase64String(sha.ComputeHash(bytes));
        }

        public bool SameInput(StandardDeckValidation other) => other != null && File == other.File
            && DeckSha256 == other.DeckSha256 && CatalogSha256 == other.CatalogSha256 && rulesStamp == other.rulesStamp;

        public string[] Arguments() => new[] { "--format", Format, Resources, File };

        internal static Result Failure(string reason) => new Result(null, Array.Empty<string>(), reason, null);

        /// <summary>Only a verdict for this exact deck and catalog is usable; legacy and partial output fail closed.</summary>
        public Result ReadReply(string line)
        {
            try
            {
                var root = JObject.Parse(line ?? "{}");
                if (!Matches(root["format"], Format)) return Failure("Forge did not return an explicit Standard reply.");
                if (root["error"]?.Type == JTokenType.String) return Failure((string)root["error"]);
                if (!Matches(root["catalogSha256"], CatalogSha256))
                    return Failure("Forge checked a different Standard catalog. Retry the check.");
                if (!(root["decks"] is JArray decks) || decks.Count != 1 || !(decks[0] is JObject row)
                    || !Matches(row["file"], File)) return Failure("Forge did not return a verdict for this deck.");
                if (row["error"]?.Type == JTokenType.String) return Failure((string)row["error"]);
                if (!Matches(row["deckSha256"], DeckSha256)) return Failure("Forge checked different deck contents. Retry the check.");
                if (row["ok"]?.Type != JTokenType.Boolean || !(row["problems"] is JArray errors)
                    || errors.Any(e => e.Type != JTokenType.String)) return Failure("Forge returned an incomplete verdict.");
                bool legal = (bool)row["ok"];
                if (legal != (errors.Count == 0)) return Failure("Forge returned an inconsistent verdict.");
                return new Result(legal, Array.AsReadOnly(errors.Values<string>().ToArray()), null, CatalogSha256);
            }
            catch (JsonException) { return Failure("Forge did not return a readable Standard reply."); }
        }

        static bool Matches(JToken token, string value) => token?.Type == JTokenType.String
            && string.Equals((string)token, value, StringComparison.Ordinal);
    }
}