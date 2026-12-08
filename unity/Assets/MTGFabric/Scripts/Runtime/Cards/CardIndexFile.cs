using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using MTGFabric.Engine;
using Newtonsoft.Json.Linq;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace MTGFabric.Cards
{
    /// <summary>
    /// The card index on disk: built once by Forge (mtgbridge.CardIndex, ~30 s to a few minutes the first time) and
    /// again only when Forge's cards, the bridge or our custom cards change; loaded in the background.
    /// Until it is ready the deck editor falls back to Scryfall.
    /// </summary>
    public static class CardIndexFile
    {
        /// <summary>Bump when the index's contents change shape, so old files are rebuilt.</summary>
        const string FormatVersion = "1";

        public static CardIndex Current { get; private set; }
        public static bool Building { get; private set; }
        /// <summary>Why the last build failed (null if it didn't).</summary>
        public static string LastError { get; private set; }
        /// <summary>Raised on the main thread once <see cref="Current"/> is set.</summary>
        public static event Action Ready;

        static string Folder => Path.Combine(Application.persistentDataPath, "CardIndex");

        /// <summary>Loads the index, building it with Forge first when it is missing or out of date. Safe to call often.</summary>
        public static void Ensure(ForgeServerSettings settings)
        {
            if (Current != null || Building || settings == null || string.IsNullOrEmpty(settings.ForgeGuiDirectory)) return;
            Building = true;
            LastError = null;
            string folder = Folder; // Unity's paths only on the main thread
            string index = Path.Combine(folder, "cards-index.json"), stampFile = Path.Combine(folder, "cards-index.stamp");
            string stamp = Stamp(settings);
            Task.Run(() =>
            {
                try
                {
                    if (File.Exists(index) && File.Exists(stampFile) && File.ReadAllText(stampFile) == stamp)
                    {
                        Load(index, null);
                        return;
                    }
                    Directory.CreateDirectory(folder);
                    var watch = Stopwatch.StartNew();
                    string res = Path.Combine(settings.ForgeGuiDirectory, "res");
                    ForgeTool.Run(settings, "mtgbridge.CardIndex", new[] { res, index }, line =>
                    {
                        JObject result = null;
                        try { result = JObject.Parse(line ?? "{}"); } catch (Exception) { /* not JSON: Forge failed early */ }
                        if (result != null && (bool?)result["ok"] == true && File.Exists(index))
                        {
                            File.WriteAllText(stampFile, stamp);
                            Load(index, $"built by Forge in {watch.Elapsed.TotalSeconds:0} s");
                        }
                        else Fail((string)result?["error"] ?? (string)result?["problems"]?.FirstOrDefault() ?? line ?? "no output");
                    });
                }
                catch (Exception e) { Fail(e.Message); }
            });
        }

        static void Load(string path, string note)
        {
            try
            {
                var watch = Stopwatch.StartNew();
                CardIndex index;
                using (var reader = new StreamReader(path)) index = CardIndex.Parse(reader);
                UI.MainThread.Post(() =>
                {
                    Current = index;
                    Building = false;
                    Debug.Log($"[MTG Fabric] Card index: {index.Cards.Count} cards, loaded in {watch.Elapsed.TotalSeconds:0.0} s" + (note == null ? "" : " (" + note + ")"));
                    Ready?.Invoke();
                });
            }
            catch (Exception e) { Fail("could not read the index: " + e.Message); }
        }

        static void Fail(string why) => UI.MainThread.Post(() =>
        {
            Building = false;
            LastError = why;
            Debug.LogWarning("[MTG Fabric] Card index not available (" + why + "); the deck editor uses Scryfall.");
        });

        /// <summary>What the index was built from: the bridge, Forge's cards, our custom cards. A change means rebuild.</summary>
        static string Stamp(ForgeServerSettings s)
        {
            string Of(string path) =>
                File.Exists(path) ? new FileInfo(path).Length + "@" + File.GetLastWriteTimeUtc(path).Ticks
                : Directory.Exists(path) ? Directory.GetLastWriteTimeUtc(path).Ticks.ToString() : "-";
            string res = Path.Combine(s.ForgeGuiDirectory, "res");
            string cards = Path.Combine(res, "cardsfolder", "cardsfolder.zip");
            if (!File.Exists(cards)) cards = Path.Combine(res, "cardsfolder");
            string custom = Path.Combine(s.RootDirectory ?? "", "content", "custom_cards");
            string customNewest = Directory.Exists(custom)
                ? Directory.GetFiles(custom, "*", SearchOption.AllDirectories).Select(f => File.GetLastWriteTimeUtc(f).Ticks).DefaultIfEmpty(0).Max().ToString()
                : "-";
            return string.Join("|", FormatVersion, Of(s.BridgeJar), Of(cards), customNewest);
        }
    }
}
