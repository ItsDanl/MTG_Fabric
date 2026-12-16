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
        [Test]
        public void ProceduralGraphicsHaveCanvasRenderers()
        {
            var layer = MTGFabric.UI.Ui.Rect(null, "Effects");
            try
            {
                var trim = MTGFabric.UI.MenuTrim.Add(layer, MTGFabric.UI.MenuTrim.Style.Frame);
                Assert.IsNotNull(trim.GetComponent<CanvasRenderer>());
                MTGFabric.UI.SpellPulse.Play(layer, Vector3.zero, Color.white, 40, MTGFabric.UI.SpellPulse.Style.Strike);
                var pulse = layer.GetComponentInChildren<MTGFabric.UI.SpellPulse>();
                if (MTGFabric.UI.Anim.Reduced) Assert.IsNull(pulse);
                else Assert.IsNotNull(pulse.GetComponent<CanvasRenderer>());
            }
            finally { UnityEngine.Object.Destroy(layer.gameObject); }
        }

        [UnityTest]
        public IEnumerator LongDecisionKeepsBothAnswersCompact()
        {
            var view = MTGFabric.UI.Ui.Panel(null, "Test decision", Color.black);
            try
            {
                view.gameObject.AddComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
                Canvas.ForceUpdateCanvases();
                var row = MTGFabric.UI.Stage.Question(view.rectTransform, "Use this effect?",
                    string.Concat(Enumerable.Repeat("Choose a creature on the battlefield. ", 60)));
                MTGFabric.UI.Stage.Answer(MTGFabric.UI.Ui.Button(row, "Leave it", null), false);
                MTGFabric.UI.Stage.Answer(MTGFabric.UI.Ui.Button(row, "Use it", null), true);
                yield return null;
                Canvas.ForceUpdateCanvases();
                yield return Shot("m7-question");
                Assert.AreEqual(0, view.color.a);
                foreach (var button in row.GetComponentsInChildren<Button>())
                    Assert.AreEqual(52f, ((RectTransform)button.transform).rect.height, 0.1f);
                var scroll = view.GetComponentInChildren<ScrollRect>();
                Assert.Greater(scroll.content.rect.height, scroll.viewport.rect.height);
            }
            finally { UnityEngine.Object.Destroy(view.gameObject); }
        }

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

            Click("View List");
            yield return null;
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
            Click("Button Import Deck");
            yield return new WaitForSecondsRealtime(0.5f);
            Assert.IsTrue(GameObject.Find("Import popup") != null, "the import popup opens");
            yield return Shot("m3-import");

            FabricApp.Instance.ShowMenu();
            Click("Nav Play");
            Click("Button ONLINE");
            yield return new WaitForSecondsRealtime(0.5f);
            Assert.IsTrue(GameObject.Find("Join game") != null, "the online page opens");
            yield return Shot("m4-join");

            FabricApp.Instance.ShowMenu();
            var settings = GameObject.Find("Nav Settings");
            if (settings != null)
            {
                settings.GetComponent<Button>().onClick.Invoke();
                yield return new WaitForSecondsRealtime(0.5f);
                yield return Shot("m5-settings");
            }
            Click("Nav Campaign");
            yield return Shot("m6-campaign");
            Click("Nav Play"); // leave the menu as other tests expect it
            Click("Button VS AI");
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
            Directory.CreateDirectory(dir);
            if (Application.isBatchMode)
            {
                // Batch mode has no presented frame. Render the overlay to a temporary target.
                var canvas = GameObject.Find(name == "m7-question" ? "Test decision" : "Canvas").GetComponent<Canvas>();
                var camera = new GameObject("Review camera").AddComponent<Camera>();
                camera.enabled = false;
                camera.clearFlags = CameraClearFlags.SolidColor;
                var target = RenderTexture.GetTemporary(1440, 810, 24);
                var saved = RenderTexture.active;
                var frame = new Texture2D(target.width, target.height, TextureFormat.RGB24, false);
                try
                {
                    camera.targetTexture = target;
                    canvas.worldCamera = camera;
                    canvas.renderMode = RenderMode.ScreenSpaceCamera;
                    Canvas.ForceUpdateCanvases();
                    camera.Render();
                    RenderTexture.active = target;
                    frame.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0);
                    File.WriteAllBytes(Path.Combine(dir, name + ".png"), frame.EncodeToPNG());
                }
                finally
                {
                    canvas.renderMode = RenderMode.ScreenSpaceOverlay;
                    canvas.worldCamera = null;
                    RenderTexture.active = saved;
                    camera.targetTexture = null;
                    RenderTexture.ReleaseTemporary(target);
                    UnityEngine.Object.Destroy(frame);
                    UnityEngine.Object.Destroy(camera.gameObject);
                }
                yield break;
            }
            yield return new WaitForEndOfFrame();
            var tex = ScreenCapture.CaptureScreenshotAsTexture();
            File.WriteAllBytes(Path.Combine(dir, name + ".png"), tex.EncodeToPNG());
            UnityEngine.Object.Destroy(tex);
        }
    }
}
