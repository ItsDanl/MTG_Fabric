using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using MTGFabric.App;
using MTGFabric.Cards;
using MTGFabric.Engine;
using MTGFabric.Game;
using MTGFabric.Protocol;
using MTGFabric.UI;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.TestTools;

namespace MTGFabric.Tests
{
    public sealed class CommanderLifeBadgePlayModeTests
    {
        const BindingFlags InstanceHidden = BindingFlags.Instance | BindingFlags.NonPublic;
        const BindingFlags StaticHidden = BindingFlags.Static | BindingFlags.NonPublic;
        const int WatchedSeat = 2;

        [UnityTest, Timeout(12000)]
        [Explicit("Authorize and verify a fresh disposable, silent, offline Unity editor profile before launch; synthetic packets only.")]
        public IEnumerator MountedCommanderBadgesUseRawLifeAcrossViewsHoldsAndRejoin()
        {
            if (!IsDisposableQaOptIn())
            {
                Assert.Ignore("Requires independently verified disposable Commander life QA isolation, cache-only art and no writers.");
                yield break;
            }

            // GameSession reads ordinary settings in its initializer. Only reach it in the explicit QA context above.
            var canvas = new GameObject("Commander life badge fixture", typeof(RectTransform), typeof(Canvas));
            canvas.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
            var oldVolume = Sfx.Volume;
            var oldCounterStyles = CardWidget.CounterStyles;
            var oldPlayFromHand = TableScreen.PlayFromHand;
            var oldBusy = Anim.BusyUntil;
            ForgeConnection first = null, rejoin = null;
            TableScreen table = null;
            try
            {
                Sfx.Volume = 0;
                Assert.That(Sfx.Volume, Is.Zero);
                first = new ForgeConnection();
                var session = new GameSession(first);
                table = new TableScreen(canvas.transform, session, UnexpectedNavigation, UnexpectedNavigation);
                Canvas.ForceUpdateCanvases();
                var lifeLabels = (Dictionary<int, TextMeshProUGUI>)typeof(TableScreen)
                    .GetField("lifeLabels", InstanceHidden).GetValue(table);
                var paint = typeof(TableScreen).GetField("commanderLifePaint", InstanceHidden).GetValue(table);
                var hasCue = paint.GetType().GetMethod("HasCue", InstanceHidden);
                var setView = typeof(TableScreen).GetMethod("SetView", InstanceHidden);

                TextMeshProUGUI Badge(int expected)
                {
                    Canvas.ForceUpdateCanvases();
                    var label = lifeLabels[WatchedSeat];
                    Assert.That(label.isActiveAndEnabled, Is.True, "the real portrait is mounted in this view");
                    Assert.That(label.transform.parent.name, Is.EqualTo("Life " + WatchedSeat));
                    Assert.That(label.text, Is.EqualTo(expected.ToString()));
                    label.ForceMeshUpdate();
                    Assert.That(label.textInfo.characterCount, Is.EqualTo(label.text.Length));
                    return label;
                }

                bool PendingLifeCue() => (bool)hasCue.Invoke(paint, new object[] { WatchedSeat });
                void Feed(ForgeConnection link, params ServerMessage[] messages)
                {
                    foreach (var item in messages) link.Incoming.Enqueue(item);
                    session.Pump();
                    Assert.That(link.Incoming.IsEmpty, Is.True, "these no-combat, unchanged-turn snapshots should apply");
                    AssertNoTransport(link);
                }

                // Only mark the blank fixture connection connected; never start a writer, reader or socket.
                StampConnected(first);
                Feed(first, Opening(), OwnView(), Board(40, card: 101));
                Assert.That(LiveSeatView(session), Is.True);
                var initial = Badge(40);
                foreach (var view in new[] { BoardView.Table, BoardView.Windows, BoardView.Focus })
                {
                    setView.Invoke(table, new object[] { view });
                    Assert.That(Badge(40), Is.SameAs(initial), "view layout reuses the unchanged badge");
                }

                Feed(first, Board(37)); // first face-down permanent left: the real effect queues for 0.5 s
                Badge(37);
                Assert.That(PendingLifeCue(), Is.True, "only feedback should be held");
                var cached = Badge(37);
                Feed(first, Board(37));
                Assert.That(Badge(37), Is.SameAs(cached), "same raw total reuses the current badge");
                Assert.That(PendingLifeCue(), Is.True);

                Feed(first, Board(39, card: 102));
                var next = Badge(39);
                Assert.That(next, Is.Not.SameAs(cached), "a changed raw total invalidates the old badge");
                Assert.That(PendingLifeCue(), Is.False, "new raw total prunes the held 37 cue");

                Feed(first, Board(38)); // a second real hold demonstrates reconnect cancellation independently
                Badge(38);
                Assert.That(PendingLifeCue(), Is.True);
                rejoin = new ForgeConnection();
                AssertNoTransport(rejoin);
                session.Reconnect(rejoin); // disposes the never-started fixture connection, not a real client
                table.Tick();
                Assert.That(LiveSeatView(session), Is.False);
                Badge(38);
                Assert.That(PendingLifeCue(), Is.False);

                StampConnected(rejoin);
                Feed(rejoin, Opening(), OwnView()); // still the retained board
                Assert.That(LiveSeatView(session), Is.False);
                Badge(38);

                Feed(rejoin, Board(39));
                Assert.That(LiveSeatView(session), Is.True);
                Badge(39);
                Assert.That(PendingLifeCue(), Is.False, "the first fresh board seeds the display quietly");

                Feed(rejoin, Board(0, lost: true));
                var retained = Badge(0);
                Assert.That(retained.GetComponentsInParent<CanvasGroup>().Any(g => !g.blocksRaycasts && g.alpha == .35f),
                    Is.True, "the eliminated seat stays mounted and dimmed rather than becoming an input target");
                Assert.That(PendingLifeCue(), Is.False);

                // Confirm the real scheduler had time to execute both revoked callbacks, without faking time.
                bool passedOldCues = false;
                MainThread.After(.60f, () => passedOldCues = true);
                float deadline = Time.realtimeSinceStartup + 4f;
                while (!passedOldCues && Time.realtimeSinceStartup < deadline) yield return null;
                Assert.That(passedOldCues, Is.True, "MainThread delayed callbacks never advanced");
                Assert.That(Badge(0), Is.SameAs(retained));
                Assert.That(PendingLifeCue(), Is.False);
                Assert.That(canvas.GetComponentsInChildren<RectTransform>().Any(rect =>
                    rect.name == "Commander life effects" || rect.name == "Life Flash"), Is.False, "no old cue repaints the lost seat");
            }
            finally
            {
                try
                {
                    table?.Dispose();
                    first?.Dispose();
                    rejoin?.Dispose();
                    canvas.SetActive(false);
                    Object.Destroy(canvas);
                }
                finally
                {
                    Sfx.Volume = oldVolume;
                    CardWidget.CounterStyles = oldCounterStyles;
                    TableScreen.PlayFromHand = oldPlayFromHand;
                    Anim.BusyUntil = oldBusy;
                }
            }
        }

