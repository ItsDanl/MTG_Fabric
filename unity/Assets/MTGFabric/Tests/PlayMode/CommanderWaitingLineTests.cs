using System.Collections;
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
            TableScreen table = null;
            try
            {
                table = new TableScreen(viewport, session, () => { }, () => { });
                session.Pace = null; // Exercise synchronous redraws without waiting on presentation holds.
                Push(2);
                var original = session.State;
                var rail = (RectTransform)viewport.Find("Table/Stack");
                var toggle = rail.Find("Stack details").GetComponent<Button>();
                var holder = (RectTransform)viewport.Find("Table/Stack Spotlight Holder");
                var spotlight = holder.Find("Stack Spotlight");
                var label = spotlight.Find("Waiting").GetComponent<TextMeshProUGUI>();

                Check(true, "East");
                toggle.onClick.Invoke();
                Check(false, "East");
                toggle.onClick.Invoke();
                Check(true, "East");

                float tall = label.rectTransform.anchoredPosition.y;
                viewport.sizeDelta = new Vector2(1280, 720);
                table.Tick();
                Check(true, "East");
                if (count == 20) Assert.That(label.rectTransform.anchoredPosition.y, Is.LessThan(tall));
                Assert.That(session.State, Is.SameAs(original), "no intervening Forge snapshot");

                Push(3);
                Check(true, "North");
                Push(4);
                Check(true, "West");
                Push(1);
                Check(true, "You can respond");
                Assert.That(connection.Status, Is.EqualTo(ConnectionStatus.Idle));

                void Check(bool compact, string priority)
                {
                    Assert.That(rail.pivot.y, Is.EqualTo(compact ? 0f : 1f));
                    Assert.That(spotlight.Find("Waiting"), Is.SameAs(label.rectTransform));
                    Assert.That(label.raycastTarget, Is.False);
                    StringAssert.Contains(priority, label.text);
                    // Compare against the actual pile top, independent of spotlight entrance animation.
                    float scale = holder.localScale.y;
                    float lift = compact ? rail.anchoredPosition.y + rail.rect.height - holder.rect.height * scale / 2 : 0;
                    Assert.That(label.rectTransform.anchoredPosition.y, Is.EqualTo(6 + lift / scale).Within(0.01f));
                }
            }
            finally
            {
                table?.Dispose();
                TableScreen.PlayFromHand = previousPlay;
                canvas.SetActive(false);
                Object.Destroy(canvas);
            }
            yield return null;

            void Push(int priority)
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
                for (int i = 0; i < count; i++)
                    state.stack.Add(new StackItemState
                    {
                        id = 100 + i, controllerId = 2, kind = "trigger", text = "Effect " + i,
                        sourceCardId = 200 + i, source = new CardState { id = 200 + i, faceDown = true }
                    });
                connection.Incoming.Enqueue(state);
                session.Pump();
                Assert.That(session.State, Is.SameAs(state));
            }
        }
    }
}
