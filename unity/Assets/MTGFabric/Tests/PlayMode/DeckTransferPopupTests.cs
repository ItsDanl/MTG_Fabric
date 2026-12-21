using System;
using System.Collections.Generic;
using System.Reflection;
using MTGFabric.UI;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace MTGFabric.Tests
{
    public sealed class DeckTransferPopupTests
    {
        [TestCase("Import", 640f)]
        [TestCase("Export", 280f)]
        [Explicit("Mounted synthetic pointer raycasts only; requires approved disposable Unity QA.")]
        public void InteriorDoesNotDismissAndActionsAndOutsideStillWork(string title, float height)
        {
            var host = new GameObject("Synthetic transfer", typeof(RectTransform), typeof(Canvas),
                typeof(CanvasScaler), typeof(GraphicRaycaster));
            var existingEvents = EventSystem.current;
            GameObject testEvents = existingEvents == null ? new GameObject("Synthetic events", typeof(EventSystem)) : null;
            try
            {
                var scaler = host.GetComponent<CanvasScaler>();
                scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
                scaler.referenceResolution = new Vector2(1920, 1080);
                // Set the fixture's scale synchronously before measuring screen-space raycasts.
                host.GetComponent<Canvas>().scaleFactor = Mathf.Min(Screen.width / 1920f, Screen.height / 1080f);
                var events = existingEvents != null ? existingEvents : testEvents.GetComponent<EventSystem>();
                var build = typeof(DeckEditor).GetMethod("BuildTransferPopup", BindingFlags.Static | BindingFlags.NonPublic);
                Assert.NotNull(build);
                int dismiss = 0, choice = 0, clipboardReads = 0;
                object[] args = { host.transform, title, height, (Action)(() => dismiss++), null, null };
                var overlay = (RectTransform)build.Invoke(null, args);
                var box = (RectTransform)args[4];
                var actions = (RectTransform)args[5];
                TMP_InputField field = null;
                if (title == "Import")
                {
                    field = DeckPasteControl.Build(box, "Synthetic input", out _, () => { clipboardReads++; return ""; });
                    field.text = "1 Original draft card";
                }
                actions.SetAsLastSibling();
                Ui.Size(actions, -1, 52, -1, 0);
                Ui.HRow(actions, 10, 0, TextAnchor.MiddleRight);
                var action = Ui.Button(actions, "Synthetic action", () => choice++);
                Ui.Size(action, 180, 52);
                Canvas.ForceUpdateCanvases();
                LayoutRebuilder.ForceRebuildLayoutImmediate(box);
                Canvas.ForceUpdateCanvases();

                GameObject Click(RectTransform rectangle, Vector2 local)
                {
                    var screen = RectTransformUtility.WorldToScreenPoint(null, rectangle.TransformPoint(local));
                    var data = new PointerEventData(events) { position = screen, button = PointerEventData.InputButton.Left };
                    var hits = new List<RaycastResult>();
                    host.GetComponent<GraphicRaycaster>().Raycast(data, hits);
                    Assert.IsNotEmpty(hits);
                    ExecuteEvents.ExecuteHierarchy(hits[0].gameObject, data, ExecuteEvents.pointerClickHandler);
                    return hits[0].gameObject;
                }

                // Empty panel margin must win the raycast without a dismiss handler in its ancestors.
                var inside = Click(box, new Vector2(box.rect.xMax - 12, 0));
                Assert.AreEqual(box.gameObject, inside);
                Assert.AreEqual(0, dismiss);
                if (field != null)
                {
                    Assert.AreEqual("1 Original draft card", field.text);
                    var header = box.Find("Deck list header");
                    var hint = header.Find("Deck-list keyboard hint").GetComponent<TextMeshProUGUI>();
                    Assert.That(hint.text, Does.Contain("Ctrl+Tab"));
                    Assert.IsFalse(hint.raycastTarget, "The hint must not take focus or consume a click.");
                    Assert.GreaterOrEqual(hint.rectTransform.rect.width, hint.preferredWidth,
                        "Keep the hint fully visible without shrinking the clipboard action.");
                }
                Assert.AreEqual(0, clipboardReads);

                var child = (RectTransform)action.transform;
                Assert.AreEqual(action.gameObject, Click(child, child.rect.center));
                Assert.AreEqual(1, choice);
                Assert.AreEqual(0, dismiss);

                Assert.AreEqual("Dismiss backdrop", Click(overlay, overlay.rect.min + new Vector2(12, 12)).name);
                Assert.AreEqual(1, dismiss);
            }
            finally
            {
                Object.DestroyImmediate(host);
                if (testEvents != null) Object.DestroyImmediate(testEvents);
            }
        }
    }
}
