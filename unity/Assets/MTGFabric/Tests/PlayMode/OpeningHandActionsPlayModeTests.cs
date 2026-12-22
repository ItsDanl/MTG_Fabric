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
    public sealed class OpeningHandActionsPlayModeTests
    {
        [UnityTest, Explicit("Disposable Unity profile only; in-memory Forge messages exercise the mounted decision overlay.")]
        public IEnumerator MountedPromptDistinguishesQueuedLiveAndPutBackControls()
        {
            // Only local synthetic incoming messages: no game process, network connection, or readable card art.
            using var connection = new ForgeConnection();
            var session = new GameSession(connection);
            var canvas = new GameObject("Opening hand fixture", typeof(RectTransform), typeof(Canvas));
            canvas.GetComponent<Canvas>().renderMode = RenderMode.WorldSpace;
            var viewport = (RectTransform)canvas.transform;
            viewport.sizeDelta = new Vector2(1280, 720);
            var oldPlay = TableScreen.PlayFromHand;
            var oldCounters = CardWidget.CounterStyles;
            float oldBusy = Anim.BusyUntil;
            float oldVolume = Sfx.Volume;
            TableScreen table = null;
            try
            {
                Sfx.Volume = 0;
                session.MyPlayerIds.Add(1);
                connection.Incoming.Enqueue(new HelloMessage
                {
                    gameType = "Commander", protocolVersion = ProtocolParser.SupportedProtocolVersion
                });
                table = new TableScreen(viewport, session, () => { }, () => { });
                session.Pace = null;
                Push(Board(false));
                var curtain = viewport.Find("Table/Decision");
                Assert.That(curtain, Is.Not.Null);
                var queue = Active(curtain, "Choices");
                var mulligan = Active(queue, "Early Mulligan").GetComponent<Button>();
                var keep = Active(queue, "Early Keep").GetComponent<Button>();
                CheckPair(mulligan, keep);
                Assert.That(Caption(keep), Is.EqualTo("Play this hand"));
                // Direct synthetic click tests the real handler without sending a Forge action.
                keep.onClick.Invoke();
                keep = Active(Active(curtain, "Choices"), "Early Keep").GetComponent<Button>();
                // The second click takes the choice back, so the button says so.
                Assert.That(Caption(keep), Is.EqualTo("Keep queued"));
                Assert.That(keep.transform.Find("Label").GetComponent<TextMeshProUGUI>().text, Is.EqualTo("Undo keep"));
                keep.onClick.Invoke();
                keep = Active(Active(curtain, "Choices"), "Early Keep").GetComponent<Button>();
                Assert.That(Caption(keep), Is.EqualTo("Play this hand"));
                Assert.That(keep.transform.Find("Label").GetComponent<TextMeshProUGUI>().text, Is.EqualTo("Keep hand"));

                Push(Buttons("Keep", true, "Mulligan", true));
                var live = Active(curtain, "Choices");
                CheckPair(Active(live, "Decision Cancel").GetComponent<Button>(),
                    Active(live, "Decision OK").GetComponent<Button>());
                Assert.That(Caption(Active(live, "Decision OK").GetComponent<Button>()), Is.EqualTo("Play this hand"));

                Push(Buttons("Keep", true, "Mulligan", false));
                var keepOnly = Active(curtain, "Choices");
                Assert.That(Active(keepOnly, "Decision Cancel"), Is.Null);
                Assert.That(Active(keepOnly, "Decision OK").GetComponent<Button>().interactable, Is.True);

                Push(Board(true));
                Push(Buttons("OK", true));
                var tuck = Active(Active(curtain, "Choices"), "Decision OK").GetComponent<Button>();
                Assert.That(tuck.transform.Find("Label").GetComponent<TextMeshProUGUI>().text, Is.EqualTo("OK"));
                Assert.That(tuck.transform.Find("Meaning"), Is.Null, "Paid bottoming retains Forge's exact action");
                Assert.That(tuck.interactable, Is.True);

                Push(Board(false));
                Push(Buttons("Play", true, "Draw", true));
                var playDraw = Active(curtain, "Choices");
                Assert.That(Active(playDraw, "Decision Cancel").Find("Label").GetComponent<TextMeshProUGUI>().text, Is.EqualTo("Draw"));
                Assert.That(Active(playDraw, "Decision OK").Find("Meaning"), Is.Null);
                Assert.That(connection.Status, Is.EqualTo(ConnectionStatus.Idle));

                void Push(ServerMessage value)
                {
                    connection.Incoming.Enqueue(value);
                    session.Pump();
                }
            }
            finally
            {
                table?.Dispose();
                TableScreen.PlayFromHand = oldPlay;
                CardWidget.CounterStyles = oldCounters;
                Sfx.Volume = oldVolume;
                Anim.BusyUntil = oldBusy;
                canvas.SetActive(false);
                Object.Destroy(canvas);
            }
            yield return null;
        }

        static StateMessage Board(bool tucking) => new StateMessage
        {
            turn = 0,
            mulligan = tucking,
            mulliganDeciderId = 2,
            players =
            {
                new PlayerState { id = 1, name = "West", life = 40, handCount = 1, hand = { new CardState { id = 11, faceDown = true } } },
                new PlayerState { id = 2, name = "East", life = 40 },
            }
        };

        static ButtonsMessage Buttons(string ok, bool enabled, string cancel = "", bool canCancel = false)
            => new ButtonsMessage
            {
                ok = new ButtonState { label = ok, enabled = enabled },
                cancel = new ButtonState { label = cancel, enabled = canCancel },
            };

        static void CheckPair(Button redraw, Button keep)
        {
            Assert.That(redraw.transform.GetSiblingIndex(), Is.LessThan(keep.transform.GetSiblingIndex()));
            Assert.That(redraw.interactable && keep.interactable, Is.True);
            Assert.That(redraw.transform.Find("Label").GetComponent<TextMeshProUGUI>().text, Is.EqualTo("Mulligan"));
            Assert.That(keep.transform.Find("Label").GetComponent<TextMeshProUGUI>().text, Is.EqualTo("Keep hand"));
            Assert.That(redraw.GetComponent<LayoutElement>().preferredHeight, Is.EqualTo(
                keep.GetComponent<LayoutElement>().preferredHeight));
            Assert.That(redraw.transform.Find("Meaning").GetComponent<TMP_Text>().raycastTarget, Is.False);
            Assert.That(keep.transform.Find("Meaning").GetComponent<TMP_Text>().raycastTarget, Is.False);
        }

        static string Caption(Button button) => button.transform.Find("Meaning").GetComponent<TMP_Text>().text;
        static Transform Active(Transform parent, string child) => parent.Cast<Transform>()
            .LastOrDefault(t => t.name == child && t.gameObject.activeSelf);
    }
}
