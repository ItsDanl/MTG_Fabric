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
    public class BattlefieldResizeLayoutTest
    {
        [UnityTest, Timeout(30000)]
        public IEnumerator ResizingDuringTargetSelectionDoesNotWaitForAnotherForgeUpdate()
        {
            // The world-space fixture uses AspectScaler's logical sizes for 3440x1440 and 1920x1080.
            // No screen resolution changes, sockets, decks or card images.
            using var connection = new ForgeConnection();
            var session = new GameSession(connection);
            const int mine = 101, target = 104;
            session.MyPlayerIds.Add(mine);
            var state = new StateMessage
            {
                turn = 1, phase = "MAIN1", activePlayerId = mine, priorityPlayerId = mine,
                players =
                {
                    new PlayerState { id = mine, name = "Local", life = 40, opponentIds = { 102, 103, target } },
                    new PlayerState { id = 102, name = "Left", life = 40 },
                    new PlayerState { id = 103, name = "Middle", life = 40 },
                    new PlayerState { id = target, name = "Right", life = 40 },
                },
            };
            var prompt = new PromptMessage { playerId = mine, message = "Choose target opponent" };
            var selection = new SelectionMessage { min = 1, max = 1, selectablePlayerIds = { target } };
            var canvas = new GameObject("Resize layout fixture", typeof(RectTransform), typeof(Canvas));
            canvas.GetComponent<Canvas>().renderMode = RenderMode.WorldSpace;
            var viewport = (RectTransform)canvas.transform;
            viewport.sizeDelta = new Vector2(2580, 1080);
            var previousPlay = TableScreen.PlayFromHand;
            var previousIcon = CardWidget.SelectableIcon;
            var previousStyles = CardWidget.CounterStyles;
            TableScreen table = null;
            try
            {
                table = new TableScreen(viewport, session, () => { }, () => { });
                connection.Incoming.Enqueue(state);
                connection.Incoming.Enqueue(prompt);
                connection.Incoming.Enqueue(selection);
                session.Pump();
                table.Tick();
                Canvas.ForceUpdateCanvases();
                var row = viewport.Find("Table/Centre/Battlefield/Opponents");
                var seat = (RectTransform)row.Find("Opponent " + target);
                var board = (RectTransform)seat.Find("Board");
                var banner = viewport.Find("Table/Prompt Banner").GetComponentInChildren<TMP_Text>();
                int question = session.QuestionVersion;
                Assert.That(board.rect.width, Is.LessThan(seat.rect.width), "wide seat reserves side space");
                Assert.That(banner.text, Is.EqualTo(prompt.message));

                // The real app pumps and ticks even while Forge waits for a reply. Let layout settle
                // without supplying a new state or artificially calling any private redraw method.
                viewport.sizeDelta = new Vector2(1920, 1080);
                for (int frame = 0; frame < 3; frame++)
                {
                    yield return null;
                    session.Pump();
                    table.Tick();
                    Canvas.ForceUpdateCanvases();
                }
                Assert.That(session.State, Is.SameAs(state));
                Assert.That(session.QuestionVersion, Is.EqualTo(question));
                Assert.That(session.Selection, Is.SameAs(selection));
                Assert.That(banner.gameObject.activeInHierarchy, Is.True);
                Assert.That(banner.text, Is.EqualTo(prompt.message));
                Assert.That(row.Find("Opponent " + target), Is.SameAs(seat));
                Assert.That(seat.GetSiblingIndex(), Is.EqualTo(2));
                Assert.That(seat.GetComponent<Outline>().effectColor, Is.EqualTo(Theme.Selectable));
                var whileWaiting = board.rect.size;

                // Repeating the same highlights is a reference redraw at this width, not a new decision.
                // A compact seat shares its header and gives the board the whole width immediately.
                connection.Incoming.Enqueue(selection);
                session.Pump();
                Canvas.ForceUpdateCanvases();
                Assert.That(connection.Status, Is.EqualTo(ConnectionStatus.Idle));
                Assert.That(board.rect.width, Is.EqualTo(seat.rect.width).Within(1f), "compact reference layout");
                Assert.That(whileWaiting.x, Is.EqualTo(board.rect.width).Within(1f), "playable width before Forge sends anything");
                Assert.That(whileWaiting.y, Is.EqualTo(board.rect.height).Within(1f), "playable height before Forge sends anything");

                // A different view re-parents the same seats. Back in Focus, the last viewport size
                // matches, but the wider non-Focus geometry must not be used for the compact badge.
                foreach (var mode in new[] { BoardView.Table, BoardView.Windows })
                {
                    var compact = board.rect.size;
                    SwitchView(mode);
                    if (mode == BoardView.Windows)
                        seat.Find("Window Controls/Maximize").GetComponent<Button>().onClick.Invoke();
                    Canvas.ForceUpdateCanvases();
                    Assert.That(seat.parent, Is.Not.SameAs(row), mode + " moved the existing seat");
                    Assert.That(seat.rect.width, Is.GreaterThan(compact.x + 100f), mode + " supplies a wider starting seat");

                    SwitchView(BoardView.Focus);
                    Canvas.ForceUpdateCanvases();
                    Assert.That(seat.parent, Is.SameAs(row));
                    Assert.That(seat.GetSiblingIndex(), Is.EqualTo(2));
                    Assert.That(board.rect.width, Is.EqualTo(compact.x).Within(1f), mode + " returns to compact Focus width");
                    Assert.That(board.rect.height, Is.EqualTo(compact.y).Within(1f), mode + " returns to compact Focus height");
                    Assert.That(session.State, Is.SameAs(state));
                    Assert.That(session.QuestionVersion, Is.EqualTo(question));
                    Assert.That(session.Selection, Is.SameAs(selection));
                    Assert.That(banner.gameObject.activeInHierarchy && banner.text == prompt.message, Is.True);
                    Assert.That(seat.GetComponent<Outline>().effectColor, Is.EqualTo(Theme.Selectable));
                }

                void SwitchView(BoardView mode)
                {
                    viewport.Find("Table/Settings").GetComponent<Button>().onClick.Invoke();
                    viewport.Find("Table/Settings Menu/View " + mode).GetComponent<Button>().onClick.Invoke();
                }
            }
            finally
            {
                table?.Dispose();
                TableScreen.PlayFromHand = previousPlay;
                CardWidget.SelectableIcon = previousIcon;
                CardWidget.CounterStyles = previousStyles;
                canvas.SetActive(false);
                Object.Destroy(canvas);
            }
        }
    }
}
