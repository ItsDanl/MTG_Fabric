using System.Collections;
using System.Linq;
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
    public class BattlefieldEliminationLayoutTest
    {
        [UnityTest, Timeout(30000)]
        public IEnumerator EliminatingFirstOpponentDoesNotMoveEitherSeat()
        {
            // An idle connection supplies snapshots to the production session and table, without opening a socket.
            // No deck, cards, app session or preferences are changed. The table uses only its bundled UI assets.
            using var connection = new ForgeConnection();
            var session = new GameSession(connection);
            const int mine = 101, first = 102, survivor = 103;
            session.MyPlayerIds.Add(mine);
            var canvas = new GameObject("Elimination layout fixture", typeof(RectTransform), typeof(Canvas));
            canvas.GetComponent<Canvas>().renderMode = RenderMode.WorldSpace;
            var viewport = (RectTransform)canvas.transform;
            viewport.sizeDelta = new Vector2(1280, 720);
            TableScreen table = null;
            try
            {
                table = new TableScreen(viewport, session, () => { }, () => { });
                Push(Snapshot(false));
                var row = canvas.GetComponentsInChildren<RectTransform>().Single(t => t.name == "Opponents");
                var a = Seat(first);
                var b = Seat(survivor);
                Layout();
                Assert.That(row.childCount, Is.EqualTo(2));
                Assert.That(a.GetSiblingIndex(), Is.Zero);
                Assert.That(b.GetSiblingIndex(), Is.EqualTo(1));
                var aBefore = Span(a, row);
                var bBefore = Span(b, row);
                Assert.That(aBefore.y - aBefore.x, Is.Positive);
                Assert.That(bBefore.y - bBefore.x, Is.Positive);
                Assert.That(aBefore.y, Is.LessThanOrEqualTo(bBefore.x + 1f));
                Assert.That(a.GetComponent<CanvasGroup>().blocksRaycasts, Is.True);

                Push(Snapshot(true));
                Layout();
                Assert.That(row.childCount, Is.EqualTo(2), "the eliminated player still has a seat");
                Assert.That(Seat(first), Is.SameAs(a));
                Assert.That(Seat(survivor), Is.SameAs(b));
                Assert.That(a.GetSiblingIndex(), Is.Zero);
                Assert.That(b.GetSiblingIndex(), Is.EqualTo(1));
                Assert.That(a.gameObject.activeInHierarchy && b.gameObject.activeInHierarchy, Is.True);
                AssertSpan(a, aBefore);
                AssertSpan(b, bBefore);
                var eliminated = a.GetComponent<CanvasGroup>();
                var remaining = b.GetComponent<CanvasGroup>();
                Assert.That(eliminated.alpha, Is.GreaterThan(0f).And.LessThan(remaining.alpha), "still visible, but marked out");
                Assert.That(eliminated.blocksRaycasts, Is.False);
                Assert.That(remaining.blocksRaycasts, Is.True);
                Assert.That(connection.Status, Is.EqualTo(ConnectionStatus.Idle));

                RectTransform Seat(int id)
                {
                    var seat = row.Find("Opponent " + id) as RectTransform;
                    Assert.That(seat, Is.Not.Null, "opponent " + id);
                    return seat;
                }

                void Layout()
                {
                    Canvas.ForceUpdateCanvases();
                    LayoutRebuilder.ForceRebuildLayoutImmediate(row);
                }

                void AssertSpan(RectTransform seat, Vector2 before)
                {
                    var after = Span(seat, row);
                    Assert.That(after.x, Is.EqualTo(before.x).Within(1f), seat.name + " left edge");
                    Assert.That(after.y, Is.EqualTo(before.y).Within(1f), seat.name + " right edge");
                }
            }
            finally
            {
                table?.Dispose();
                canvas.SetActive(false);
                Object.Destroy(canvas);
            }
            yield return null;

            void Push(StateMessage state)
            {
                connection.Incoming.Enqueue(state);
                session.Pump();
                Assert.That(session.State, Is.SameAs(state), "the production session applied the synthetic snapshot");
            }

            // Forge continues to report the original player list, using lost=true to mark the eliminated seat.
            StateMessage Snapshot(bool eliminated) => new StateMessage
            {
                turn = 1,
                phase = "MAIN1",
                activePlayerId = mine,
                players =
                {
                    new PlayerState { id = mine, name = "Local", life = 40, opponentIds = { first, survivor } },
                    new PlayerState { id = first, name = "First opponent", life = 40, lost = eliminated },
                    new PlayerState { id = survivor, name = "Remaining opponent", life = 40 },
                },
            };
        }

        static Vector2 Span(RectTransform seat, RectTransform row)
        {
            var corners = new Vector3[4];
            seat.GetWorldCorners(corners);
            return new Vector2(row.InverseTransformPoint(corners[0]).x, row.InverseTransformPoint(corners[2]).x);
        }
    }
}
