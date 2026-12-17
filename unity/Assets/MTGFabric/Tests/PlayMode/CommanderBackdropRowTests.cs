using System.Collections.Generic;
using System.Reflection;
using MTGFabric.Game;
using MTGFabric.Engine;
using MTGFabric.Protocol;
using MTGFabric.UI;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace MTGFabric.Tests
{
    public sealed class CommanderBackdropRowTests
    {
        // Explicit cases are excluded from ordinary runs. Run by exact test name only
        // after verifying a disposable native profile and capture/trace-disabled process.
        // The real GameSession/TableScreen still read other Unity preferences; the
        // in-memory slot and backdrop cache are not a substitute for profile isolation.
        [Explicit("Requires a separately verified disposable Unity profile with capture and tracing disabled.")]
        [TestCase("astral", "stone")]
        [TestCase("stone", "astral")]
        public void FocusTableBindsSyntheticPersistedDeckMatAndFallsBack(string profileId, string deckId)
        {
            // Refuse an already initialized capture/latency rig rather than trying
            // to turn readonly flags off or depending on process environment for isolation.
            const BindingFlags privateStatic = BindingFlags.Static | BindingFlags.NonPublic;
            if (Latency.GameTime || (bool)typeof(Anim).GetField("capture", privateStatic).GetValue(null) ||
                typeof(Anim).GetField("markers", privateStatic).GetValue(null) != null ||
                !string.IsNullOrEmpty(System.Environment.GetEnvironmentVariable("MTGFABRIC_CAPTURE")) ||
                !string.IsNullOrEmpty(System.Environment.GetEnvironmentVariable("MTGFABRIC_SCREENSHOTS")))
                Assert.Ignore("Capture/latency rig must be off for the synthetic mat fixture.");
            var memory = new Dictionary<string, string>();
            string folder = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "Commander Mat Synthetic Slot");
            string file = System.IO.Path.Combine(folder, "Fixture.txt");
            CommanderDeckBackdrop Slots() => new CommanderDeckBackdrop(folder,
                key => memory.TryGetValue(key, out string value) ? value : null,
                (key, value) => { if (value == null) memory.Remove(key); else memory[key] = value; });
            var profileCache = typeof(Preferences).GetField("backdrop", BindingFlags.Static | BindingFlags.NonPublic);
            var previousBackdrop = profileCache.GetValue(null);
            var previousPlay = TableScreen.PlayFromHand;
            var previousCounters = CardWidget.CounterStyles;
            var previousBusy = Anim.BusyUntil;
            var previousVolume = Sfx.Volume;
            var sections = (Dictionary<string, double>)typeof(Latency).GetField("sections", privateStatic).GetValue(null);
            var previousSections = new Dictionary<string, double>(sections);
            int previousRedraws = Latency.Redraws;
            double previousTotal = Latency.RedrawTotal, previousMax = Latency.RedrawMax;
            using var connection = new ForgeConnection(); // never connected
            var session = new GameSession(connection);
            session.MyPlayerIds.Add(1);
            var canvas = new GameObject("Synthetic Commander mat", typeof(RectTransform), typeof(Canvas));
            canvas.GetComponent<Canvas>().renderMode = RenderMode.WorldSpace;
            var viewport = (RectTransform)canvas.transform;
            viewport.sizeDelta = new Vector2(1920, 1080);
            var arena = GameSetup.Commander(file, new[] { file, file });
            var backdrop = typeof(CommanderTableSurface).GetMethod("Backdrop", BindingFlags.Static | BindingFlags.NonPublic);
            Sprite Bundled(string id) => (Sprite)backdrop.Invoke(null, new object[] { id });
            TableScreen table = null;
            try
            {
                Sfx.Volume = 0;
                profileCache.SetValue(null, new CommanderBackdropChoice(profileId, _ => Assert.Fail("Profile must not be written")));
                Assert.That(Slots().Set(file, deckId == "astral" ? CommanderDeckBackdrop.Mat.Astral : CommanderDeckBackdrop.Mat.Stone), Is.True);
                Slots().BindLocal(session, arena); // reopen a fresh store over the saved local slot
                var profileArt = Bundled(profileId);
                var deckArt = Bundled(deckId);
                Assert.That(profileArt, Is.Not.Null);
                Assert.That(deckArt, Is.Not.Null.And.Not.SameAs(profileArt));

                table = new TableScreen(viewport, session, () => { }, () => { });
                session.Pace = null;
                connection.Incoming.Enqueue(new HelloMessage
                    { gameType = "Commander", protocolVersion = ProtocolParser.SupportedProtocolVersion });
                connection.Incoming.Enqueue(new StateMessage
                {
                    turn = 0, phase = "MAIN1", activePlayerId = 1, priorityPlayerId = 1,
                    players =
                    {
                        new PlayerState { id = 1, name = "Local", life = 40, opponentIds = { 2, 3 } },
                        new PlayerState { id = 2, name = "East", life = 40 },
                        new PlayerState { id = 3, name = "West", life = 40 }
                    }
                });
                session.Pump();
                table.Tick();
                var bound = viewport.Find("Table/Playmat").GetComponent<Image>();
                Assert.That(bound.isActiveAndEnabled, Is.True);
                Assert.That(bound.sprite, Is.SameAs(deckArt));

                // Persisted but unrecognized ID: refuse the override and repaint the same retained art element.
                string key = System.Linq.Enumerable.Single(memory.Keys);
                memory[key] = "unavailable-fixture-id";
                Slots().BindLocal(session, arena);
                table.Tick();
                Assert.That(viewport.Find("Table/Playmat").GetComponent<Image>(), Is.SameAs(bound));
                Assert.That(bound.sprite, Is.SameAs(profileArt));
            }
            finally
            {
                try { table?.Dispose(); }
                finally
                {
                    profileCache.SetValue(null, previousBackdrop);
                    TableScreen.PlayFromHand = previousPlay;
                    CardWidget.CounterStyles = previousCounters;
                    Anim.BusyUntil = previousBusy;
                    Sfx.Volume = previousVolume;
                    sections.Clear();
                    foreach (var item in previousSections) sections.Add(item.Key, item.Value);
                    Latency.Redraws = previousRedraws;
                    Latency.RedrawTotal = previousTotal;
                    Latency.RedrawMax = previousMax;
                    canvas.SetActive(false);
                    Object.Destroy(canvas);
                }
            }
        }

        [Test]
        public void TilesPreviewAndResetTheProfileWithoutChangingTheBoundDeck()
        {
            // Deliberately bind an in-memory store rather than touching a player's preferences.
            var saved = new List<string>();
            var profile = new CommanderBackdropChoice("stone", saved.Add);
            var view = Ui.Rect(null, "Test viewport");
            try
            {
                view.sizeDelta = new Vector2(800, 500);
                var tile = Ui.Panel(view, "Commander tabletop", Color.black);
                tile.rectTransform.sizeDelta = new Vector2(800, 164);
                int callbacks = 0;
                tile.gameObject.AddComponent<CommanderBackdropRow>().Bind(profile, view, () => false, () => callbacks++,
                    CommanderDeckBackdrop.Mat.Stone);
                var scope = tile.transform.Find("Scope").GetComponent<TMP_Text>();
                Assert.That(scope.text, Does.Contain("Deck override: Stone"));
                var stone = tile.transform.Find("Equip Stone").GetComponent<Button>();
                var astral = tile.transform.Find("Equip Astral").GetComponent<Button>();
                var draw = typeof(CommanderTableSurface).GetMethod("Backdrop", BindingFlags.Static | BindingFlags.NonPublic);
                Sprite Selected() => (Sprite)draw.Invoke(null, new object[] { profile.Selected });
                Image Preview(Button b) => b.transform.Find("Preview").GetComponent<Image>();
                Assert.That(Preview(stone).raycastTarget || Preview(astral).raycastTarget, Is.False);
                Assert.That(Preview(stone).sprite, Is.Not.Null);
                Assert.That(Preview(astral).sprite, Is.Not.Null.And.Not.SameAs(Preview(stone).sprite));
                Assert.That(Selected(), Is.SameAs(Preview(stone).sprite));
                Assert.That(saved, Is.Empty);
                astral.onClick.Invoke();
                Assert.That(Selected(), Is.SameAs(Preview(astral).sprite));
                Assert.That(scope.text, Does.Contain("Deck override: Stone"));
                Assert.That(astral.GetComponentInChildren<TMP_Text>().text, Does.Contain("Astral default"));
                Assert.That(stone.GetComponentInChildren<TMP_Text>().text, Does.Contain("Reset to Stone"));
                astral.onClick.Invoke();
                tile.gameObject.SetActive(false);
                stone.onClick.Invoke(); // stale click on a filtered row
                Assert.That(profile.Selected, Is.EqualTo("astral"));
                tile.gameObject.SetActive(true);
                stone.onClick.Invoke();
                Assert.That(Selected(), Is.SameAs(Preview(stone).sprite));
                CollectionAssert.AreEqual(new[] { "astral", "stone" }, saved);
                Assert.That(callbacks, Is.EqualTo(2));
            }
            finally
            {
                view.gameObject.SetActive(false);
                Object.Destroy(view.gameObject);
            }
        }
    }
}
