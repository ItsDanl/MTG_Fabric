using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using MTGFabric.Cards;
using MTGFabric.UI;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace MTGFabric.Tests
{
    // Mount the production editor and press its bound controls, rather than testing a mock ScrollRect.
    // The isolated editor must be started with cache-only art. No saves, preference writes or remote lookups.
    public sealed class DeckScrollInteractionTests
    {
        const BindingFlags Flags = BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance;
        static T Read<T>(object o, string n) => (T)o.GetType().GetField(n, Flags).GetValue(o);
        static void Call(object o, string n, params object[] args) => o.GetType().GetMethod(n, Flags).Invoke(o, args);

        [UnityTest, Explicit("Requires isolated cache-only graphics-capable Unity Editor.")]
        public IEnumerator GridEditsPreserveScrollAndNeighbors() => Exercise("Grid");

        [UnityTest, Explicit("Requires isolated cache-only graphics-capable Unity Editor.")]
        public IEnumerator StackEditsPreserveScrollAndNeighbors() => Exercise("Stacks");

        [UnityTest, Explicit("Requires isolated cache-only graphics-capable Unity Editor.")]
        public IEnumerator ListEditsPreserveScrollAndNeighbors() => Exercise("List");

        static IEnumerator Exercise(string mode)
        {
            Assert.AreEqual("1", Environment.GetEnvironmentVariable("MTGFABRIC_QA_CACHE_ONLY_ART"));
            var host = new GameObject("Deck scroll fixture", typeof(RectTransform), typeof(Canvas));
            host.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
            var editor = new DeckEditor(host.transform, () => null, () => {});
            try
            {
                var d = new DeckModel { Name = "Fixture" };
                for (int i = 0; i < 120; ++i) d.Add("Fixture Card " + i.ToString("D3"));
                typeof(DeckEditor).GetField("deck", Flags).SetValue(editor, d);
                var root = Read<RectTransform>(editor, "root");
                root.gameObject.SetActive(true);
                root.GetComponentsInChildren<Button>(true).Single(b => b.name == "View " + mode).onClick.Invoke();
                Call(editor, "Redraw");
                yield return null;
                Canvas.ForceUpdateCanvases();
                var sc = Read<RectTransform>(editor,mode == "Grid" ? "grid" : mode == "List" ? "list" : "board").GetComponentInParent<ScrollRect>();
                Assert.Greater(sc.content.rect.height, sc.viewport.rect.height, "Fixture must actually scroll.");
                sc.verticalNormalizedPosition = .37f;
                yield return null;
                float before = sc.content.anchoredPosition.y;
                var edited = d.Main[70];
                var other = d.Main[71];
                GameObject Visual(DeckModel.Entry entry)
                {
                    if (mode == "List") return Read<Image>(Read<IDictionary>(editor,"rows")[entry],"bg").gameObject;
                    return Read<CardWidget>(Read<IDictionary>(editor,"slots")[entry],"widget").gameObject;
                }
                var affected = Visual(edited);
                var neighbor = Visual(other);
                var editedFace = affected.GetComponent<CardWidget>()?.Turn;
                var oldFace = neighbor.GetComponent<CardWidget>()?.Turn;
                affected.GetComponent<Hover>().OnPointerEnter(null);
                var plus = Read<Button>(editor, "plusButton");
                var minus = Read<Button>(editor, "minusButton");
                plus.onClick.Invoke();
                yield return null;
                Assert.AreEqual(2,edited.Count);
                Assert.AreSame(affected, Visual(edited)); Assert.AreSame(neighbor, Visual(other));
                Assert.That(sc.content.anchoredPosition.y, Is.EqualTo(before).Within(1));
                Assert.IsTrue(plus.gameObject.activeInHierarchy);
                if (editedFace != null)
                {
                    Assert.AreSame(editedFace, affected.GetComponent<CardWidget>().Turn);
                    Assert.AreEqual("\u00d72", editedFace.Find("Frame/Count").GetComponentInChildren<TextMeshProUGUI>().text);
                }
                // Simulate the selected printing and the notification without touching PlayerPrefs.
                edited.Set = "ZZZ"; edited.Number = "117";
                Call(editor, "RefreshPrinting", edited.Name);
                yield return null;
                Assert.AreSame(affected, Visual(edited)); Assert.AreSame(neighbor, Visual(other));
                if (oldFace != null) Assert.AreSame(oldFace, neighbor.GetComponent<CardWidget>().Turn);
                Assert.That(sc.content.anchoredPosition.y, Is.EqualTo(before).Within(1));
                minus.onClick.Invoke();
                Assert.AreEqual(1,edited.Count);
                minus.onClick.Invoke();
                yield return null;
                Assert.IsFalse(d.Main.Contains(edited));
                Assert.AreSame(neighbor, Visual(other));
                Assert.Greater(sc.content.anchoredPosition.y, 1, "Removing the last copy must not jump to the top.");
            }
            finally { UnityEngine.Object.Destroy(host); }
        }
    }
}