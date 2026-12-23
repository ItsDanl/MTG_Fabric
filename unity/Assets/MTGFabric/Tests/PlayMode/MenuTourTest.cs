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
                MTGFabric.UI.DoorLeaves.Create(layer, "Test leaves", new MTGFabric.UI.HallLamps());
                foreach (var leaf in layer.GetComponentsInChildren<MTGFabric.UI.DoorLeaves>(true)) Assert.IsNotNull(leaf.GetComponent<CanvasRenderer>());
                MTGFabric.UI.SpellPulse.Play(layer, Vector3.zero, Color.white, 40, MTGFabric.UI.SpellPulse.Style.Strike);
                var pulse = layer.GetComponentInChildren<MTGFabric.UI.FxQuad>();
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
                    Assert.AreEqual(54f, ((RectTransform)button.transform).rect.height, 0.1f);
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

            Click("Tile green-omnath"); // chooses it; its button opens it
            Click("Edit deck");
            yield return new WaitForSecondsRealtime(6f); // Scryfall facts + images
            Assert.IsTrue(GameObject.Find("Deck Editor") != null, "the deck editor opens");
            yield return Shot("m2-editor");

            if (GameObject.Find("Deck list") == null) Click("Switch view");
            yield return null;
            // Art picker: point at a row (its toolbar appears), click the first tool (Change art).
            var row = GameObject.FindObjectsByType<RectTransform>(FindObjectsSortMode.None).First(t => t.name.StartsWith("Row ")).gameObject;
            UnityEngine.EventSystems.ExecuteEvents.Execute(row, new UnityEngine.EventSystems.PointerEventData(UnityEngine.EventSystems.EventSystem.current),
                UnityEngine.EventSystems.ExecuteEvents.pointerEnterHandler);
            yield return null;
            GameObject.Find("Card tools").transform.Find("Art").GetComponent<Button>().onClick.Invoke();
            yield return new WaitForSecondsRealtime(5f); // every printing from Scryfall
            Assert.IsNotNull(GameObject.Find("Printing Picker"), "the art picker opens");
            yield return Shot("m2b-art-picker");
            GameObject.Find("Close art picker").GetComponent<Button>().onClick.Invoke();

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
            Assert.IsTrue(GameObject.Find("Import") != null, "the import popup opens");
            yield return Shot("m3-import");

            FabricApp.Instance.ShowMenu();
            Click("Nav Play");
            Assert.IsNull(GameObject.Find("Nav Campaign"), "Campaign is a mode, not a competing top-level page");
            Assert.IsNotNull(GameObject.Find("Audience Single Player"), "the first door is Singleplayer");
            Assert.IsNotNull(GameObject.Find("Audience Multiplayer"), "the second door is Multiplayer");
            Assert.IsNull(GameObject.Find("Mode Commander"), "the ways to play are behind the first doors");
            Click("Audience Multiplayer");
            AssertCommonModes();
            Assert.IsNull(GameObject.Find("Open Standard vs AI"), "Standard is local only");
            Assert.IsNull(GameObject.Find("Mode Test Table"), "Test Table is local only");
            Assert.IsNotNull(GameObject.Find("Join game"), "Multiplayer can join a friend");
            Click("Mode Commander");
            AssertSetupFocus("Online friend seats");
            yield return new WaitForSecondsRealtime(0.5f);
            Assert.IsNotNull(GameObject.Find("Host game"), "Multiplayer offers Commander hosting");
            yield return Shot("m4-join");
            Assert.IsNull(GameObject.Find("Start game"), "Multiplayer does not show local AI setup");
            Click("Back to modes");
            AssertSelected("Mode Commander");
            Click("Mode Eldrazi Overlord");
            AssertSetupFocus("Online friend seats");
            Assert.IsNotNull(GameObject.Find("Host game"), "Multiplayer still offers Overlord hosting");
            Assert.IsNull(GameObject.Find("Start Overlord"), "Multiplayer does not show solo boss setup");
            Click("Back to modes");
            AssertSelected("Mode Eldrazi Overlord");
            Click("Back to start");
            AssertSelected("Audience Multiplayer");
            Click("Audience Single Player");
            Assert.IsNull(GameObject.Find("Join game"), "Single Player does not show a Join control");
            AssertCommonModes();
            Click("Mode Commander");
            AssertSetupFocus("Commander opponent count");
            Assert.IsNotNull(GameObject.Find("Start game"), "Single Player retains Commander vs AI");
            Click("Back to modes");
            Click("Mode Eldrazi Overlord");
            AssertSetupFocus("Overlord difficulty");
            Assert.IsNotNull(GameObject.Find("Start Overlord"), "Single Player retains Overlord with optional AI allies");
            Assert.IsNull(GameObject.Find("Host game"), "Single Player does not show a Host control");
            Click("Back to modes");

            FabricApp.Instance.ShowMenu();
            Click("Nav Personalize");
            yield return new WaitForSecondsRealtime(1f);
            Assert.IsNotNull(GameObject.Find("Save profile"), "Personalize opens from the menu");
            yield return Shot("m4b-personalize");
            Click("Close personalize");
            yield return null;
            Assert.IsNull(GameObject.Find("Personalize"), "Back returns to the menu");
            Click("Nav Personalize");
            Click("Nav Play");
            yield return null;
            Assert.IsNull(GameObject.Find("Personalize"), "another page closes Personalize");

            var settings = GameObject.Find("Nav Settings");
            if (settings != null)
            {
                settings.GetComponent<Button>().onClick.Invoke();
                yield return new WaitForSecondsRealtime(0.5f);
                yield return Shot("m5-settings");
            }
            Click("Nav Play");
            Click("Audience Multiplayer");
            Click("Mode Campaign");
            Assert.IsNotNull(GameObject.Find("New run"), "Multiplayer Campaign opens adventure setup");
            Assert.IsNotNull(GameObject.Find("Join run"), "friends can still join a Campaign");
            yield return Shot("m6-campaign");
            Click("Back to modes"); // leave the menu in the hall
        }

        static void AssertCommonModes()
        {
            foreach (string mode in new[] { "Mode Commander", "Mode Eldrazi Overlord", "Mode Campaign" })
                Assert.IsNotNull(GameObject.Find(mode), mode + " is discoverable for the chosen audience");
        }

        static void AssertSetupFocus(string row)
        {
            var focused = UnityEngine.EventSystems.EventSystem.current?.currentSelectedGameObject;
            Assert.IsNotNull(focused, "Setup should focus a control");
            Assert.That(focused.transform.parent.name, Is.EqualTo(row), "focus the relevant setup chip, not Start or Back");
            Assert.IsTrue(focused.GetComponent<Button>().IsInteractable());
        }

        static void AssertSelected(string name)
        {
            var expected = GameObject.Find(name);
            Assert.IsNotNull(expected, "Back reveals " + name);
            Assert.That(UnityEngine.EventSystems.EventSystem.current?.currentSelectedGameObject,
                Is.SameAs(expected), "Back restores " + name);
        }

        static void Click(string name)
        {
            var go = GameObject.Find(name);
            Assert.IsNotNull(go, "no object named " + name);
            go.GetComponent<Button>().onClick.Invoke();
        }

        internal static IEnumerator Shot(string name)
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
                // A test that asked for a screen size gets it: another size here would lay the table out anew mid-game.
                bool sized = Screen.width >= 1280;
                var target = RenderTexture.GetTemporary(sized ? Screen.width : 1440, sized ? Screen.height : 810, 24);
                var saved = RenderTexture.active;
                var frame = new Texture2D(target.width, target.height, TextureFormat.RGB24, false);
                try
                {
                    camera.targetTexture = target;
                    canvas.worldCamera = camera;
                    canvas.renderMode = RenderMode.ScreenSpaceCamera;
                    // Panels fit themselves to the new size, and cards slide to where it puts them.
                    for (float end = Time.realtimeSinceStartup + 0.8f; Time.realtimeSinceStartup < end;) { camera.Render(); yield return null; }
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