        static HelloMessage Opening() => new HelloMessage
        {
            gameType = "Commander", protocolVersion = ProtocolParser.SupportedProtocolVersion, seat = 1, gameId = "synthetic"
        };

        static OpenViewMessage OwnView() => new OpenViewMessage { myPlayerIds = new List<int> { 1 } };

        static StateMessage Board(int life, int card = 0, bool lost = false)
        {
            var board = new StateMessage { turn = 3, phase = "MAIN1", activePlayerId = 1, priorityPlayerId = 1 };
            for (int id = 1; id <= 4; id++)
                board.players.Add(new PlayerState
                {
                    id = id, name = "Fixture seat " + id, life = id == WatchedSeat ? life : 40, lost = id == WatchedSeat && lost
                });
            if (card > 0) board.players[WatchedSeat - 1].battlefield.Add(new CardState
            {
                id = card, ownerId = WatchedSeat, controllerId = WatchedSeat, faceDown = true,
                typeLine = "Creature", power = 2, toughness = 2
            });
            return board;
        }

        static bool LiveSeatView(GameSession session) => (bool)typeof(GameSession)
            .GetProperty("HasLivePublicSeatView", InstanceHidden).GetValue(session);

        static void StampConnected(ForgeConnection fixture)
        {
            AssertNoTransport(fixture);
            typeof(ForgeConnection).GetField("status", InstanceHidden).SetValue(fixture, ConnectionStatus.Connected);
        }

        static void AssertNoTransport(ForgeConnection fixture)
        {
            Assert.That(fixture.RawLog, Is.Null);
            foreach (string field in new[] { "client", "reader", "writer", "localStandard" })
                Assert.That(typeof(ForgeConnection).GetField(field, InstanceHidden).GetValue(fixture), Is.Null, field);
        }

        static void UnexpectedNavigation() => Assert.Fail("A paint fixture must not invoke game navigation.");

        static bool IsDisposableQaOptIn()
        {
            // Defense in depth, not authorization to launch or proof of isolation.
            string token = System.Environment.GetEnvironmentVariable("MTGFABRIC_COMMANDER_LIFE_QA");
            if (!System.Guid.TryParseExact(token, "N", out var parsed) || parsed.ToString("N") != token ||
                !Application.isEditor || !Application.isBatchMode || Application.platform != RuntimePlatform.WindowsEditor)
                return false;
            const string company = "MTG Fabric";
            string product = "MTG Fabric Commander Life QA " + token;
            if (Application.companyName != company || Application.productName != product ||
                FabricApp.Instance?.Session != null || FabricApp.Instance?.Server != null ||
                System.Environment.GetEnvironmentVariable(CardImagesFetchPolicy.EditorCacheOnlyVariable) != "1" ||
                Latency.GameTime || !string.IsNullOrEmpty(System.Environment.GetEnvironmentVariable("MTGFABRIC_CAPTURE")) ||
                (bool)typeof(Anim).GetField("capture", StaticHidden).GetValue(null) ||
                typeof(Anim).GetField("markers", StaticHidden).GetValue(null) != null)
                return false;

            string user = System.Environment.GetFolderPath(System.Environment.SpecialFolder.UserProfile);
            string local = System.Environment.GetFolderPath(System.Environment.SpecialFolder.LocalApplicationData);
            if (string.IsNullOrEmpty(user) || string.IsNullOrEmpty(local)) return false;
            string assets = Path.Combine(local, "Temp", "MTGFabric-CommanderLifeQA-" + token, "unity", "Assets");
            string profile = Path.Combine(user, "AppData", "LocalLow", company, product);
            bool Matches(string actual, string expected) => string.Equals(
                actual.Replace('/', Path.DirectorySeparatorChar), expected, System.StringComparison.OrdinalIgnoreCase);
            return Matches(Application.dataPath, assets) && Matches(Application.persistentDataPath, profile);
        }
    }
}
