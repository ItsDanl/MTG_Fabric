using System.Collections;
using System.IO;
using System.Linq;
using MTGFabric.App;
using MTGFabric.Engine;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace MTGFabric.Tests
{
    public class BattlefieldSeatLayoutTests
    {
        [TearDown]
        public void ReturnToMenu()
        {
            FabricApp.Instance?.ShowMenu();
            FabricApp.Instance?.ForgetLeftGame();
        }

        [UnityTest, Timeout(180000)]
        public IEnumerator OpponentsShareTheRowWithoutEmptySlots([Values(2, 3)] int playerCount)
        {
            float deadline = Time.realtimeSinceStartup + 15;
            while (FabricApp.Instance == null || !FabricApp.Instance.IsReady)
            {
                Assert.That(Time.realtimeSinceStartup, Is.LessThan(deadline), "app startup");
                yield return null;
            }

            var app = FabricApp.Instance;
            string root = ForgeServerSettings.FindRoot(Application.dataPath);
            string Deck(string name) => Path.Combine(root, "bridge/test-decks", name + ".txt");
            app.StartGame(GameSetup.Commander(Deck("green-omnath"),
                Enumerable.Repeat(Deck("eldrazi-kozilek"), playerCount - 1).ToArray()));

            deadline = Time.realtimeSinceStartup + 120;
            RectTransform row;
            int[] opponentIds;
            while (true)
            {
                Assert.That(Time.realtimeSinceStartup, Is.LessThan(deadline), "Forge state and opponent row");
                var session = app.Session;
                Assert.That(session?.FatalError, Is.Null);
                row = GameObject.Find("Opponents")?.GetComponent<RectTransform>();
                if (row != null && session?.Me != null && session.State?.players?.Count == playerCount)
                {
                    opponentIds = session.State.players.Where(player => player.id != session.Me.id)
                        .Select(player => player.id).ToArray();
                    if (opponentIds.All(id => row.Find("Opponent " + id) != null)) break;
                }
                yield return null;
            }

            yield return null;
            Canvas.ForceUpdateCanvases();
            var seats = Enumerable.Range(0, row.childCount).Select(row.GetChild)
                .OfType<RectTransform>().Where(seat => seat.gameObject.activeInHierarchy).ToArray();
            CollectionAssert.AreEquivalent(opponentIds.Select(id => "Opponent " + id), seats.Select(seat => seat.name));

            var spans = seats.Select(seat =>
            {
                var corners = new Vector3[4];
                seat.GetWorldCorners(corners);
                return (left: row.InverseTransformPoint(corners[0]).x, right: row.InverseTransformPoint(corners[2]).x);
            }).OrderBy(span => span.left).ToArray();
            Assert.That(row.rect.width, Is.Positive);
            Assert.That(spans[0].left, Is.EqualTo(row.rect.xMin).Within(1f));
            Assert.That(spans[spans.Length - 1].right, Is.EqualTo(row.rect.xMax).Within(1f));
            foreach (var span in spans)
                Assert.That(span.right - span.left, Is.EqualTo(spans[0].right - spans[0].left).Within(1f));
            for (int i = 1; i < spans.Length; i++)
                Assert.That(spans[i].left, Is.GreaterThanOrEqualTo(spans[i - 1].right - 0.01f), "mats may touch, never overlap (allowing float rounding)");
        }
    }
}
