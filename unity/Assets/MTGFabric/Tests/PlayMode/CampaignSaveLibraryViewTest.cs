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
                Submit(layer, navigate, "Audience Single Player");
                Find(layer, "Mode Commander").Select();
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
                Submit(layer, navigate, "Back to start");
                Submit(layer, navigate, "Audience Multiplayer");
                Find(layer, "Mode Commander").Select();
                EnterCampaign(layer, events, navigate);
                Assert.IsNotNull(FindVisible(layer, "Join run"), "Multiplayer exposes the Campaign join form");
                Assert.IsNotNull(FindVisible(layer, "New run"), "Multiplayer can host a newly created adventure");
                AssertFocus(events, Find(layer, "Resume adventure " + RunCatalog.LegacyId));
                Assert.IsTrue(navigate(MoveDirection.None, true), "Multiplayer can host the exact saved slot");
                Assert.AreEqual(3, actions.Count);
                Assert.AreEqual(RunCatalog.LegacyId, actions[2].Id);
                Submit(layer, navigate, "Back to modes");
                AssertFocus(events, Find(layer, "Mode Campaign"));
                Assert.AreEqual(3, RunCatalog.Discover(root).Checkpoints.Count, "menu inspection itself never writes a save");

                Submit(layer, navigate, "Mode Commander");
                ChooseHostCount(layer, navigate, "Online friend seats", 3);
                Assert.IsFalse(layer.GetComponentsInChildren<RectTransform>().Any(t => t.name == "Online computer seats"),
                    "three friends fill the table: no seat is left for a computer");
                ChooseHostCount(layer, navigate, "Online friend seats", 2);
                ChooseHostCount(layer, navigate, "Online computer seats", 0);
                Submit(layer, navigate, "Back to modes");
                Submit(layer, navigate, "Mode Eldrazi Overlord");
                ChooseHostCount(layer, navigate, "Online friend seats", 1);
                ChooseHostCount(layer, navigate, "Online computer seats", 1);
                Submit(layer, navigate, "Back to modes");
                Submit(layer, navigate, "Mode Commander");
                AssertHostCount(layer, "Online friend seats", 2);
                AssertHostCount(layer, "Online computer seats", 0);
                Submit(layer, navigate, "Back to modes");
                Submit(layer, navigate, "Mode Eldrazi Overlord");
                AssertHostCount(layer, "Online friend seats", 1);
                AssertHostCount(layer, "Online computer seats", 1);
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
            Assert.IsTrue(navigate(MoveDirection.Right, false), "move right to the Overlord gate");
            AssertFocus(events, Find(layer, "Mode Eldrazi Overlord"));
            Assert.IsTrue(navigate(MoveDirection.Right, false), "move right to Campaign");
            AssertFocus(events, Find(layer, "Mode Campaign"));
            Assert.IsTrue(navigate(MoveDirection.None, true), "submit the focused Campaign gate");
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
            Assert.IsTrue(HostCount(layer, row, count).GetComponent<ChosenMark>().On,
                row + " count " + count + " remains selected");

        static Button HostCount(GameObject layer, string row, int count)
        {
            var tray = layer.GetComponentsInChildren<RectTransform>().Single(t => t.name == row);
            return tray.GetComponentsInChildren<Button>().Single(b => b.name == "Button " + count);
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
