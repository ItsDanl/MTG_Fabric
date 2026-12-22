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
        public IEnumerator ListEditsPreserveScrollAndNeighbors()
        {
            Assert.AreEqual("1", Environment.GetEnvironmentVariable("MTGFABRIC_QA_CACHE_ONLY_ART"));
            var host = new GameObject("Deck scroll fixture", typeof(RectTransform), typeof(Canvas));
            host.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
            var editor = new DeckEditor(host.transform, () => null, () => {});
            try
            {
                var d = new DeckModel { Name = "Fixture" };
                for (int i = 0; i < 160; ++i) d.Add("Fixture Card " + i.ToString("D3"));
                typeof(DeckEditor).GetField("deck", Flags).SetValue(editor, d);
                typeof(DeckEditor).GetField("listView", Flags).SetValue(editor, true); // not through the button: that saves the choice
                Read<RectTransform>(editor, "root").gameObject.SetActive(true);
                Canvas.ForceUpdateCanvases();
                Call(editor, "Arrange");
                Call(editor, "Redraw");
                yield return null;
                Canvas.ForceUpdateCanvases();
                var sc = Read<ScrollRect>(editor, "rowScroll");
                Assert.Greater(sc.content.rect.height, sc.viewport.rect.height, "Fixture must actually scroll.");
                sc.verticalNormalizedPosition = .37f;
                yield return null;
                float before = sc.content.anchoredPosition.y;
                var edited = d.Main[70];
                var other = d.Main[71];
                GameObject Row(DeckModel.Entry entry) => Read<RectTransform>(Read<IDictionary>(editor, "rows")[entry], "box").gameObject;
                var affected = Row(edited);
                var neighbor = Row(other);
                affected.GetComponent<Hover>().OnPointerEnter(null);
                var plus = Read<Button>(editor, "plusButton");
                plus.onClick.Invoke();
                yield return null;
                Assert.AreEqual(2, edited.Count);
                Assert.AreSame(affected, Row(edited)); Assert.AreSame(neighbor, Row(other));
                Assert.That(sc.content.anchoredPosition.y, Is.EqualTo(before).Within(1));
                Assert.IsTrue(plus.gameObject.activeInHierarchy, "The tools stay for the next click.");
                var minus = Read<Button>(editor, "minusButton");
                minus.onClick.Invoke();
                Assert.AreEqual(1, edited.Count);
                minus.onClick.Invoke();
                yield return null;
                Assert.IsFalse(d.Main.Contains(edited));
                Assert.Greater(sc.content.anchoredPosition.y, 1, "Removing the last copy must not jump to the top.");
            }
            finally { UnityEngine.Object.Destroy(host); }
        }
    }
}
