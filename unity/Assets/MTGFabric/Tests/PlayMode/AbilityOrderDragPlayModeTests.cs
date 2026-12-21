using System;
using System.Collections.Concurrent;
using System.Linq;
using System.Reflection;
using MTGFabric.Engine;
using MTGFabric.Game;
using MTGFabric.Protocol;
using MTGFabric.UI;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace MTGFabric.Tests
{
    public sealed class AbilityOrderDragPlayModeTests
    {
        const BindingFlags HiddenInstance = BindingFlags.Instance | BindingFlags.NonPublic;

        // Mount the production popup, dispatch its actual grip handlers, and inspect the real writer
        // queue. There is no input module, socket, Forge process, saved profile or real card lookup.
        [TestCase(false)]
        [TestCase(true)]
        [Explicit("Requires a separately approved disposable Unity host, synthetic popup and in-memory transport only.")]
        public void DropsStayLocalAndKeepForgeIndicesUntilExplicitDone(bool remember)
        {
            var canvas = new GameObject("Synthetic ability-order canvas", typeof(RectTransform), typeof(Canvas), typeof(GraphicRaycaster));
            EventSystem events = EventSystem.current;
            var ownedEvents = events == null ? new GameObject("Synthetic ability-order events", typeof(EventSystem)) : null;
            if (ownedEvents != null) events = ownedEvents.GetComponent<EventSystem>();
            var prior = events.currentSelectedGameObject;
            float volume = Sfx.Volume;
            try
            {
                Sfx.Volume = 0; // In memory only: Refresh must not initialize or scan custom sound folders.
                events.SetSelectedGameObject(null);
                canvas.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
                var host = Ui.Rect(canvas.transform, "Synthetic ability-order host");
                host.anchorMin = host.anchorMax = host.pivot = Vector2.one * .5f;
                host.sizeDelta = new Vector2(900, 720);

                using var connection = new ForgeConnection();
                typeof(ForgeConnection).GetField("status", HiddenInstance).SetValue(connection, ConnectionStatus.Connected);
                var outgoing = (BlockingCollection<string>)typeof(ForgeConnection).GetField("outgoing", HiddenInstance).GetValue(connection);
                var session = (GameSession)Activator.CreateInstance(typeof(GameSession), HiddenInstance, null,
                    new object[] { connection, new GameSession.YieldOptions(), false, false }, null);
                var request = new RequestMessage { kind = "order", requestId = 42, canRemember = true, options =
                {
                    new RequestOption { index = 4, kind = "ability", cardId = 52, label = "Gain 1 life." },
                    new RequestOption { index = 17, kind = "ability", cardId = 52, label = "Gain 1 life." },
                    new RequestOption { index = 32, kind = "ability", label = "Draw a card." }
                } };
                var pending = typeof(GameSession).GetProperty("PendingRequest").GetSetMethod(true);
                void SetRequest(RequestMessage value) => pending.Invoke(session, new object[] { value });
                SetRequest(request);

                bool top = true;
                var dialog = new RequestDialog(host, session, _ => { }, requestOnTop: () => top);
                dialog.Refresh();
                dialog.Root.GetComponent<AppearOnEnable>().enabled = false;
                dialog.Root.localScale = Vector3.one;
                var col = dialog.Root.Find("Column");
                var view = col.Find("Order").GetComponent<ScrollRect>();
                var group = dialog.Root.GetComponent<CanvasGroup>();
                Canvas.ForceUpdateCanvases();
                LayoutRebuilder.ForceRebuildLayoutImmediate(view.content);
                Canvas.ForceUpdateCanvases();
                view.verticalNormalizedPosition = 1;
                var original = Rows(view);
                Assert.AreEqual(3, original.Length);
                var first = original[0];
                var second = original[1];
                var third = original[2];
                var grip = second.Find("Drag ability").gameObject;
                Vector2 from = GripPoint((RectTransform)grip.transform, 0);
                Vector2 to = GripPoint((RectTransform)first.Find("Drag ability"), .22f);
                Assert.IsTrue(RectTransformUtility.RectangleContainsScreenPoint(view.viewport, from));
                Assert.IsTrue(RectTransformUtility.RectangleContainsScreenPoint(view.viewport, to));

                PointerEventData Begin()
                {
                    var e = new PointerEventData(events) { pointerId = -1, button = PointerEventData.InputButton.Left,
                        position = from, pressPosition = from, pointerCurrentRaycast = new RaycastResult { gameObject = grip } };
                    Assert.IsTrue(ExecuteEvents.Execute(grip, e, ExecuteEvents.initializePotentialDrag));
                    Assert.IsTrue(e.useDragThreshold);
                    Assert.IsTrue(ExecuteEvents.Execute(grip, e, ExecuteEvents.beginDragHandler));
                    return e;
                }

                void Move(PointerEventData e, Vector2 point, GameObject hit)
                {
                    e.position = point;
                    e.pointerCurrentRaycast = new RaycastResult { gameObject = hit };
                    Assert.IsTrue(ExecuteEvents.Execute(grip, e, ExecuteEvents.dragHandler));
                }

                void End(PointerEventData e) => Assert.IsTrue(ExecuteEvents.Execute(grip, e, ExecuteEvents.endDragHandler));
                void Unchanged()
                {
                    Assert.That(Rows(view), Is.EqualTo(original));
                    Assert.AreEqual(0, outgoing.Count);
                }

                // A modal intercept even at an in-bounds coordinate must not drop on the obscured list.
                var drag = Begin();
                Move(drag, to, host.gameObject);
                End(drag);
                Unchanged();

                drag = Begin();
                Move(drag, to, first.gameObject);
                top = false;
                End(drag);
                top = true;
                Unchanged();

                drag = Begin();
                Move(drag, to, first.gameObject);
                group.alpha = 0;
                End(drag);
                group.alpha = 1;
                Unchanged();

                drag = Begin();
                Move(drag, to, first.gameObject);
                SetRequest(new RequestMessage { kind = "order", requestId = request.requestId });
                End(drag);
                Assert.IsTrue(dialog.Root.gameObject.activeSelf);
                col.Find("Footer/Button Done").GetComponent<Button>().onClick.Invoke();
                Assert.AreEqual(0, outgoing.Count, "The same request number cannot reuse an old popup.");
                SetRequest(request);
                Unchanged();

                drag = Begin();
                Move(drag, to, first.gameObject);
                Unchanged(); // Insertion preview has not edited the draft or sent a reply.
                End(drag);
                Assert.That(Rows(view), Is.EqualTo(new[] { second, first, third }));
                Assert.AreEqual(0, outgoing.Count);

                // The keyboard's Up control must operate on current positions, not the original row binding.
                var up = third.Find("Button Up").GetComponent<Button>();
                Assert.IsTrue(up.interactable);
                events.SetSelectedGameObject(up.gameObject);
                Assert.IsTrue(ExecuteEvents.Execute(up.gameObject, new BaseEventData(events), ExecuteEvents.submitHandler));
                Assert.AreEqual(0, outgoing.Count);

                // Invoke only the explicit footer action; inspect the actual queued JSON, never send it.
                var footer = col.Find("Footer");
                Assert.NotNull(footer);
                var done = footer.Find(remember ? "Button Done and remember" : "Button Done").GetComponent<Button>();
                Assert.IsTrue(done.interactable);
                done.onClick.Invoke();
                Assert.IsTrue(outgoing.TryTake(out var json));
                Assert.AreEqual(0, outgoing.Count);
                var reply = JObject.Parse(json);
                Assert.AreEqual("reply", reply.Value<string>("type"));
                Assert.AreEqual(request.requestId, reply.Value<int>("requestId"));
                Assert.That(reply["indices"].Values<int>(), Is.EqualTo(new[] { 17, 32, 4 }));
                if (remember) Assert.AreEqual(true, reply.Value<bool>("remember"));
                else Assert.IsNull(reply["remember"]);
                Assert.IsNull(session.PendingRequest);
            }
            finally
            {
                Sfx.Volume = volume;
                if (events != null) events.SetSelectedGameObject(prior);
                UnityEngine.Object.DestroyImmediate(canvas);
                if (ownedEvents != null) UnityEngine.Object.DestroyImmediate(ownedEvents);
            }
        }

        static Transform[] Rows(ScrollRect scroll) => scroll.content.Cast<Transform>()
            .Where(t => t.name == "Row" && t.gameObject.activeSelf).ToArray();

        static Vector2 GripPoint(RectTransform grip, float verticalFraction) =>
            RectTransformUtility.WorldToScreenPoint(null,
                grip.TransformPoint(grip.rect.center + Vector2.up * (grip.rect.height * verticalFraction)));
    }
}