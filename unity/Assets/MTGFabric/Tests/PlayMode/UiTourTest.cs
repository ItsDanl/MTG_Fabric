using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using MTGFabric.App;
using MTGFabric.Game;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace MTGFabric.Tests
{
    /// <summary>
    /// The menu part of the screenshot tour (tools/ui-tour.ps1): every menu page is one test, reached through its real
    /// buttons from the start menu, so one broken page never hides the others. The list of pictures the tour expects is
    /// tools/ui-tour-screens.csv: add a page here and there.
    /// </summary>
    public class UiTourTest
    {
        // Page name → the buttons to press from the start menu.
        static readonly Dictionary<string, string[]> Pages = new Dictionary<string, string[]>
        {
            ["menu-play"] = new string[0],
            ["menu-solo-modes"] = new[] { "Audience Single Player" },
            ["menu-commander"] = new[] { "Audience Single Player", "Mode Commander" },
            ["menu-overlord"] = new[] { "Audience Single Player", "Mode Eldrazi Overlord" },
            ["menu-test-table"] = new[] { "Audience Single Player", "Mode Test Table" },
            ["menu-multiplayer-modes"] = new[] { "Audience Multiplayer" },
            ["menu-online"] = new[] { "Audience Multiplayer", "Mode Commander" },
            ["menu-campaign"] = new[] { "Audience Multiplayer", "Mode Campaign" },
            ["menu-decks"] = new[] { "Nav Decks" },
            ["menu-deck-import"] = new[] { "Nav Decks", "Button Import Deck" },
            ["menu-deck-new"] = new[] { "Nav Decks", "Button New deck" },
            ["menu-deck-editor"] = new[] { "Nav Decks", "Tile green-omnath" },
            ["menu-settings"] = new[] { "Nav Settings", "Jump UPDATES" },
            ["menu-settings-opponents"] = new[] { "Nav Settings", "Jump OPPONENTS" },
        };
        static IEnumerable<string> PageNames => Pages.Keys;

        [UnityTest, Explicit, Timeout(60000)]
        public IEnumerator Menu([Values(1920, 1280)] int width, [ValueSource(nameof(PageNames))] string page)
        {
#if UNITY_EDITOR
            UnityEditor.PlayModeWindow.SetCustomRenderingResolution((uint)width, (uint)(width * 9 / 16), "MTG Fabric test");
#endif
            for (float t = 0; t < 10 && (FabricApp.Instance == null || !FabricApp.Instance.IsReady); t += Time.unscaledDeltaTime) yield return null;
            Assert.IsTrue(FabricApp.Instance != null && FabricApp.Instance.IsReady, "FabricApp did not start");
            for (int i = 0; i < 10 && Screen.width != width; i++) yield return null; // the new size arrives a frame or two later
            Assert.AreEqual(width, Screen.width, "screen width");
            FabricApp.Instance.ShowMenu();
            var home = GameObject.Find("Nav Play");
            Assert.IsNotNull(home, "the start menu is not showing");
            home.GetComponent<Button>().onClick.Invoke();
            foreach (string name in Pages[page])
            {
                yield return null;
                var button = GameObject.Find(name);
                Assert.IsNotNull(button, "no button named " + name);
                button.GetComponent<Button>().onClick.Invoke();
            }
            yield return new WaitForSecondsRealtime(0.5f);
            yield return UiTour.Settle();
            yield return new WaitForEndOfFrame();
            UiTour.Save(page + "-" + width);
        }

        [TearDown]
        public void BackToMenu() => FabricApp.Instance?.ShowMenu();
    }

    /// <summary>What the tour's tests share. Nothing here runs unless tools/ui-tour.ps1 started Unity.</summary>
    static class UiTour
    {
        static bool On => Environment.GetEnvironmentVariable("MTGFABRIC_UI_TOUR") == "1";

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Boot()
        {
            if (!On) return;
            // The script gives the tour its own Unity product name, so its settings, decks and saves are not Dan's.
            if (!Application.productName.EndsWith("UI Tour"))
                throw new InvalidOperationException("The screenshot tour needs its own profile: start it with tools/ui-tour.ps1");
            Preferences.ReducedMotion = true; // no drifting effects: two runs of the same code must look the same
            Preferences.AutoPass = true; // the default, back from the last run's HoldPriority
        }

        /// <summary>The game waits on your turn instead of passing: the AIs' turns are dice, so no two runs would match.</summary>
        public static void HoldPriority() { if (On) Preferences.AutoPass = false; }

        /// <summary>Waits until the screen stops changing (card art arrived, panels landed), at most 10 seconds.</summary>
        public static IEnumerator Settle()
        {
            if (!On) yield break;
            byte[] before = null;
            int same = 0; // a count or a card can still change after one quiet moment: ask for three in a row
            for (float end = Time.realtimeSinceStartup + 10; Time.realtimeSinceStartup < end;)
            {
                yield return new WaitForEndOfFrame();
                var tex = ScreenCapture.CaptureScreenshotAsTexture();
                byte[] now = tex.GetRawTextureData();
                UnityEngine.Object.Destroy(tex);
                if (before != null && now.SequenceEqual(before)) { if (++same == 3) yield break; }
                else same = 0;
                before = now;
                yield return new WaitForSecondsRealtime(0.4f);
            }
            Debug.Log("[tour] the screen was still changing after 10 seconds");
        }

        /// <summary>Call at the end of a frame.</summary>
        public static void Save(string name)
        {
            string dir = Environment.GetEnvironmentVariable("MTGFABRIC_SCREENSHOTS");
            if (string.IsNullOrEmpty(dir)) return;
            Directory.CreateDirectory(dir);
            var tex = ScreenCapture.CaptureScreenshotAsTexture();
            File.WriteAllBytes(Path.Combine(dir, name + ".png"), tex.EncodeToPNG());
            UnityEngine.Object.Destroy(tex);
        }
    }
}
