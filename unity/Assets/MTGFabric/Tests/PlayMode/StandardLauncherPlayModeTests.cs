using System;
using System.Collections;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using MTGFabric.App;
using MTGFabric.Cards;
using MTGFabric.Engine;
using MTGFabric.Game;
using MTGFabric.Protocol;
using MTGFabric.UI;
using Newtonsoft.Json;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace MTGFabric.Tests
{
    /// <summary>Opt-in acceptance of the private Standard mode, never a live-profile or default PlayMode test.</summary>
    public class StandardLauncherPlayModeTests
    {
        const string OptIn = "MTGFABRIC_STANDARD_LAUNCH_QA";
        const string Company = "MTG Fabric";
        const string ProductPrefix = "MTG Fabric Standard Launcher QA ";
        const string RootPrefix = "MTGFabric-StandardLauncherQA-";

        // These exact demo lists were accepted by the pinned Java proof (bridge/test/local_standard_child_probe.py).
        const string Human = "Deck\n44 Mountain\n4 Clockwork Percussionist (DSK) 130\n"
            + "4 Fanatical Firebrand (FDN) 195\n4 Goblin Tomb Raider\n4 Burst Lightning (FDN) 192\n";
        const string Opponent = "Deck\n60 Plains\n\nSideboard:\n1 Plains\n";

        [UnityTest, Explicit("Requires a separately authorized private Standard launcher QA sandbox"), Timeout(200000)]
        public IEnumerator PlaysOneStandardLandThenLeavesWithoutTouchingOrdinaryRejoin()
        {
            var root = ValidateQa(out string profile);
            yield return Until(() => FabricApp.Instance?.IsReady == true, 20, "idle app boot");
            var app = FabricApp.Instance;
            Assert.That(app.Session, Is.Null);
            Assert.That(Field<ForgeConnection>(app, "connection"), Is.Null);

            // Boot is finished; no actual saved seat is read or replaced. The sentinel has no owned engine
            // and isn't the child's endpoint. This test never clicks a rejoin action.
            string ticketPath = Path.Combine(profile, "rejoin.json");
            Assert.That(File.Exists(ticketPath) || File.Exists(ticketPath + ".tmp"), Is.False, "QA profile must have no ticket");
            var sentinel = new RejoinTicket
            {
                Host = "127.0.0.1", Port = 1, Seat = 1, GameType = "Commander", LocalEngine = false,
                GameId = "qa-ordinary-game", Token = "synthetic-ordinary-ticket", SavedAtUtc = DateTime.UtcNow,
            };
            byte[] expected = Encoding.UTF8.GetBytes(JsonConvert.SerializeObject(sentinel, Formatting.Indented));
            var fixture = Path.Combine(root, "temp", "launcher-fixtures-" + Guid.NewGuid().ToString("N"));
            Assert.That(Directory.Exists(fixture) || File.Exists(fixture), Is.False);
            string human = Path.Combine(fixture, "demo-human.txt"), ai = Path.Combine(fixture, "demo-ai.txt");

            ForgeConnection connection = null;
            Process process = null;
            bool wroteTicket = false;
            try
            {
                Directory.CreateDirectory(fixture);
                SafeDirectory(fixture, fixture);
                WriteNew(human, Encoding.UTF8.GetBytes(Human));
                WriteNew(ai, Encoding.UTF8.GetBytes(Opponent));
                WriteNew(ticketPath, expected);
                wroteTicket = true;

                MethodInfo start = typeof(FabricApp).GetMethod("StartLocalStandard",
                    BindingFlags.Instance | BindingFlags.NonPublic, null, new[] { typeof(string), typeof(string) }, null);
                Assert.That(start, Is.Not.Null, "internal launcher is the feature under test");
                Assert.That(start.Invoke(app, new object[] { human, ai }), Is.EqualTo(true), "idle app accepted both fixture lists");
                connection = Field<ForgeConnection>(app, "connection");
                Assert.That(connection, Is.Not.Null);
                var child = Field<object>(connection, "localStandard");
                Assert.That(child, Is.Not.Null, "the private child path, not ordinary Connect/Commander");
                yield return Until(() =>
                {
                    Assert.That(connection.Status, Is.Not.EqualTo(ConnectionStatus.Closed), "child closed before the matching hello");
                    return app.Session?.Hello != null && app.Session.State != null && app.Session.Me != null;
                }, 125, "authenticated Standard hello and visible board");

                var session = app.Session;
                Assert.That(connection.Status, Is.EqualTo(ConnectionStatus.Connected));
                Assert.That(connection.ConnectedHost, Is.EqualTo("127.0.0.1"));
                var hello = session.Hello;
                Assert.That(hello.protocolVersion, Is.EqualTo(ProtocolParser.SupportedProtocolVersion));
                Assert.That(hello.gameType, Is.EqualTo("Standard"));
                Assert.That(hello.seat, Is.EqualTo(1));
                Assert.That(hello.enginePid, Is.Zero);
                Assert.That(hello.token, Is.Null);
                Assert.That(hello.gameId, Is.Null);
                Assert.That(session.Lobby, Is.Null);
                Assert.That(session.Presence, Is.Null);
                Assert.That(session.MyPlayerIds.Count, Is.EqualTo(1));
                Assert.That(session.State.players.Count, Is.EqualTo(2));
                Assert.That(session.State.players.All(p => p.life == 20 && p.commanderIds.Count == 0 && p.command.Count == 0), Is.True);
                Assert.That(session.Opponents.Single().hand, Is.Empty, "ordinary hidden-zone boundary also applies offline");
                AssertTicket(ticketPath, expected);

                // Capture only the launcher-owned process, not a PID from the unrelated ticket.
                var started = Field<Process>(child, "process");
                Assert.That(started, Is.Not.Null);
                process = Process.GetProcessById(started.Id);
                _ = process.Handle; // keep a handle to this exact child across shutdown
                Assert.That(process.StartTime, Is.EqualTo(started.StartTime));
                var reader = Field<Thread>(connection, "reader");
                var writer = Field<Thread>(connection, "writer");
                Assert.That(reader?.IsAlive == true && writer?.IsAlive == true, Is.True);

                int landId = -1;
                yield return PlayMountain(session, id => landId = id);
                Assert.That(landId, Is.GreaterThanOrEqualTo(0));
                yield return Until(() => session.Me.battlefield.Any(c => c.id == landId && c.name == "Mountain"),
                    15, "Forge moved the played card from the hand to the battlefield");
                AssertTicket(ticketPath, expected);

                var table = Field<TableScreen>(app, "table");
                Assert.That(table, Is.Not.Null);
                table.Leave(); // the same production callback used by Leave game in the Escape menu
                yield return Until(() => process.HasExited && !reader.IsAlive && !writer.IsAlive, 8, "owned child and both socket workers stopped");
                Assert.That(connection.Status, Is.EqualTo(ConnectionStatus.Closed));
                Assert.That(app.Session, Is.Null);
                Assert.That(Field<ForgeConnection>(app, "connection"), Is.Null);
                AssertTicket(ticketPath, expected);
            }
            finally
            {
                if (connection != null && ReferenceEquals(Field<ForgeConnection>(app, "connection"), connection))
                    app.ShowMenu(); // app owns cleanup even if a test assertion fails
                process?.Dispose();
                if (wroteTicket && MatchesTicket(ticketPath, expected)) File.Delete(ticketPath);
                if (File.Exists(human)) File.Delete(human);
                if (File.Exists(ai)) File.Delete(ai);
                if (Directory.Exists(fixture)) Directory.Delete(fixture); // never recurse beyond our two inputs
            }
        }

        [UnityTest, Explicit("Requires a separately authorized private Standard launcher QA sandbox"), Timeout(190000)]
        public IEnumerator StartsVisibleStandardAndRestoresDeckChoicesWithoutTouchingOrdinaryRejoin()
        {
            var root = ValidateQa(out string profile);
            yield return Until(() => FabricApp.Instance?.IsReady == true, 20, "idle app boot");
            var app = FabricApp.Instance;
            Assert.That(app.Session, Is.Null);
            Assert.That(Field<ForgeConnection>(app, "connection"), Is.Null);

            // A fake page covers unavailable feedback without changing the running app or any engine file.
            CheckStandardRejectionFeedback(root);

            string decks = Path.Combine(profile, "Decks");
            SafeDirectory(decks, DeckLibrary.UserFolder);
            Assert.That(Directory.EnumerateFileSystemEntries(decks), Is.Empty, "require a new, deck-free QA product");
            const string humanName = "QA human Mountains", aiName = "QA AI Plains";
            string human = Path.Combine(decks, humanName + ".txt");
            string ai = Path.Combine(decks, aiName + ".txt");
            string ticketPath = Path.Combine(profile, "rejoin.json");
            Assert.That(File.Exists(ticketPath) || File.Exists(ticketPath + ".tmp"), Is.False, "QA profile must have no ticket");
            byte[] ticket = Encoding.UTF8.GetBytes(JsonConvert.SerializeObject(new RejoinTicket
            {
                Host = "127.0.0.1", Port = 1, Seat = 1, GameType = "Commander", LocalEngine = false,
                GameId = "qa-visible-ordinary-game", Token = "synthetic-visible-ordinary-ticket", SavedAtUtc = DateTime.UtcNow,
            }, Formatting.Indented));

            ForgeConnection connection = null;
            Process process = null;
            bool wroteHuman = false, wroteAi = false, wroteTicket = false, clickedStart = false;
            try
            {
                // CreateNew refuses any pre-existing path. These are exactly the pinned proof lists above.
                WriteNew(human, Encoding.UTF8.GetBytes(Human));
                wroteHuman = true;
                WriteNew(ai, Encoding.UTF8.GetBytes(Opponent));
                wroteAi = true;
                WriteNew(ticketPath, ticket);
                wroteTicket = true;

                var menu = Field<MenuScreen>(app, "menu");
                var menuRoot = Field<RectTransform>(menu, "root").gameObject;
                ClickQaButton(QaButton(menuRoot, "Nav Play"));
                ClickQaButton(QaButton(menuRoot, "Audience Single Player"));
                ClickQaButton(QaButton(menuRoot, "Open Standard vs AI"));
                var page = menuRoot.GetComponentsInChildren<RectTransform>()
                    .Single(t => t.name == "Standard vs AI page").gameObject;
                var play = ChooseBothQaDecks(page, humanName, aiName);

                clickedStart = true;
                ClickQaButton(play); // genuine Standard CTA, not reflection into StartLocalStandard
                connection = Field<ForgeConnection>(app, "connection");
                Assert.That(connection, Is.Not.Null, "the visible CTA started a game");
                Assert.That(page.activeInHierarchy, Is.False, "the CTA handed off from the Standard page");
                Assert.That(Field<object>(app, "server"), Is.Null, "never use the ordinary Commander engine");
                var child = Field<object>(connection, "localStandard");
                Assert.That(child, Is.Not.Null, "the visible route must use the private child");
                AssertTicket(ticketPath, ticket);

                yield return Until(() =>
                {
                    Assert.That(connection.Status, Is.Not.EqualTo(ConnectionStatus.Closed), "child closed before the matching hello");
                    return app.Session?.Hello != null && app.Session.State != null && app.Session.Me != null;
                }, 125, "authenticated Standard hello and visible board");
                var session = app.Session;
                Assert.That(connection.Status, Is.EqualTo(ConnectionStatus.Connected));
                Assert.That(connection.ConnectedHost, Is.EqualTo("127.0.0.1"));
                Assert.That(session.Hello.protocolVersion, Is.EqualTo(ProtocolParser.SupportedProtocolVersion));
                Assert.That(session.Hello.gameType, Is.EqualTo("Standard"));
                Assert.That(session.Hello.seat, Is.EqualTo(1));
                Assert.That(session.Hello.enginePid, Is.Zero);
                Assert.That(session.Hello.token, Is.Null);
                Assert.That(session.Hello.gameId, Is.Null);
                Assert.That(session.Lobby, Is.Null);
                Assert.That(session.Presence, Is.Null);
                Assert.That(session.MyPlayerIds.Count, Is.EqualTo(1));
                Assert.That(session.State.players.Count, Is.EqualTo(2));
                Assert.That(session.State.players.All(p => p.life == 20 && p.commanderIds.Count == 0 && p.command.Count == 0), Is.True);
                Assert.That(session.Opponents.Single().hand, Is.Empty);
                AssertTicket(ticketPath, ticket);

                var started = Field<Process>(child, "process");
                Assert.That(started, Is.Not.Null);
                process = Process.GetProcessById(started.Id);
                _ = process.Handle;
                Assert.That(process.StartTime, Is.EqualTo(started.StartTime));
                var reader = Field<Thread>(connection, "reader");
                var writer = Field<Thread>(connection, "writer");
                Assert.That(reader?.IsAlive == true && writer?.IsAlive == true, Is.True);
                Field<TableScreen>(app, "table").Leave();

                yield return Until(() => process.HasExited && !reader.IsAlive && !writer.IsAlive, 8, "owned child and socket workers stopped");
                Assert.That(connection.Status, Is.EqualTo(ConnectionStatus.Closed));
                Assert.That(app.Session, Is.Null);
                Assert.That(Field<ForgeConnection>(app, "connection"), Is.Null);
                Assert.That(page.activeInHierarchy, Is.True, "return to the same Standard page");
                AssertQaChoices(page, humanName, aiName);
                Assert.That(QaButton(page, "Start Standard vs AI").IsInteractable(), Is.True, "returned page can start another game");
                AssertTicket(ticketPath, ticket);
            }
            finally
            {
                // Before the CTA the app was idle, and this batch profile is private to the fixture.
                if (clickedStart && Field<ForgeConnection>(app, "connection") is ForgeConnection current
                    && (connection == null || ReferenceEquals(current, connection)))
                    app.ShowMenu();
                process?.Dispose();
                if (wroteTicket && MatchesTicket(ticketPath, ticket)) File.Delete(ticketPath);
                if (wroteHuman) File.Delete(human);
                if (wroteAi) File.Delete(ai);
            }
        }

        static void CheckStandardRejectionFeedback(string qaRoot)
        {
            const string human = "Fake Human", ai = "Fake AI";
            int attempts = 0;
            var root = new GameObject("Synthetic Standard unavailable feedback", typeof(RectTransform), typeof(Canvas));
            root.GetComponent<Canvas>().renderMode = RenderMode.WorldSpace;
            try
            {
                var page = new StandardQuickPlayPage(root.transform, () => new[]
                {
                    new StandardQuickPlaySelection.Deck(human, Path.Combine(qaRoot, "temp", "fake-human.txt")),
                    new StandardQuickPlaySelection.Deck(ai, Path.Combine(qaRoot, "temp", "fake-ai.txt")),
                }, (_, _) => { attempts++; return (false, null); }, null, FakePlate, (title, paths, current, picked) =>
                {
                    foreach (string path in paths)
                    {
                        string name = Path.GetFileNameWithoutExtension(path) == "fake-human" ? human : ai;
                        Button tile = null;
                        tile = Ui.Button(root.transform, name, () => { tile.gameObject.SetActive(false); ClearChooser(root); picked(path); }, 20, "Choose " + name);
                    }
                });
                page.Show();
                var view = page.Root.gameObject;
                var play = ChooseBothQaDecks(view, human, ai);
                ClickQaButton(play);
                Assert.That(attempts, Is.EqualTo(1));
                Assert.That(view.GetComponentsInChildren<TMP_Text>().Single(t => t.name == "Standard status").text,
                    Is.EqualTo("Could not start. Both deck choices are still selected."));
                AssertQaChoices(view, human, ai);
                Assert.That(play.IsInteractable(), Is.True, "a rejected start must be retryable");
            }
            finally
            {
                root.SetActive(false);
                UnityEngine.Object.Destroy(root);
            }
        }

        /// <summary>A plain stand-in for the menu's deck pictures.</summary>
        static Button FakePlate(Transform parent, string path, float width, float height, Action click) =>
            Ui.Button(parent, path == null ? "Choose a deck" : Path.GetFileNameWithoutExtension(path) == "fake-human" ? "Fake Human" : "Fake AI", () => click(), 20, "Deck");

        static void ClearChooser(GameObject root)
        {
            foreach (var b in root.GetComponentsInChildren<Button>())
                if (b.name.StartsWith("Choose ", StringComparison.Ordinal)) b.gameObject.SetActive(false);
        }

        static Button ChooseBothQaDecks(GameObject page, string human, string ai)
        {
            var play = QaButton(page, "Start Standard vs AI");
            Assert.That(play.IsInteractable(), Is.False, "no launch with empty choices");
            ClickQaButton(QaButton(page, "Select your Standard deck"));
            ClickQaButton(QaButton(page.transform.root.gameObject, "Choose " + human));
            Assert.That(play.IsInteractable(), Is.False, "human choice alone cannot launch");
            ClickQaButton(QaButton(page, "Select the AI Standard deck"));
            ClickQaButton(QaButton(page.transform.root.gameObject, "Choose " + ai));
            AssertQaChoices(page, human, ai);
            Assert.That(play.IsInteractable(), Is.True, "both choices enable visible Play");
            return play;
        }

        static void AssertQaChoices(GameObject page, string human, string ai)
        {
            Assert.That(QaLabel(QaButton(page, "Select your Standard deck")), Is.EqualTo(MenuScreen.SpokenName(human)));
            Assert.That(QaLabel(QaButton(page, "Select the AI Standard deck")), Is.EqualTo(MenuScreen.SpokenName(ai)));
        }

        static string QaLabel(Button button) => button.GetComponentInChildren<TMP_Text>().text;

        static Button QaButton(GameObject owner, string name)
        {
            var matches = owner.GetComponentsInChildren<Button>()
                .Where(b => b.name == name).ToArray();
            Assert.That(matches.Length, Is.EqualTo(1), "expected one active control: " + name);
            return matches[0];
        }

        static void ClickQaButton(Button button)
        {
            Assert.That(button.gameObject.activeInHierarchy && button.IsInteractable(), Is.True, button.name + " is not clickable");
            button.onClick.Invoke();
        }

        static IEnumerator PlayMountain(GameSession session, Action<int> tried)
        {
            float end = Time.realtimeSinceStartup + 40;
            int actedQuestion = -1;
            StateMessage actedState = null;
            while (Time.realtimeSinceStartup < end)
            {
                Assert.That(session.IsConnected, Is.True, "game closed before play");
                if (session.HasUnread || ReferenceEquals(actedState, session.State) && actedQuestion == session.QuestionVersion)
                {
                    yield return null;
                    continue;
                }
                actedState = session.State;
                actedQuestion = session.QuestionVersion;

                if (session.PendingRequest is RequestMessage request)
                {
                    // Pregame confirmation/play-draw needs only a default visible choice; no arbitrary future actions.
                    Assert.That(request.kind, Is.EqualTo("confirm").Or.EqualTo("option"));
                    Assert.That(session.Reply(ProtocolParser.ReplyIndex(request.requestId, request.@default)), Is.True);
                    yield return new WaitForSecondsRealtime(0.65f); // the table drains its dismissal click guard
                    continue;
                }

                bool main = session.State.activePlayerId == session.Me.id && !session.State.mulligan
                    && (session.State.phase == "MAIN1" || session.State.phase == "MAIN2") && session.State.stack.Count == 0;
                var land = main ? session.Me.hand.FirstOrDefault(c => c.name == "Mountain" && c.IsLand
                    && session.Selection.actionableCardIds.Contains(c.id)) : null;
                if (land != null)
                {
                    Assert.That(TableScreen.PlayFromHand, Is.Not.Null, "live table accepts a hand play");
                    TableScreen.PlayFromHand(land.id); // same production click path, no direct Forge state change
                    tried(land.id);
                    yield break;
                }
                if (session.Buttons.ok.enabled) Assert.That(session.PressOk(), Is.True); // keep or pass
                else if (session.Buttons.cancel.enabled) Assert.That(session.PressCancel(), Is.True);
                yield return new WaitForSecondsRealtime(0.20f);
            }
            Assert.Fail("Forge never offered a playable Mountain for the human's main phase");
        }

        static IEnumerator Until(Func<bool> condition, float seconds, string what)
        {
            float end = Time.realtimeSinceStartup + seconds;
            while (!condition())
            {
                Assert.That(Time.realtimeSinceStartup, Is.LessThan(end), what);
                yield return null;
            }
        }

        static string ValidateQa(out string profile)
        {
            string token = Environment.GetEnvironmentVariable(OptIn);
            if (string.IsNullOrEmpty(token)) Assert.Ignore("Private Standard launcher QA is not enabled.");
            Assert.That(Regex.IsMatch(token, @"\A[0-9a-f]{32}\z"), Is.True, "QA run needs a fresh lowercase GUID token");
            Assert.That(Application.isEditor && Application.isBatchMode && Application.platform == RuntimePlatform.WindowsEditor, Is.True);
            Assert.That(Environment.GetEnvironmentVariable(CardImagesFetchPolicy.EditorCacheOnlyVariable), Is.EqualTo("1"));
            foreach (string name in new[] { "MTGFABRIC_SHOWCASE", "MTGFABRIC_SERVER_PORT", "MTGFABRIC_DECKS", "MTGFABRIC_JAVA" })
                Assert.That(string.IsNullOrEmpty(Environment.GetEnvironmentVariable(name)), Is.True, "disable " + name);
            Assert.That(Updater.CanUpdate, Is.False, "never run launcher acceptance with updater access");

            string product = ProductPrefix + token;
            Assert.That(Application.companyName, Is.EqualTo(Company));
            Assert.That(Application.productName, Is.EqualTo(product));
            string user = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            Assert.That(!string.IsNullOrWhiteSpace(user) && !string.IsNullOrWhiteSpace(local), Is.True);
            string root = Path.Combine(local, "Temp", RootPrefix + token);
            SafeDirectory(root, Environment.GetEnvironmentVariable("MTGFABRIC_HOME"));
            SafeDirectory(Path.Combine(root, "unity", "Assets"), Application.dataPath);
            SafeDirectory(Path.Combine(root, "temp"), Path.GetTempPath());
            profile = Path.Combine(user, "AppData", "LocalLow", Company, product);
            SafeDirectory(profile, Application.persistentDataPath);
            Assert.That(ForgeServerSettings.FindRoot(Application.dataPath), Is.EqualTo(root).IgnoreCase);

            string java = Path.Combine(root, "runtime", "bin", "java.exe");
            SafeFile(java);
            Assert.That(ForgeServerSettings.FindJava(root), Is.EqualTo(java).IgnoreCase, "use only the copied QA Java runtime");
            SafeFile(Path.Combine(root, "bridge", "target", "mtg-bridge.jar"));
            SafeFile(Path.Combine(root, "build", "forge-gui", "res", "cardsfolder", "cardsfolder.zip"));
            SafeFile(Path.Combine(root, "build", "forge-gui", "res", "formats", "Sanctioned", "Standard.txt"));
            SafeFile(Path.Combine(profile, "CardIndex", "cards-index.json")); // prebuilt; don't wait for a second Java job
            SafeFile(Path.Combine(profile, "CardIndex", "cards-index.stamp"));
            return root;
        }

        static void SafeDirectory(string expected, string actual)
        {
            Assert.That(!string.IsNullOrWhiteSpace(actual) && Path.IsPathFullyQualified(actual), Is.True, "QA path must be absolute");
            Assert.That(actual.StartsWith(@"\\", StringComparison.Ordinal) || actual.StartsWith("//", StringComparison.Ordinal), Is.False);
            var path = Path.GetFullPath(actual).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            Assert.That(path, Is.EqualTo(expected).IgnoreCase, "QA path mismatch");
            Assert.That(new DriveInfo(Path.GetPathRoot(path)).DriveType, Is.Not.EqualTo(DriveType.Network));
            for (var d = new DirectoryInfo(path); d != null; d = d.Parent)
                Assert.That(d.Exists && (d.Attributes & FileAttributes.ReparsePoint) == 0, Is.True, "QA directories must be real local directories");
        }

        static void SafeFile(string path)
        {
            string parent = Path.GetDirectoryName(path);
            SafeDirectory(parent, parent);
            Assert.That(File.Exists(path) && (File.GetAttributes(path) & FileAttributes.ReparsePoint) == 0, Is.True, "QA local file missing or redirected");
        }

        static void WriteNew(string path, byte[] bytes)
        {
            using var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            file.Write(bytes, 0, bytes.Length);
        }

        static bool MatchesTicket(string path, byte[] expected) => File.Exists(path)
            && (File.GetAttributes(path) & FileAttributes.ReparsePoint) == 0 && File.ReadAllBytes(path).SequenceEqual(expected);

        static void AssertTicket(string path, byte[] expected)
        {
            Assert.That(MatchesTicket(path, expected), Is.True, "synthetic ordinary rejoin bytes must stay unchanged");
            Assert.That(File.Exists(path + ".tmp"), Is.False, "no ticket publication while playing locally");
        }

        static T Field<T>(object target, string name) where T : class
        {
            var field = target.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.That(field, Is.Not.Null, "could not inspect the exact owner field: " + name);
            return field.GetValue(target) as T;
        }
    }
}
