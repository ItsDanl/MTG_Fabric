using System;
using System.Collections;
using System.IO;
using System.Linq;
using MTGFabric.App;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace MTGFabric.Tests
{
    /// <summary>
    /// Opens every menu page and popup through its real button and checks it appears, saving a screenshot of each
    /// (MTGFABRIC_SCREENSHOTS) so the menus can be reviewed without playing. No game is started.
    /// </summary>
    public class MenuTourTest
    {
        [UnityTest, Timeout(120000)]
        public IEnumerator EveryMenuPageOpens()
        {
            float until = Time.realtimeSinceStartup + 10;
            while ((FabricApp.Instance == null || !FabricApp.Instance.IsReady) && Time.realtimeSinceStartup < until) yield return null;
            Assert.IsTrue(FabricApp.Instance != null && FabricApp.Instance.IsReady, "FabricApp did not start");
            FabricApp.Instance.ShowMenu();
            yield return new WaitForSecondsRealtime(3f); // commander art from the cache
            yield return Shot("m0-play");

            Click("Nav Decks");
            yield return new WaitForSecondsRealtime(2f);
            Assert.IsTrue(GameObject.Find("Decks page") != null, "Decks page opens");
            yield return Shot("m1-decks");

            Click("Tile green-omnath");
            yield return new WaitForSecondsRealtime(6f); // Scryfall facts + images
            Assert.IsTrue(GameObject.Find("Deck Editor") != null, "the deck editor opens");
            yield return Shot("m2-editor");

            // Art picker: point at a row (its toolbar appears), click the first tool (Change art).
            var row = GameObject.FindObjectsByType<RectTransform>(FindObjectsSortMode.None).First(t => t.name.StartsWith("Row ") && t.name != "Row Tools").gameObject;
            UnityEngine.EventSystems.ExecuteEvents.Execute(row, new UnityEngine.EventSystems.PointerEventData(UnityEngine.EventSystems.EventSystem.current),
                UnityEngine.EventSystems.ExecuteEvents.pointerEnterHandler);
            yield return null;
            GameObject.Find("Row Tools").GetComponentInChildren<Button>().onClick.Invoke();
            yield return new WaitForSecondsRealtime(5f); // every printing from Scryfall
            Assert.IsNotNull(GameObject.Find("Art Picker"), "the art picker opens");
            yield return Shot("m2b-art-picker");
            GameObject.Find("Art Picker").GetComponent<Button>().onClick.Invoke();

            FabricApp.Instance.ShowMenu();
            Click("Nav Decks");
            yield return null;
            Click("Button New deck");
            yield return new WaitForSecondsRealtime(3f);
            yield return Shot("m2c-new-deck");

            FabricApp.Instance.ShowMenu();
            Click("Nav Decks");
            yield return null;
            Click("Button Import from Moxfield");
            yield return new WaitForSecondsRealtime(0.5f);
            Assert.IsTrue(GameObject.Find("Import popup") != null, "the import popup opens");
            yield return Shot("m3-import");

            FabricApp.Instance.ShowMenu();
            Click("Nav Join game");
            yield return new WaitForSecondsRealtime(0.5f);
            Assert.IsTrue(GameObject.Find("Join popup") != null, "the join popup opens");
            yield return Shot("m4-join");

            FabricApp.Instance.ShowMenu();
            var settings = GameObject.Find("Nav Settings");
            if (settings != null)
            {
                settings.GetComponent<Button>().onClick.Invoke();
                yield return new WaitForSecondsRealtime(0.5f);
                yield return Shot("m5-settings");
            }
            Click("Nav Play"); // leave the menu as other tests expect it
        }

        static void Click(string name)
        {
            var go = GameObject.Find(name);
            Assert.IsNotNull(go, "no object named " + name);
            go.GetComponent<Button>().onClick.Invoke();
        }

        static IEnumerator Shot(string name)
        {
            string dir = Environment.GetEnvironmentVariable("MTGFABRIC_SCREENSHOTS");
            if (string.IsNullOrEmpty(dir)) yield break;
            yield return new WaitForSecondsRealtime(0.3f);
            yield return new WaitForEndOfFrame();
            Directory.CreateDirectory(dir);
            var tex = ScreenCapture.CaptureScreenshotAsTexture();
            File.WriteAllBytes(Path.Combine(dir, name + ".png"), tex.EncodeToPNG());
            UnityEngine.Object.Destroy(tex);
        }
    }
}
