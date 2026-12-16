using System.Collections;
using System.Linq;
using MTGFabric.App;
using MTGFabric.Game;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace MTGFabric.Tests
{
    public class SettingsSearchMenuTests
    {
        [UnityTest, Timeout(30000)]
        public IEnumerator SearchFiltersTheRealMenuAndSurvivesRedrawWithoutChangingPreferences()
        {
            float until = Time.realtimeSinceStartup + 10;
            while ((FabricApp.Instance == null || !FabricApp.Instance.IsReady) && Time.realtimeSinceStartup < until)
                yield return null;
            Assert.IsTrue(FabricApp.Instance != null && FabricApp.Instance.IsReady, "FabricApp did not start");
            FabricApp.Instance.ShowMenu();
            var settings = GameObject.Find("Nav Settings").GetComponent<Button>();
            settings.onClick.Invoke();
            yield return null;

            var page = GameObject.Find("Settings page");
            var input = page.transform.Find("Settings search bar/Search settings").GetComponent<TMP_InputField>();
            var clear = page.transform.Find("Settings search bar/Clear settings search").GetComponent<Button>();
            var list = page.transform.Find("Settings").GetComponent<ScrollRect>();
            var motion = Preferences.ReducedMotion;
            var volume = Preferences.Volume;
            bool Visible(string name) => list.content.Cast<Transform>().Any(t => t.name == name && t.gameObject.activeSelf);
            string[] Headings() => list.content.GetComponentsInChildren<TMP_Text>()
                .Where(t => t.name == "Heading").Select(t => t.text).ToArray();
            try
            {
                input.text = "";
                int count = list.content.Cast<Transform>().Count(t => t.gameObject.activeSelf);
                Assert.IsTrue(Visible("Option Window"));
                var window = list.content.Cast<Transform>().First(t => t.name == "Option Window" && t.gameObject.activeSelf);
                list.content.anchoredPosition = new Vector2(0, 150);
                input.text = "fps cap";
                Assert.AreEqual(0f, list.content.anchoredPosition.y, 0.01f);
                Assert.IsTrue(Visible("Option Frame rate limit"));
                Assert.IsFalse(window.gameObject.activeSelf);
                input.text = "full screen";
                Assert.IsTrue(window.gameObject.activeSelf, "Filtering must reuse the existing control");
                input.text = "  ACCESSIBILITY  motion ";
                Assert.IsTrue(clear.interactable);
                const string motionName = "Option Reduced motion (no shaking, sparks or drifting effects)";
                Assert.IsTrue(Visible(motionName));
                Assert.IsFalse(Visible("Option Window"));
                CollectionAssert.AreEqual(new[] { "DISPLAY" }, Headings());
                var oldSwitch = list.content.Cast<Transform>().First(t => t.name == motionName && t.gameObject.activeSelf);
                oldSwitch.GetComponent<Button>().Select(); // select without changing the preference
                settings.onClick.Invoke(); // same redraw route as preference and background status changes
                yield return null;
                var selected = EventSystem.current.currentSelectedGameObject;
                Assert.IsTrue(selected != null && selected.activeInHierarchy && selected.transform.parent == list.content);
                Assert.AreNotSame(oldSwitch, selected.transform);
                Assert.AreEqual(motionName, selected.name);
                Assert.IsTrue(selected.GetComponent<Button>().IsInteractable());
                // Simulate a refresh that removes the selected action without touching real settings.
                var unavailable = new GameObject("Removed setting", typeof(RectTransform), typeof(Button));
                unavailable.transform.SetParent(list.content, false);
                unavailable.GetComponent<Button>().Select();
                bool activate = input.shouldActivateOnSelect;
                settings.onClick.Invoke();
                yield return null;
                Assert.AreSame(input.gameObject, EventSystem.current.currentSelectedGameObject);
                Assert.IsFalse(input.isFocused, "Fallback selection must not start editing");
                Assert.AreEqual(activate, input.shouldActivateOnSelect);

                settings.Select();
                settings.onClick.Invoke();
                Assert.AreSame(settings.gameObject, EventSystem.current.currentSelectedGameObject, "Do not steal nav focus");
                Assert.AreEqual("  ACCESSIBILITY  motion ", input.text);
                Assert.IsFalse(Visible("Option Window"));
                input.text = "sounds dealing";
                Assert.IsTrue(Visible("Sound draw"));
                Assert.IsFalse(Visible("Sound click"));
                CollectionAssert.AreEqual(new[] { "SOUNDS" }, Headings());

                input.text = "not-a-real-setting";
                Assert.IsTrue(Visible("No matching settings"));
                Assert.IsEmpty(Headings());
                clear.onClick.Invoke();
                Assert.IsFalse(clear.interactable);
                Assert.IsFalse(Visible("No matching settings"));
                Assert.AreEqual(count, list.content.Cast<Transform>().Count(t => t.gameObject.activeSelf));
                Assert.AreEqual(motion, Preferences.ReducedMotion);
                Assert.AreEqual(volume, Preferences.Volume);
            }
            finally
            {
                input.text = "";
                GameObject.Find("Nav Play").GetComponent<Button>().onClick.Invoke();
            }
        }
    }
}
