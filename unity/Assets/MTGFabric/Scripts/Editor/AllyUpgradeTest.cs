using System.IO;
using System.Linq;
using MTGFabric.Campaign;
using MTGFabric.Engine;
using MTGFabric.UI;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;

namespace MTGFabric.EditorTools
{
    /// <summary>
    /// Developer check for AI ally upgrades: a pretend ally with a random starter deck opens 3 booster packs
    /// (mtgbridge.BoosterPacks), then Forge picks its swaps (mtgbridge.AllyUpgrade). The Console lists them.
    /// Nothing is added to a run; Play mode isn't needed.
    /// </summary>
    public static class AllyUpgradeTest
    {
        [MenuItem("MTG Fabric/Test AI ally upgrade", priority = 31)]
        static void Test()
        {
            var settings = ForgeServerSettings.CreateDefault(Application.dataPath);
            string res = Path.Combine(settings.ForgeGuiDirectory, "res");
            string content = Path.Combine(settings.RootDirectory, "content");
            var starters = DeckFile.Starters(content);
            if (starters.Count == 0) { Debug.LogError("[MTG Fabric] Ally upgrade: no starter decks in " + content); return; }
            var pick = starters.ElementAt(new System.Random().Next(starters.Count));
            var ally = new Hero { id = "test", name = "Test ally", ai = true, starterDeck = pick.Key, deck = DeckFile.ReadMain(pick.Value) };
            Debug.Log($"[MTG Fabric] Ally upgrade: {ally.starterDeck} ({ally.deck.Count} cards). Making 3 packs with Forge…");
            var watch = System.Diagnostics.Stopwatch.StartNew();

            ForgeTool.Run(settings, "mtgbridge.BoosterPacks", new[] { res, "3" }, packsLine => MainThread.Post(() =>
            {
                JObject packs;
                try { packs = JObject.Parse(packsLine ?? "{}"); }
                catch (System.Exception) { Debug.LogError("[MTG Fabric] Ally upgrade: packs not JSON: " + packsLine); return; }
                foreach (var p in packs["packs"] ?? new JArray())
                    ally.cards.AddRange(p["cards"].Select(c => (string)c["name"]));
                Debug.Log($"[MTG Fabric] Ally upgrade: {ally.cards.Count} cards from packs ({watch.Elapsed.TotalSeconds:0.0} s). Asking Forge for swaps…");

                string request = Path.Combine(Application.temporaryCachePath, "ally-upgrade-test.json");
                File.WriteAllText(request, AllyBrain.UpgradeRequest(ally).ToString());
                ForgeTool.Run(settings, "mtgbridge.AllyUpgrade", new[] { res, request }, line => MainThread.Post(() =>
                {
                    var swaps = AllyBrain.ParseSwaps(line);
                    Debug.Log($"[MTG Fabric] Ally upgrade answer ({watch.Elapsed.TotalSeconds:0.0} s): {line}");
                    int made = AllyBrain.ApplySwaps(ally, swaps);
                    Debug.Log($"[MTG Fabric] Ally upgrade: {made} swap(s): " +
                              (swaps.Count == 0 ? "none (nothing clearly better in its colours)" : string.Join(", ", swaps.Select(s => s.cardOut + " → " + s.cardIn))) +
                              $". Deck still {ally.deck.Count} cards.");
                }));
            }));
        }
    }
}
