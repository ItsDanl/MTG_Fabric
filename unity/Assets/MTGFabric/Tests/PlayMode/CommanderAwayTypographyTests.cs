using System.Reflection;
using MTGFabric.Protocol;
using MTGFabric.UI;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace MTGFabric.Tests
{
    public sealed class CommanderAwayTypographyTests
    {
        static StateMessage Pod()
        {
            var state = new StateMessage();
            for (int i = 1; i <= 3; ++i) state.players.Add(new PlayerState { id = i });
            return state;
        }

        static PresenceMessage Snapshot(bool mayConcede)
        {
            var snapshot = new PresenceMessage { you = 1, canConcedeAway = mayConcede };
            snapshot.seats.Add(new PresenceSeat { seat = 2, name = new string('W', 24) + " A", awaySeconds = 133 });
            snapshot.seats.Add(new PresenceSeat { seat = 3, name = new string('W', 24) + " B", awaySeconds = 6119 });
            return snapshot;
        }

        static void Render(AwayBanner banner, PresenceMessage snapshot, StateMessage state, bool ended = false, float time = 0)
        {
            var render = typeof(AwayBanner).GetMethod("Render", BindingFlags.Instance | BindingFlags.NonPublic);
            render.Invoke(banner, new object[] { snapshot, new HelloMessage { gameType = "Commander" }, state, ended, time });
        }

        [TestCase(false)]
        [TestCase(true)]
        public void SamePresenceRecomposesOnFirstCommanderBoardAndClearsOnGameEnd(bool finalPacket)
        {
            var root = Ui.Rect(null, "Away banner lifecycle fixture");
            try
            {
                var banner = new AwayBanner(root, null); // Presentation only; no connection or profile.
                var shown = root.Find("Away banner");
                var presence = Snapshot(false);
                Render(banner, presence, null);
                var legacy = shown.Find("Away 2");
                Assert.IsTrue(legacy.gameObject.activeInHierarchy);
                Assert.IsNull(legacy.Find("Commander rejoin info"));

                var state = Pod();
                Render(banner, presence, state);
                Assert.IsFalse(legacy.gameObject.activeSelf);
                // Ui.Clear deactivates the former rows before destroying them at frame end.
                Transform newRow = null;
                foreach (Transform row in shown)
                    if (row.gameObject.activeInHierarchy && row.name == "Away 2") newRow = row.Find("Commander rejoin info");
                Assert.IsNotNull(newRow);
                int unchangedChildren = shown.childCount;
                Render(banner, presence, state, time: 1);
                Assert.IsTrue(newRow.gameObject.activeInHierarchy);
                Assert.AreEqual(unchangedChildren, shown.childCount);

                state.gameOver = !finalPacket;
                Render(banner, presence, state, ended: finalPacket);
                Assert.IsFalse(shown.gameObject.activeSelf);
                int clearedChildren = shown.childCount;
                Render(banner, Snapshot(true), state, ended: finalPacket, time: 2);
                Assert.AreEqual(clearedChildren, shown.childCount);
            }
            finally
            {
                root.gameObject.SetActive(false);
                Object.Destroy(root.gameObject);
            }
        }

        [Test]
        public void MatchingTruncatedNamesKeepEachSeatStatusTimerAndConfirmationDistinct()
        {
            var root = Ui.Rect(null, "Away banner typography fixture");
            try
            {
                root.gameObject.AddComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
                var banner = new AwayBanner(root, null); // No action is sent: we arm each first click only.
                var shown = (RectTransform)root.Find("Away banner");
                Render(banner, Snapshot(true), Pod());
                LayoutRebuilder.ForceRebuildLayoutImmediate(shown);
                Canvas.ForceUpdateCanvases();
                for (int number = 2; number <= 3; ++number)
                {
                    var row = shown.Find("Away " + number);
                    var info = (RectTransform)row.Find("Commander rejoin info");
                    Assert.AreEqual(380, info.GetComponent<LayoutElement>().preferredWidth);
                    Assert.AreEqual(36, info.GetComponent<LayoutElement>().preferredHeight);
                    var name = info.Find("Away player").GetComponent<TextMeshProUGUI>();
                    var seat = info.Find("Away seat").GetComponent<TextMeshProUGUI>();
                    var status = info.Find("Rejoin status").GetComponent<TextMeshProUGUI>();
                    var timer = info.Find("Elapsed time").GetComponent<TextMeshProUGUI>();
                    name.ForceMeshUpdate();
                    Assert.IsTrue(name.isTextTruncated);
                    Assert.IsFalse(name.richText);
                    Full(seat, "Seat " + number);
                    Full(status, "Waiting to rejoin");
                    Full(timer, number == 2 ? "2:13" : "101:59");
                    timer.text = "35791394:07";
                    Full(timer, "35791394:07");
                    Assert.IsFalse(name.raycastTarget || seat.raycastTarget || status.raycastTarget || timer.raycastTarget);

                    var action = row.Find("Concede for " + number).GetComponent<Button>();
                    Assert.AreEqual(170, action.GetComponent<LayoutElement>().preferredWidth);
                    var label = action.GetComponentInChildren<TextMeshProUGUI>();
                    Full(label, "Concede for seat " + number);
                    action.onClick.Invoke();
                    Full(label, "Really concede seat " + number + "?");
                }
            }
            finally
            {
                root.gameObject.SetActive(false);
                Object.Destroy(root.gameObject);
            }
        }

        static void Full(TextMeshProUGUI text, string expected)
        {
            text.ForceMeshUpdate();
            Assert.AreEqual(expected, text.text);
            Assert.AreEqual(expected.Length, text.textInfo.characterCount);
            Assert.IsFalse(text.isTextTruncated);
            Assert.That(text.textBounds.size.x, Is.LessThanOrEqualTo(text.rectTransform.rect.width));
        }
    }
}
