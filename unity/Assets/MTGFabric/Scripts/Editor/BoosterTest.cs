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
    /// Developer check for the Campaign's booster packs: Forge makes one (mtgbridge.BoosterPacks) and the Console
    /// lists it; in Play mode the pack also opens on screen, as after a won fight (nothing is added to a run).
    /// </summary>
    public static class BoosterTest
    {
        [MenuItem("MTG Fabric/Test booster pack", priority = 30)]
        static void Test()
        {
            var settings = ForgeServerSettings.CreateDefault(Application.dataPath);
            string res = Path.Combine(settings.ForgeGuiDirectory, "res");
            Debug.Log("[MTG Fabric] Making a booster pack with Forge…");
            var watch = System.Diagnostics.Stopwatch.StartNew();
            ForgeTool.Run(settings, "mtgbridge.BoosterPacks", new[] { res, "1" }, line => MainThread.Post(() =>
            {
                JObject result;
                try { result = JObject.Parse(line ?? "{}"); }
                catch (System.Exception) { Debug.LogError("[MTG Fabric] Booster pack: not JSON: " + line); return; }
                var p = result["packs"]?.FirstOrDefault();
                if (p == null) { Debug.LogError("[MTG Fabric] Booster pack failed: " + line); return; }
                var pack = new Pack
                {
                    id = "test", set = (string)p["set"], setName = (string)p["name"],
                    cards = p["cards"].ToObject<System.Collections.Generic.List<PackCard>>(),
                };
                Debug.Log($"[MTG Fabric] Booster pack ({watch.Elapsed.TotalSeconds:0.0} s): {pack.setName} ({pack.set}), {pack.cards.Count} cards: " +
                          string.Join(", ", pack.cards.Select(c => c.name + " [" + c.rarity + "]")));
                if (!Application.isPlaying) return;
                var canvas = Object.FindAnyObjectByType<Canvas>();
                if (canvas != null) PackOpening.Show(canvas.transform, pack, () => { });
            }));
        }
    }
}
