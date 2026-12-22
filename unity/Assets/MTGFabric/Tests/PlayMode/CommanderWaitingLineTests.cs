using System.Collections;
using System.Linq;
using MTGFabric.Engine;
using MTGFabric.Game;
using MTGFabric.Protocol;
using MTGFabric.UI;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace MTGFabric.Tests
{
    public class CommanderWaitingLineTests
    {
        [UnityTest, Timeout(30000)]
        public IEnumerator WaitingFollowsRailBetweenSnapshots([Values(2, 20)] int count)
        {
            // An idle connection and concealed sources: no server or card artwork is needed.
            using var connection = new ForgeConnection();
            var session = new GameSession(connection);
            session.MyPlayerIds.Add(1);
            connection.Incoming.Enqueue(new HelloMessage
            {
                gameType = "Commander", protocolVersion = ProtocolParser.SupportedProtocolVersion
            });
            var canvas = new GameObject("Commander rail fixture", typeof(RectTransform), typeof(Canvas));
            canvas.GetComponent<Canvas>().renderMode = RenderMode.WorldSpace;
            var viewport = (RectTransform)canvas.transform;
            viewport.sizeDelta = new Vector2(1920, 1080);
            var previousPlay = TableScreen.PlayFromHand;
            var previousCounters = CardWidget.CounterStyles;
            float previousBusy = Anim.BusyUntil;
            TableScreen table = null;
            try
            {
                table = new TableScreen(viewport, session, () => { }, () => { });
                session.Pace = null; // Exercise synchronous redraws without waiting on presentation holds.
                Push(2, count, 100);
                var original = session.State;
                var rail = (RectTransform)viewport.Find("Table/Stack");
                var toggle = rail.Find("Stack details").GetComponent<Button>();
                var scroll = rail.GetComponentInChildren<ScrollRect>();
                var actions = (RectTransform)viewport.Find("Table/Actions");
                var holder = (RectTransform)viewport.Find("Table/Stack Spotlight Holder");
                var spotlight = (RectTransform)holder.Find("Stack Spotlight");
                var label = spotlight.Find("Waiting").GetComponent<TextMeshProUGUI>();
                float inset = BoundsIn(spotlight, label.rectTransform).yMin - spotlight.rect.yMin;
                Assert.That(inset, Is.InRange(0f, 8f));

                Check(true, "East");
                toggle.onClick.Invoke();
                Check(false, "East");
                if (count == 20)
                {
                    scroll.verticalNormalizedPosition = 0.35f;
                    table.Tick();
                    Check(false, "East");
                    Assert.That(scroll.verticalNormalizedPosition, Is.EqualTo(0.35f).Within(0.01f));
                }
                toggle.onClick.Invoke();
                Check(true, "East");

                float tall = rail.rect.height;
                viewport.sizeDelta = new Vector2(1280, 720);
                table.Tick();
                Check(true, "East");
                if (count == 20) Assert.That(rail.rect.height, Is.LessThan(tall), "the list shrinks under the fixed footer");
                Assert.That(session.State, Is.SameAs(original), "no intervening Forge snapshot");

                // In the long stack this choice would otherwise be hidden by the compact row limit.
                Send(new SelectionMessage { selectableStackIds = { original.stack.Last().id } });
                Check(false, "East"); // Legal stack targets force the list, even with Details off.
                Assert.That(FindActive("Find stack target", rail), Is.Not.Null);
                Send(new SelectionMessage());
                Check(true, "East");
                Assert.That(FindActive("Find stack target", rail), Is.Null);

                Push(3, count, 100);
                Check(true, "North");
                Push(4, count, 100);
                Check(true, "West");
                Push(1, count, 100);
                Check(true, "You can respond");

                // Simulate an inactive same-name child left by Unity's deferred Destroy.
                var old = new GameObject("Waiting", typeof(RectTransform), typeof(TextMeshProUGUI));
                old.SetActive(false);
                old.transform.SetParent(spotlight, false);
                old.transform.SetAsFirstSibling();
                old.GetComponent<TextMeshProUGUI>().text = "Old seat";
                Assert.That(spotlight.Find("Waiting"), Is.SameAs(old.transform));

                Push(2, count, 300, playerTarget: true); // Replace top without changing the stack size.
                Check(true, "East");
                toggle.onClick.Invoke();
                Check(false, "East");
                toggle.onClick.Invoke();
                Check(true, "East");

                viewport.sizeDelta = new Vector2(1920, 1080); // the canvas is this size on any 16:9 screen, 720p too
                table.Tick();
                Send(new LogMessage { entries = { new LogEntry { kind = "LAND", text = "East played a land" } } });
                Assert.That(FindActive("Targets", spotlight), Is.Not.Null);
                table.Tick();
                Check(true, "East");
                var feed = (RectTransform)viewport.Find("Table/Notices/News");
                Assert.That(feed, Is.Not.Null);
                StringAssert.Contains("East", feed.GetComponentInChildren<TextMeshProUGUI>().text);
                var backing = feed.GetComponentInChildren<TextMeshProUGUI>().transform.parent.Find("Back")?.GetComponent<Image>();
                Assert.That(backing, Is.Not.Null, "news needs a dark backing over the pale stone");
                Assert.That(backing.color.a, Is.GreaterThan(.85f));
                Assert.That(backing.color.grayscale, Is.LessThan(.2f));
                Assert.That(feed.GetComponent<CanvasGroup>().blocksRaycasts, Is.False);
                Assert.That(BoundsIn(viewport, feed).xMax, Is.LessThanOrEqualTo(BoundsIn(viewport, holder).xMin),
                    "the news lane stays to the left of the decision column");

                yield return null;
                Assert.That(old == null, Is.True, "the deferred child has now been destroyed");
                Check(true, "East");

                Push(3, 2, 500);
                Check(true, "North");
                Push(4, 1, 500); // Count changes, but the top item stays the same.
                Check(true, "West");
                Push(2, 0, 500);
                Assert.That(rail.gameObject.activeInHierarchy, Is.False);
                Assert.That(FindActive("Waiting", spotlight), Is.Null);
                Assert.That(label.gameObject.activeSelf, Is.False);
                Assert.That(label.text, Is.Empty, "closure clears the previous seat");
                Push(1, 2, 700); // Refill before Unity has destroyed any retiring children.
                Check(true, "You can respond");
                yield return null;
                Check(true, "You can respond");
                Assert.That(spotlight.Cast<Transform>().Count(child => child.name == "Waiting"), Is.EqualTo(1));
                Assert.That(connection.Status, Is.EqualTo(ConnectionStatus.Idle));

                void Check(bool compact, string priority)
                {
                    Assert.That(FindActive("Waiting", spotlight), Is.SameAs(label.rectTransform));
                    Assert.That(label.raycastTarget, Is.False);
                    StringAssert.Contains(priority, label.text);
                    label.ForceMeshUpdate();
                    Assert.That(label.textInfo.lineCount, Is.EqualTo(1));
                    Assert.That(label.isTextTruncated || label.isTextOverflowing, Is.False, label.text);
                    Assert.That(label.fontSize, Is.GreaterThanOrEqualTo(12f));

                    // Measure inside the animated section, and use its stationary holder for the column.
                    Rect foot = BoundsIn(spotlight, label.rectTransform);
                    Assert.That(foot.yMin - spotlight.rect.yMin, Is.EqualTo(inset).Within(0.01f));
                    var content = FindActive("Targets", spotlight) ?? FindActive("Rules", spotlight);
                    Assert.That(foot.yMax, Is.LessThanOrEqualTo(BoundsIn(spotlight, (RectTransform)content).yMin),
                        "rules and targets clear the responder");
                    Rect top = BoundsIn(viewport, holder), dock = BoundsIn(viewport, actions);
                    Assert.That(top.yMin, Is.GreaterThanOrEqualTo(dock.yMax));
                    var stack = session.State.stack;
                    Assert.That(rail.gameObject.activeInHierarchy, Is.EqualTo(stack.Count > 1));
                    if (stack.Count == 1) return;

                    Rect list = BoundsIn(viewport, rail);
                    Assert.That(list.yMax, Is.LessThanOrEqualTo(top.yMin), "list clears the responder");
                    Assert.That(list.yMin, Is.GreaterThanOrEqualTo(dock.yMax), "list clears the action buttons");
                    if (session.Selection.selectableStackIds.Count == 0)
                        Assert.That(toggle.GetComponentInChildren<TextMeshProUGUI>().text, Is.EqualTo(compact ? "Details" : "Compact"));
                    var rows = scroll.content.Cast<Transform>().Where(row => row.gameObject.activeInHierarchy);
                    var expected = stack.Skip(1).Take(compact ? 5 : stack.Count);
                    CollectionAssert.AreEqual(expected.Select(item => "Stack " + item.id), rows.Select(row => row.name),
                        "resolution order, without duplicating the top item");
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

            void Send(ServerMessage message)
            {
                connection.Incoming.Enqueue(message);
                session.Pump();
            }

            void Push(int priority, int stackCount, int firstId, bool playerTarget = false)
            {
                var state = new StateMessage
                {
                    turn = 2, phase = "MAIN1", activePlayerId = 2, priorityPlayerId = priority,
                    players =
                    {
                        new PlayerState { id = 1, name = "Local", life = 40, opponentIds = { 2, 3, 4 } },
                        new PlayerState { id = 2, name = "East", life = 40 },
                        new PlayerState { id = 3, name = "North", life = 40 },
                        new PlayerState { id = 4, name = "West", life = 40 }
                    }
                };
                for (int i = 0; i < stackCount; i++)
                    state.stack.Add(new StackItemState
                    {
                        id = firstId + i, controllerId = 2, kind = "trigger", text = "Effect " + i,
                        sourceCardId = firstId + i, source = new CardState { id = firstId + i, faceDown = true }
                    });
                if (playerTarget) state.stack[0].targetPlayerIds.Add(4);
                Send(state);
                Assert.That(session.State, Is.SameAs(state));
            }
        }

        static Rect BoundsIn(RectTransform parent, RectTransform child)
        {
            Vector2 min = parent.InverseTransformPoint(child.TransformPoint(child.rect.min));
            Vector2 max = parent.InverseTransformPoint(child.TransformPoint(child.rect.max));
            return Rect.MinMaxRect(min.x, min.y, max.x, max.y);
        }

        static Transform FindActive(string name, Transform parent) =>
            parent.Cast<Transform>().SingleOrDefault(child => child.name == name && child.gameObject.activeInHierarchy);
    }
}
