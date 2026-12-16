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
                var holder = (RectTransform)viewport.Find("Table/Stack Spotlight Holder");
                var spotlight = holder.Find("Stack Spotlight");
                var label = spotlight.Find("Waiting").GetComponent<TextMeshProUGUI>();

                Check(true, "East");
                toggle.onClick.Invoke();
                Check(false, "East");
                if (count == 20)
                {
                    var scroll = rail.GetComponentInChildren<ScrollRect>();
                    scroll.verticalNormalizedPosition = 0.35f;
                    table.Tick();
                    Check(false, "East");
                    Assert.That(scroll.verticalNormalizedPosition, Is.EqualTo(0.35f).Within(0.01f));
                }
                toggle.onClick.Invoke();
                Check(true, "East");

                float tall = label.rectTransform.anchoredPosition.y;
                viewport.sizeDelta = new Vector2(1280, 720);
                table.Tick();
                Check(true, "East");
                if (count == 20) Assert.That(label.rectTransform.anchoredPosition.y, Is.LessThan(tall));
                Assert.That(session.State, Is.SameAs(original), "no intervening Forge snapshot");

                Send(new SelectionMessage { selectableStackIds = { original.stack[1].id } });
                Check(false, "East"); // Legal stack targets force the list, even with Details off.
                Send(new SelectionMessage());
                Check(true, "East");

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

                Send(new LogMessage { entries = { new LogEntry { kind = "LAND", text = "East played a land" } } });
                Assert.That(FindActive("Targets", spotlight), Is.Not.Null);
                table.Tick(); // Same-height reflow after an event toast.
                Check(true, "East");
                var feed = (RectTransform)viewport.Find("Table/Notices/Events");
                Assert.That(feed, Is.Not.Null);
                float pileTop = viewport.rect.height * rail.anchorMin.y + rail.anchoredPosition.y + rail.rect.height;
                Assert.That(feed.anchoredPosition.y, Is.GreaterThan(pileTop + 40), "toast clears the targeted pile and its waiting line");

                yield return null;
                Assert.That(old == null, Is.True, "the deferred child has now been destroyed");
                Check(true, "East");

                Push(3, 2, 500);
                Check(true, "North");
                Push(4, 1, 500); // Count changes, but the top item stays the same.
                Check(true, "West", pileVisible: false);
                Push(2, 0, 500);
                Assert.That(FindActive("Waiting", spotlight), Is.Null);
                Assert.That(label.gameObject.activeSelf, Is.False);
                Assert.That(label.text, Is.Empty, "closure clears the previous seat");
                Push(1, 2, 700); // Refill before Unity has destroyed any retiring children.
                Check(true, "You can respond");
                yield return null;
                Check(true, "You can respond");
                Assert.That(spotlight.Cast<Transform>().Count(child => child.name == "Waiting"), Is.EqualTo(1));
                Assert.That(connection.Status, Is.EqualTo(ConnectionStatus.Idle));

                void Check(bool compact, string priority, bool pileVisible = true)
                {
                    Assert.That(rail.pivot.y, Is.EqualTo(compact ? 0f : 1f));
                    Assert.That(FindActive("Waiting", spotlight), Is.SameAs(label.rectTransform));
                    Assert.That(label.raycastTarget, Is.False);
                    StringAssert.Contains(priority, label.text);
                    // Compare against the actual pile top, independent of spotlight entrance animation.
                    float scale = holder.localScale.y;
                    float lift = compact && pileVisible ? rail.anchoredPosition.y + rail.rect.height - holder.rect.height * scale / 2 : 0;
                    Assert.That(label.rectTransform.anchoredPosition.y, Is.EqualTo(6 + lift / scale).Within(0.01f));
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

        static Transform FindActive(string name, Transform parent) =>
            parent.Cast<Transform>().SingleOrDefault(child => child.name == name && child.gameObject.activeInHierarchy);
    }
}
