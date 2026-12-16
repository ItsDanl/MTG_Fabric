using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using MTGFabric.Campaign;
using MTGFabric.UI;
using NUnit.Framework;
using UnityEngine;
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
                Find(layer, "Nav Campaign").onClick.Invoke();
                yield return null;
                var resume = Find(layer, "Resume adventure " + RunCatalog.LegacyId);
                Assert.IsTrue(resume.interactable);
                Assert.IsFalse(Find(layer, "Resume adventure " + completed).interactable);
                Assert.IsFalse(Find(layer, "Resume adventure " + unavailable).interactable);
                Find(layer, "Resume adventure " + completed).onClick.Invoke();
                Find(layer, "Resume adventure " + unavailable).onClick.Invoke();
                Assert.IsEmpty(actions, "disabled rows cannot be used to start a session");
                resume.onClick.Invoke();
                Assert.AreEqual(RunCatalog.LegacyId, actions.Single().Id);
                Find(layer, "New run").onClick.Invoke();
                Assert.AreEqual(2, actions.Count);
                Assert.IsNull(actions[1], "only the explicit Create button creates a new slot");
                Assert.AreEqual(3, RunCatalog.Discover(root).Checkpoints.Count, "menu inspection itself never writes a save");
            }
            finally
            {
                Object.Destroy(layer);
                string parent = Path.GetFullPath(Path.GetTempPath()).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                if (Path.GetDirectoryName(root) == parent && Path.GetFileName(root).StartsWith("MTGFabric-SaveMenu-", StringComparison.Ordinal)
                    && Directory.Exists(root)) Directory.Delete(root, true);
            }
        }

        static Button Find(GameObject layer, string name)
        {
            var button = layer.GetComponentsInChildren<Button>().FirstOrDefault(b => b.name == name);
            Assert.IsNotNull(button, name);
            return button;
        }
    }
}
