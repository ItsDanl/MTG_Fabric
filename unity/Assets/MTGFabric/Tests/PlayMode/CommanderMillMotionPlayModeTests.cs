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
    public sealed class CommanderMillMotionPlayModeTests
    {
        const BindingFlags InstanceHidden = BindingFlags.Instance | BindingFlags.NonPublic;
        const BindingFlags StaticHidden = BindingFlags.Static | BindingFlags.NonPublic;
        const int MilledSeat = 2;

        [UnityTest, Timeout(12000)]
        [Explicit("Requires separately authorized and verified disposable offline Unity QA isolation before startup; no audible assertion.")]
        public IEnumerator ReducedMotionOnlySuppressesMountedCommanderFlights()
        {
            if (!MatchesIsolatedQaOptIn())
            {
                Assert.Ignore("Requires tokenized Commander mill QA with cache-only art and all trace writers off.");
                yield break;
            }

            var motion = typeof(Preferences).GetField("reducedMotion", StaticHidden);
            object previousMotion = motion.GetValue(null); // preserve null as well as true/false, never call the persistent setter
            var previousVolume = Sfx.Volume;
            var previousCounterStyles = CardWidget.CounterStyles;
            var previousPlayFromHand = TableScreen.PlayFromHand;
            var previousBusy = Anim.BusyUntil;
            var canvas = new GameObject("Commander mill fixture", typeof(RectTransform), typeof(Canvas));
            canvas.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
            using var fixture = new ForgeConnection();
            TableScreen table = null;
            bool disposed = false;
            try
            {
                Sfx.Volume = 0;
                Assert.That(Sfx.Volume, Is.Zero, "this tests decoration only, not audible cues");
                void Motion(bool reduced) => motion.SetValue(null, (bool?)reduced);
                Motion(true);
                AssertNoTransport(fixture);
                typeof(ForgeConnection).GetField("status", InstanceHidden).SetValue(fixture, ConnectionStatus.Connected);
                var session = new GameSession(fixture);
                table = new TableScreen(canvas.transform, session, UnexpectedNavigation, UnexpectedNavigation);
                Canvas.ForceUpdateCanvases();
                var fx = (RectTransform)typeof(TableScreen).GetField("fxLayer", InstanceHidden).GetValue(table);
                var libraries = (Dictionary<int, RectTransform>)typeof(TableScreen)
                    .GetField("libraryAnchors", InstanceHidden).GetValue(table);
                var zones = (Dictionary<(int, string), RectTransform>)typeof(TableScreen)
                    .GetField("zoneAnchors", InstanceHidden).GetValue(table);
                var suppressed = typeof(MillFlight).GetField("visualSuppressed", InstanceHidden);
                void Feed(params ServerMessage[] messages)
                {
                    foreach (var item in messages) fixture.Incoming.Enqueue(item);
                    session.Pump();
                    Assert.That(fixture.Incoming.IsEmpty, Is.True);
                    AssertNoTransport(fixture);
                }

                MillFlight[] Flights() => fx.GetComponentsInChildren<MillFlight>(true).Where(f => f != null).ToArray();
                MillFlight Flight(int id) => Flights().SingleOrDefault(f => f.name == "Mill " + id);
                RectTransform Zone(int library, params int[] graves)
                {
                    var seat = session.FindPlayer(MilledSeat);
                    Assert.AreEqual(library, seat.libraryCount);
                    CollectionAssert.AreEqual(graves, seat.graveyard.Select(c => c.id).ToArray());
                    var line = libraries[MilledSeat].parent.Find("Count").GetComponentInChildren<TMP_Text>();
                    Assert.AreEqual(library.ToString(), line.text);
                    var grave = zones[(MilledSeat, "graveyard")];
                    Assert.That(grave.gameObject.activeInHierarchy, Is.True);
                    Assert.AreEqual(graves[graves.Length - 1], grave.Find("Top").GetComponentInChildren<CardWidget>().CardId);
                    return grave;
                }

                IEnumerator WaitForNoFlights(int inertId = 0)
                {
                    float deadline = Time.realtimeSinceStartup + 3;
                    while (Flights().Length != 0 && Time.realtimeSinceStartup < deadline)
                    {
                        if (inertId > 0) Invisible(Flight(inertId));
                        yield return null;
                    }
                    Assert.That(Flights(), Is.Empty, "decorative transients, not the mounted pile, must clear");
                }

                Feed(new HelloMessage
                {
                    protocolVersion = ProtocolParser.SupportedProtocolVersion, gameType = "Commander", seat = 1, gameId = "synthetic"
                }, new OpenViewMessage { myPlayerIds = new List<int> { 1 } }, Board(12));
                Assert.That(Flights(), Is.Empty);

                Feed(Board(11, 101)); // Reduced Motion already on at spawn.
                var grave = Zone(11, 101);
                Invisible(Flight(101));
                yield return WaitForNoFlights(101);
                Assert.AreSame(grave, Zone(11, 101));

                Motion(false);
                var latest = Board(9, 101, 102, 103);
                Feed(latest); // Actual queue: one starts, the next stays transparent during its stagger.
                var live = Flight(102);
                var delayed = Flight(103);
                Assert.NotNull(live);
                Assert.NotNull(live.transform.Find("Back"), "the flight coroutine entered the visual branch");
                Assert.NotNull(delayed, "the second flight is owned by the table FX layer");
                Invisible(delayed);
                grave = Zone(9, 101, 102, 103);

                Motion(true); // Same rendered frame: a mounted visual and a delayed flight observe the toggle.
                float until = Time.realtimeSinceStartup + 3;
                while (Time.realtimeSinceStartup < until &&
                    (Flight(102) != null || (Flight(103) != null && !(bool)suppressed.GetValue(Flight(103)))))
                {
                    Invisible(Flight(103));
                    yield return null;
                }
                Assert.That(Flight(102), Is.Null, "the in-flight decorative object is retired");
                Invisible(Flight(103));
                Motion(false); // A flight already suppressed must never restart when motion is restored.
                yield return WaitForNoFlights(103);
                Assert.AreSame(grave, Zone(9, 101, 102, 103));
                Feed(latest);
                Assert.That(Flights(), Is.Empty, "redrawing the same authoritative state replays nothing");

                Feed(Board(7, 101, 102, 103, 104, 105));
                Assert.NotNull(Flight(104)?.transform.Find("Back"));
                Assert.NotNull(Flight(105));
                Invisible(Flight(105));
                grave = Zone(7, 101, 102, 103, 104, 105);
                disposed = true;
                table.Dispose();
                yield return WaitForNoFlights(105);
                Assert.AreSame(grave, Zone(7, 101, 102, 103, 104, 105));
            }
            finally
            {
                try
                {
                    if (!disposed) table?.Dispose();
                    canvas.SetActive(false);
                    Object.Destroy(canvas);
                }
                finally
                {
                    motion.SetValue(null, previousMotion);
                    Sfx.Volume = previousVolume;
                    CardWidget.CounterStyles = previousCounterStyles;
                    TableScreen.PlayFromHand = previousPlayFromHand;
                    Anim.BusyUntil = previousBusy;
                }
            }
        }

        static void Invisible(MillFlight flight)
        {
            if (flight == null) return;
            var group = flight.GetComponent<CanvasGroup>();
            Assert.That(group.blocksRaycasts || group.interactable, Is.False);
            Assert.That(group.alpha, Is.Zero);
            Assert.That(flight.transform.childCount, Is.Zero, "no decorative back, card face or FX should mount");
        }

        static StateMessage Board(int library, params int[] graves)
        {
            var state = new StateMessage { turn = 3, phase = "MAIN1", activePlayerId = 1, priorityPlayerId = 1 };
            for (int id = 1; id <= 4; id++) state.players.Add(new PlayerState { id = id, name = "Fixture " + id, life = 40 });
            var player = state.players[MilledSeat - 1];
            player.libraryCount = library;
            foreach (int id in graves)
                player.graveyard.Add(new CardState
                {
                    id = id, ownerId = MilledSeat, controllerId = MilledSeat, faceDown = true
                    // Anonymous fixture graphics deliberately use Resources backs; this is not a rules assertion.
                });
            return state;
        }

        static void AssertNoTransport(ForgeConnection fixture)
        {
            Assert.That(fixture.RawLog, Is.Null);
            foreach (string field in new[] { "client", "reader", "writer", "localStandard" })
                Assert.That(typeof(ForgeConnection).GetField(field, InstanceHidden).GetValue(fixture), Is.Null, field);
        }

        static void UnexpectedNavigation() => Assert.Fail("The mill paint fixture must never navigate.");

        static bool MatchesIsolatedQaOptIn()
        {
            // The product/path check is defense in depth, never permission to start Unity or proof of a disposable profile.
            string token = System.Environment.GetEnvironmentVariable("MTGFABRIC_COMMANDER_MILL_QA");
            if (!System.Guid.TryParseExact(token, "N", out var parsed) || parsed.ToString("N") != token ||
                !Application.isEditor || !Application.isBatchMode || Application.platform != RuntimePlatform.WindowsEditor)
                return false;
            const string company = "MTG Fabric";
            string product = "MTG Fabric Commander Mill QA " + token;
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
            string assets = Path.Combine(local, "Temp", "MTGFabric-CommanderMillQA-" + token, "unity", "Assets");
            string profile = Path.Combine(user, "AppData", "LocalLow", company, product);
            bool Matches(string actual, string expected) => string.Equals(
                actual.Replace('/', Path.DirectorySeparatorChar), expected, System.StringComparison.OrdinalIgnoreCase);
            return Matches(Application.dataPath, assets) && Matches(Application.persistentDataPath, profile);
        }
    }
}
