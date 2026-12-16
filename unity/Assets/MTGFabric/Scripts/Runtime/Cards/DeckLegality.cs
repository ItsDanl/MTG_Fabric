using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using MTGFabric.Engine;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace MTGFabric.Cards
{
    /// <summary>
    /// Which decks Forge has accepted as legal Commander decks (mtgbridge.DeckCheck), remembered per deck text: any
    /// edit makes a deck unchecked again. Only legal decks (and the repo's development test decks) can be played.
    /// Results live in legality.json beside your decks.
    /// </summary>
    public static class DeckLegality
    {
        sealed class Entry
        {
            public string hash;
            public bool ok;
            public List<string> problems = new List<string>();
        }

        static Dictionary<string, Entry> cache;
        static readonly HashSet<string> tried = new HashSet<string>();
        static string CachePath => Path.Combine(DeckLibrary.UserFolder, "legality.json");

        /// <summary>True while Forge is checking decks in the background.</summary>
        public static bool Checking { get; private set; }

        /// <summary>A deck from the repo's bridge/test-decks: for development, playable even if not legal.</summary>
        public static bool IsDevDeck(string file, string repoRoot) =>
            repoRoot != null && Path.GetFullPath(file).StartsWith(Path.GetFullPath(Path.Combine(repoRoot, "bridge", "test-decks")),
                StringComparison.OrdinalIgnoreCase);

        /// <summary>true = legal, false = not legal, null = not checked (for this exact text).</summary>
        public static bool? IsLegal(string file)
        {
            Load();
            if (!cache.TryGetValue(Key(file), out var e) || !File.Exists(file) || e.hash != Hash(file)) return null;
            return e.ok;
        }

        public static IReadOnlyList<string> Problems(string file)
        {
            Load();
            return cache.TryGetValue(Key(file), out var e) ? e.problems : (IReadOnlyList<string>)Array.Empty<string>();
        }

        public static bool Playable(string file, string repoRoot) => IsDevDeck(file, repoRoot) || IsLegal(file) == true;

        /// <summary>Stores one DeckCheck result ({"file","ok","problems"}).</summary>
        public static void Record(JObject result)
        {
            string file = (string)result["file"];
            if (file == null || !File.Exists(file)) return;
            Load();
            cache[Key(file)] = new Entry
            {
                hash = Hash(file),
                ok = (bool?)result["ok"] == true,
                problems = result["problems"]?.Select(p => (string)p).ToList() ?? new List<string>(),
            };
            File.WriteAllText(CachePath, JsonConvert.SerializeObject(cache, Formatting.Indented));
        }

        /// <summary>Checks every deck that has no result for its current text, in one Forge run; then calls done on the main thread.</summary>
        public static void CheckUnchecked(IEnumerable<string> files, ForgeServerSettings settings, Action done)
        {
            // Each deck text is tried once per session, so a deck Forge can't read doesn't start Forge over and over.
            var todo = files.Where(f => IsLegal(f) == null && tried.Add(Key(f) + "|" + Hash(f))).ToList();
            if (todo.Count == 0 || Checking) return;
            Checking = true;
            var args = new List<string> { settings.ForgeGuiDirectory + Path.DirectorySeparatorChar + "res" };
            args.AddRange(todo);
            ForgeTool.Run(settings, "mtgbridge.DeckCheck", args.ToArray(), line => UI.MainThread.Post(() =>
            {
                try
                {
                    var r = JObject.Parse(line ?? "{}");
                    if (r["decks"] is JArray many) foreach (var d in many.OfType<JObject>()) Record(d);
                    else if (r["file"] != null) Record(r);
                }
                catch (JsonException) { /* Forge failed: the decks stay unchecked and are tried again next time */ }
                Checking = false;
                done();
            }));
        }

        // This separate, in-memory cache must never make a Standard result playable in the existing Commander menus.
        static readonly Dictionary<string, (StandardDeckValidation input, StandardDeckValidation.Result result)> standardCache
            = new Dictionary<string, (StandardDeckValidation, StandardDeckValidation.Result)>();

        /// <summary>Checks one text deck against the installed Forge Standard catalog. Callback runs on the main thread.</summary>
        public static void CheckStandard(string file, ForgeServerSettings settings, Action<StandardDeckValidation.Result> done)
        {
            if (settings == null) throw new ArgumentNullException(nameof(settings));
            if (done == null) throw new ArgumentNullException(nameof(done));
            var engine = new ForgeServerSettings
            {
                RootDirectory = settings.RootDirectory, ForgeGuiDirectory = settings.ForgeGuiDirectory,
                BridgeJar = settings.BridgeJar, JavaExecutable = settings.JavaExecutable,
            };
            void Complete(StandardDeckValidation.Result result) => UI.MainThread.Post(() => done(result));
            void Failed(Exception e) => Complete(StandardDeckValidation.Failure("Could not check Standard: " + e.Message));
            Task.Run(() =>
            {
                try
                {
                    var before = StandardDeckValidation.Capture(file, engine);
                    lock (standardCache)
                    {
                        if (before.CanCache && standardCache.TryGetValue(before.File, out var cached) && before.SameInput(cached.input))
                        {
                            Complete(cached.result);
                            return;
                        }
                    }

                    ForgeTool.Run(engine, "mtgbridge.DeckCheck", before.Arguments(), line =>
                    {
                        try
                        {
                            var result = before.ReadReply(line);
                            if (result.Legal.HasValue)
                            {
                                var after = StandardDeckValidation.Capture(before.File, engine);
                                if (!before.SameInput(after))
                                    result = StandardDeckValidation.Failure("The deck or installed Forge data changed. Retry the check.");
                                else if (before.CanCache && after.CanCache)
                                {
                                    lock (standardCache) standardCache[before.File] = (before, result);
                                }
                            }
                            Complete(result);
                        }
                        catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is ArgumentException)
                        { Failed(e); }
                    });
                }
                catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is ArgumentException)
                { Failed(e); }
            });
        }

        static void Load()
        {
            if (cache != null) return;
            try
            {
                cache = File.Exists(CachePath)
                    ? JsonConvert.DeserializeObject<Dictionary<string, Entry>>(File.ReadAllText(CachePath)) ?? new Dictionary<string, Entry>()
                    : new Dictionary<string, Entry>();
            }
            catch (JsonException) { cache = new Dictionary<string, Entry>(); }
        }

        static string Key(string file) => Path.GetFullPath(file).ToLowerInvariant();

        static string Hash(string file)
        {
            using (var sha = SHA1.Create())
                return Convert.ToBase64String(sha.ComputeHash(Encoding.UTF8.GetBytes(File.ReadAllText(file).Replace("\r\n", "\n"))));
        }
    }
}
