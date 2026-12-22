using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using MTGFabric.Campaign;
using MTGFabric.UI;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace MTGFabric.Tests
{
    public class CampaignSaveLibraryViewTest
    {
        [UnityTest]
        public IEnumerator TheCampaignMenuSelectsAnExactResumeRowAndKeepsCreateSeparate()
        {
            string root = Path.Combine(Path.GetTempPath(), "MTGFabric-SaveMenu-" + Guid.NewGuid().ToString("N"));
            var layer = new GameObject("Campaign save menu smoke", typeof(RectTransform), typeof(Canvas));
            layer.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
            var events = EventSystem.current;
            bool ownsEvents = events == null;
            if (ownsEvents)
            {
                events = new GameObject("Campaign navigation test EventSystem", typeof(EventSystem)).GetComponent<EventSystem>();
                events.sendNavigationEvents = false; // matches the app input arbitration
            }
            var oldFocus = events.currentSelectedGameObject;
            try
            {
                RunStore.Save(new RunState { heroes = new List<Hero> { new Hero { id = "host", name = "Test host" } } },
                    Path.Combine(root, "run.json"));
                string completed = Guid.NewGuid().ToString("N");
                RunStore.Save(new RunState { status = RunState.Status.Won, heroes = new List<Hero> { new Hero { id = "done", name = "Winner" } } },
                    Path.Combine(root, RunCatalog.SlotsFolder, completed + ".json"));
                string unavailable = Guid.NewGuid().ToString("N");
                File.WriteAllText(Path.Combine(root, RunCatalog.SlotsFolder, unavailable + ".json"), "broken");
                var actions = new List<RunCheckpoint>();
                var menu = new MenuScreen(layer.transform, Path.GetFullPath(Path.Combine(Application.dataPath, "../..")), _ => { }, (_, _, _, _, _) => { })
                {
                    CampaignSaves = () => RunCatalog.Discover(root),
                    CampaignHost = actions.Add,
                };
                var handler = typeof(MenuScreen).GetMethod("HandlePlayNavigation", BindingFlags.Instance | BindingFlags.NonPublic);
                Assert.IsNotNull(handler, "use the scoped keyboard/controller route, not Button.onClick");
                var navigate = (Func<MoveDirection, bool, bool>)Delegate.CreateDelegate(typeof(Func<MoveDirection, bool, bool>), menu, handler);
                yield return null;
                Canvas.ForceUpdateCanvases();
                AssertFocus(events, Find(layer, "Audience Single Player"));
                Assert.IsTrue(navigate(MoveDirection.None, true), "submit Single Player");
                EnterCampaign(layer, events, navigate);
                Assert.IsNull(FindVisible(layer, "Join run"), "Single Player hides the multiplayer join form");
                yield return null;
                Canvas.ForceUpdateCanvases();
                var resume = Find(layer, "Resume adventure " + RunCatalog.LegacyId);
                AssertFocus(events, resume);
                Assert.IsTrue(resume.interactable);
                Assert.IsFalse(Find(layer, "Resume adventure " + completed).interactable);
                Assert.IsFalse(Find(layer, "Resume adventure " + unavailable).interactable);
                Find(layer, "Resume adventure " + completed).onClick.Invoke();
                Find(layer, "Resume adventure " + unavailable).onClick.Invoke();
                Assert.IsEmpty(actions, "disabled rows cannot be used to start a session");
                Assert.IsTrue(navigate(MoveDirection.None, true), "submit the focused resume row");
                Assert.AreEqual(RunCatalog.LegacyId, actions.Single().Id);
                Assert.IsTrue(navigate(MoveDirection.Up, false), "move from the preferred resume row to Back");
                AssertFocus(events, Find(layer, "Back to modes"));
                Assert.IsTrue(navigate(MoveDirection.None, true), "submit the Campaign Back control");
                AssertFocus(events, Find(layer, "Mode Campaign"));
                Assert.IsTrue(navigate(MoveDirection.None, true), "reopen Campaign from the restored card");
                AssertFocus(events, Find(layer, "Resume adventure " + RunCatalog.LegacyId));
                Find(layer, "New run").Select();
                Assert.IsTrue(navigate(MoveDirection.None, true), "submit the separately focused New run button");
                Assert.AreEqual(2, actions.Count);
                Assert.IsNull(actions[1], "only the explicit Create button creates a new slot");

                Submit(layer, navigate, "Back to modes");
                Submit(layer, navigate, "Back to Play");
                AssertFocus(events, Find(layer, "Audience Single Player"));
                Assert.IsTrue(navigate(MoveDirection.Right, false), "move right to Multiplayer");
                AssertFocus(events, Find(layer, "Audience Multiplayer"));
                Assert.IsTrue(navigate(MoveDirection.None, true), "submit Multiplayer");
                EnterCampaign(layer, events, navigate);
                Assert.IsNotNull(FindVisible(layer, "Join run"), "Multiplayer exposes the Campaign join form");
                Assert.IsNotNull(FindVisible(layer, "New run"), "Multiplayer can host a newly created adventure");
                AssertFocus(events, Find(layer, "Resume adventure " + RunCatalog.LegacyId));
                Assert.IsTrue(navigate(MoveDirection.None, true), "Multiplayer can host the exact saved slot");
                Assert.AreEqual(3, actions.Count);
                Assert.AreEqual(RunCatalog.LegacyId, actions[2].Id);
                Submit(layer, navigate, "Back to modes");
                AssertFocus(events, Find(layer, "Mode Campaign"));
                Submit(layer, navigate, "Back to Play");
                AssertFocus(events, Find(layer, "Audience Multiplayer"));
                Assert.AreEqual(3, RunCatalog.Discover(root).Checkpoints.Count, "menu inspection itself never writes a save");

                Assert.IsTrue(navigate(MoveDirection.None, true), "return to the Multiplayer mode picker");
                Submit(layer, navigate, "Mode Commander");
                ChooseHostCount(layer, navigate, "Friends", 3);
                ChooseHostCount(layer, navigate, "AI players", 0);
                Submit(layer, navigate, "Back to modes");
                Submit(layer, navigate, "Mode Eldrazi Overlord");
                ChooseHostCount(layer, navigate, "Friends", 1);
                ChooseHostCount(layer, navigate, "AI allies", 1);
                Submit(layer, navigate, "Back to modes");
                Submit(layer, navigate, "Mode Commander");
                AssertHostCount(layer, "Friends", 3);
                AssertHostCount(layer, "AI players", 0);
                Submit(layer, navigate, "Back to modes");
                Submit(layer, navigate, "Mode Eldrazi Overlord");
                AssertHostCount(layer, "Friends", 1);
                AssertHostCount(layer, "AI allies", 1);
            }
            finally
            {
                if (ownsEvents) Object.Destroy(events.gameObject);
                else events.SetSelectedGameObject(oldFocus != null && oldFocus.activeInHierarchy ? oldFocus : null);
                Object.Destroy(layer);
                string parent = Path.GetFullPath(Path.GetTempPath()).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                if (Path.GetDirectoryName(root) == parent && Path.GetFileName(root).StartsWith("MTGFabric-SaveMenu-", StringComparison.Ordinal)
                    && Directory.Exists(root)) Directory.Delete(root, true);
            }
        }

        static void AssertFocus(EventSystem events, Button expected) =>
            Assert.That(events.currentSelectedGameObject, Is.SameAs(expected.gameObject), "selection: " + expected.name);

        static void EnterCampaign(GameObject layer, EventSystem events, Func<MoveDirection, bool, bool> navigate)
        {
            AssertFocus(events, Find(layer, "Mode Commander"));
            Assert.IsTrue(navigate(MoveDirection.Right, false), "move right to Overlord in the mode picker");
            AssertFocus(events, Find(layer, "Mode Eldrazi Overlord"));
            Assert.IsTrue(navigate(MoveDirection.Right, false), "move right to Campaign");
            AssertFocus(events, Find(layer, "Mode Campaign"));
            Assert.IsTrue(navigate(MoveDirection.None, true), "submit the focused Campaign card");
        }

        static void Submit(GameObject layer, Func<MoveDirection, bool, bool> navigate, string name)
        {
            Find(layer, name).Select();
            Assert.IsTrue(navigate(MoveDirection.None, true), "submit " + name);
        }

        static void ChooseHostCount(GameObject layer, Func<MoveDirection, bool, bool> navigate, string row, int count)
        {
            HostCount(layer, row, count).Select();
            Assert.IsTrue(navigate(MoveDirection.None, true), "submit " + row + " count " + count);
            AssertHostCount(layer, row, count);
        }

        static void AssertHostCount(GameObject layer, string row, int count) =>
            Assert.IsNotNull(HostCount(layer, row, count).GetComponentInChildren<MenuTrim>(),
                row + " count " + count + " remains selected");

        static Button HostCount(GameObject layer, string row, int count)
        {
            var label = layer.GetComponentsInChildren<TextMeshProUGUI>().Single(t => t.name == "Label" && t.text == row);
            return label.transform.parent.GetComponentsInChildren<Button>().Single(b => b.name == "Button " + count);
        }

        static Button FindVisible(GameObject layer, string name) =>
            layer.GetComponentsInChildren<Button>().FirstOrDefault(b => b.name == name);

        static Button Find(GameObject layer, string name)
        {
            var button = FindVisible(layer, name);
            Assert.IsNotNull(button, name);
            return button;
        }
    }
}
