using System.Collections;
using System.Linq;
using System.Reflection;
using MTGFabric.Engine;
using MTGFabric.Game;
using MTGFabric.Protocol;
using MTGFabric.UI;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace MTGFabric.Tests
{
    public class CommanderSpotlightAnchorTests
    {
        [UnityTest, Timeout(30000)]
        public IEnumerator OnlyCurrentStackEndpointsDraw([Values(3, 4)] int seats)
        {
            // Concealed sources and an idle connection: no engine or artwork is required.
            using var connection = new ForgeConnection();
            var session = new GameSession(connection);
            session.MyPlayerIds.Add(1);
            connection.Incoming.Enqueue(new HelloMessage
            {
                gameType = "Commander", protocolVersion = ProtocolParser.SupportedProtocolVersion
            });
            var canvas = new GameObject("Stack endpoints", typeof(RectTransform), typeof(Canvas));
            canvas.GetComponent<Canvas>().renderMode = RenderMode.WorldSpace;
            var root = (RectTransform)canvas.transform;
            root.sizeDelta = new Vector2(1920, 1080);
            var previousPlay = TableScreen.PlayFromHand;
            var previousCounters = CardWidget.CounterStyles;
            float previousBusy = Anim.BusyUntil;
            TableScreen table = null;
            try
            {
                table = new TableScreen(root, session, () => { }, () => { });
                session.Pace = null;
                var spotlight = root.Find("Table/Stack Spotlight Holder/Stack Spotlight");
                var toggle = root.Find("Table/Stack/Stack details").GetComponent<Button>();
                var layer = root.Find("Table/Arrows/State");
                var resolve = typeof(TableScreen).GetMethod("StackAnchor", BindingFlags.NonPublic | BindingFlags.Instance);
                Assert.That(resolve, Is.Not.Null);

                Push(100, 2);
                var first = Current(100);
                CheckArrow(true);
                Push(200, 2);
                var second = Current(200);
                Assert.That(first.gameObject.activeSelf, Is.False, "retired but not yet destroyed");
                Assert.That(spotlight.Find("Card"), Is.SameAs(first), "reproduce the stale name lookup");
                Assert.That(Anchor(100), Is.Null);
                toggle.onClick.Invoke();
                Assert.That(Anchor(200), Is.SameAs(second));
                CheckArrow(true);
                toggle.onClick.Invoke();
                Assert.That(Anchor(200), Is.SameAs(second));
                CheckArrow(true);

                // Same id, new signature. Details must never substitute the list row for an absent top.
                Push(200, 1);
                var replaced = Current(200);
                Assert.That(replaced, Is.Not.SameAs(second));
                Push(200, 2);
                var holder = Current(200);
                holder.gameObject.SetActive(false);
                toggle.onClick.Invoke();
                Assert.That(Anchor(200), Is.Null);
                CheckArrow(false);
                holder.gameObject.SetActive(true);
                toggle.onClick.Invoke();
                Assert.That(Anchor(200), Is.SameAs(holder));
                CheckArrow(true);

                // The real UI callback invokes AutoYield -> Changed synchronously before marking
                // the spotlight for a later repaint. No data has arrived when Details is toggled.
                CheckYield(250, false);
                CheckYield(260, true);

                Push(0, 0);
                Assert.That(Anchor(260), Is.Null);
                CheckArrow(false);
                Push(300, 8, deepTarget: true);
                var refill = Current(300);
                CheckCompact();
                for (int pass = 0; pass < 2; pass++)
                {
                    toggle.onClick.Invoke();
                    Assert.That(Anchor(300), Is.SameAs(refill));
                    Assert.That(Anchor(307).gameObject.activeInHierarchy, Is.True, "live row or viewport edge");
                    CheckArrow(true);
                    toggle.onClick.Invoke();
                    CheckCompact();
                }
                yield return null;
                Assert.That(first == null && second == null && holder == null, Is.True);
                CheckCompact();
                Assert.That(connection.Status, Is.EqualTo(ConnectionStatus.Idle));

                RectTransform Anchor(int id) => (RectTransform)resolve.Invoke(table, new object[] { id });

                RectTransform Current(int id)
                {
                    var card = spotlight.Cast<Transform>().Single(x => x.name == "Card" && x.gameObject.activeInHierarchy);
                    Assert.That(Anchor(id), Is.SameAs(card), "use the live holder, not a same-name retiring child");
                    return (RectTransform)card;
                }

                void CheckYield(int id, bool turnOff)
                {
                    const string key = "fixture.trigger";
                    Push(id, 2, yieldKey: key);
                    var live = Current(id);
                    var state = session.State;
                    var options = spotlight.Cast<Transform>().Single(x => x.name == "Stack Options" && x.gameObject.activeInHierarchy);
                    options.Find("Yield yield").GetComponent<Button>().onClick.Invoke();
                    if (turnOff) Assert.That(session.AutoYields.ContainsKey(key), Is.False);
                    else Assert.That(session.AutoYields[key], Is.EqualTo("yield"));
                    Assert.That(Current(id), Is.SameAs(live));
                    CheckArrow(true, live);

                    // The holder, not a stale duplicate or the row, owns the source in both views.
                    for (int n = 0; n < 2; n++)
                    {
                        toggle.onClick.Invoke();
                        Assert.That(Current(id), Is.SameAs(live));
                        CheckArrow(true, live);
                    }
                    live.gameObject.SetActive(false);
                    toggle.onClick.Invoke();
                    Assert.That(Anchor(id), Is.Null);
                    CheckArrow(false);
                    live.gameObject.SetActive(true);
                    toggle.onClick.Invoke();
                    Assert.That(Current(id), Is.SameAs(live));
                    CheckArrow(true, live);
                    Assert.That(session.State, Is.SameAs(state), "no answer from the idle transport");
                }

                void CheckArrow(bool visible, RectTransform source = null)
                {
                    // One enabled halo/core pair, or none. Disabled ribbons may be retained for reuse.
                    var arrows = layer.GetComponentsInChildren<ArrowGraphic>().Where(x => x.isActiveAndEnabled).ToArray();
                    Assert.That(arrows.Length, Is.EqualTo(visible ? 2 : 0));
                    Assert.That(arrows.All(x => !x.raycastTarget), Is.True);
                    if (source == null) return;
                    var from = typeof(ArrowGraphic).GetField("from", BindingFlags.NonPublic | BindingFlags.Instance);
                    Assert.That(from, Is.Not.Null);
                    Vector2 expected = layer.InverseTransformPoint(source.TransformPoint(source.rect.center));
                    foreach (var arrow in arrows)
                        Assert.That(((Vector2)from.GetValue(arrow) - expected).sqrMagnitude, Is.LessThan(0.0001f));
                }

                void CheckCompact()
                {
                    Assert.That(Current(300), Is.SameAs(refill));
                    Assert.That(Anchor(307), Is.Null, "a deeper, hidden entry is not a target position");
                    CheckArrow(false);
                }
            }
            finally
            {
                table?.Dispose();
                TableScreen.PlayFromHand = previousPlay;
                CardWidget.CounterStyles = previousCounters;
                Anim.BusyUntil = previousBusy;
                canvas.SetActive(false);
                Object.Destroy(canvas);
            }
            yield return null;

            void Push(int top, int count, bool deepTarget = false, string yieldKey = null)
            {
                var state = new StateMessage { turn = 2, phase = "MAIN1", activePlayerId = 2, priorityPlayerId = 1 };
                for (int seat = 1; seat <= seats; seat++)
                {
                    state.players.Add(new PlayerState { id = seat, name = "Player " + seat, life = 40 });
                    if (seat > 1) state.players[0].opponentIds.Add(seat);
                }
                for (int i = 0; i < count; i++)
                    state.stack.Add(new StackItemState
                    {
                        id = top + i, controllerId = 2, kind = "trigger", text = "Effect " + i,
                        sourceCardId = top + i, source = new CardState { id = top + i, faceDown = true }
                    });
                if (yieldKey != null) state.stack[0].yieldKey = yieldKey;
                if (deepTarget) state.stack[0].targetStackIds.Add(top + count - 1);
                else if (count > 0) state.stack[0].targetPlayerIds.Add(1);
                connection.Incoming.Enqueue(state);
                session.Pump();
                Assert.That(session.State, Is.SameAs(state));
            }
        }
    }
}
