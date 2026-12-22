using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading.Tasks;
using MTGFabric.Engine;
using MTGFabric.Game;
using MTGFabric.UI;
using Newtonsoft.Json.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace MTGFabric.App
{
    /// <summary>
    /// Application root. Created automatically when the game starts (see <see cref="Boot"/>), so no scene setup
    /// is needed. Owns the Java server process, the connection and the game session, and pumps messages to the
    /// UI once per frame.
    ///
    /// Lifecycle: start Forge (child process) → wait for its READY line → connect over TCP → play →
    /// on quit, close the connection and stop Java. Any failure shows an error screen with the server log.
    /// </summary>
    public sealed class FabricApp : MonoBehaviour
    {
        ForgeServerSettings settings;
        ForgeServerProcess server;
        ForgeConnection connection;
        readonly List<Task<bool>> localStandardCleanup = new List<Task<bool>>();
        GameSession session;
        TableScreen table;
        Canvas canvas;
        RectTransform statusScreen;
        TextMeshProUGUI statusText;
        RectTransform statusSpinner;
        StreamWriter protocolLog;
        readonly object protocolLogLock = new object();
        string logDirectory;
        bool connectStarted;
        MenuScreen menu;
        GameSetup lastSetup;
        JObject joinMessage;
        CommanderDeckSleeve.LaunchLease launchSleeve;
        float launchSleeveUntil;
        string waitingText;

        /// <summary>The running app (null before startup). Used by PlayMode tests and debug tools.</summary>
        public static FabricApp Instance { get; private set; }
        /// <summary>The current game, built from Forge's messages (null until connected).</summary>
        public GameSession Session => session;
        public ForgeServerProcess Server => server;
        /// <summary>True once the UI (menu) exists and games can be started.</summary>
        public bool IsReady => menu != null;

        void Awake() => Instance = this;

        /// <summary>Plays your seat by itself in the developer capture rig (see <see cref="Showcase"/>); null otherwise.</summary>
        Autopilot autopilot;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (FindAnyObjectByType<FabricApp>() != null) return;
            var go = new GameObject("MTG Fabric");
            DontDestroyOnLoad(go);
            go.AddComponent<FabricApp>();
        }

        void Start()
        {
            Anim.StartCapture(); // developer capture rig only (environment variable)
            string clicked = Application.isEditor ? null : InviteLink.FromArguments(Environment.GetCommandLineArgs());
            if (clicked != null && InviteLink.HandOver(clicked, Application.persistentDataPath))
            {
                enabled = false; // the game that is already open shows the invite
                Application.Quit();
                return;
            }
            Application.runInBackground = true; // keep talking to Forge while the window is unfocused
            Game.Preferences.ApplyAtStartup();
            logDirectory = Path.Combine(Application.persistentDataPath, "Logs");
            NetLog.Folder = logDirectory;
            CrashLog.Start(logDirectory); // errors log, "last run crashed" check, header in Player.log
            NetLog.Write("---- MTG Fabric started (" + Application.version + ")");
            EnsureCameraAndEventSystem();
            friends = new FriendTables(Friends.Load(Path.Combine(Application.persistentDataPath, "friends.json")));
            BuildCanvas();
            string menuRoot = ForgeServerSettings.FindRoot(Application.dataPath);
            friends.Invited += (host, table) => { if (!inviteCard.Visible) inviteCard.Open(host, table); };
            friends.Withdrawn += host => { if (inviteCard.Visible && inviteCard.HostId == host) inviteCard.Close(); };
            if (!Application.isEditor)
            {
                string exe = Firewall.GameExe;
                System.Threading.Tasks.Task.Run(() => InviteLink.Register(exe));
            }
            menu = new MenuScreen(canvas.transform, menuRoot, StartGame, JoinGame)
            {
                OpenInvite = text => inviteCard.Open(text, out string problem) ? null : problem,
                StandardAvailable = () => LocalStandardChild.IsAvailable(menuRoot),
                StartStandard = (human, ai) =>
                {
                    bool accepted = TryStartLocalStandard(human, ai, out string notice);
                    return (accepted, notice);
                },
                CampaignHost = HostCampaign,
                CampaignSaves = () => Campaign.RunCatalog.Discover(CampaignSaveDirectory),
                PrepareBoosters = () => SupplyBoosters(0, null),
                CampaignJoin = JoinCampaign,
                SavedGame = LoadSavedGame,
                Rejoin = RejoinSavedGame,
                ForgetGame = ForgetLeftGame,
            };
            escMenu = new EscapeMenu(canvas.transform);
            OnlineHelp.FirewallOpen = () => Firewall.IsOpen(Firewall.GameExe, ForgeServerSettings.FindJava(ForgeServerSettings.FindRoot(Application.dataPath)));
            OnlineHelp.AllowFirewall = () => Firewall.Allow(Firewall.GameExe, ForgeServerSettings.FindJava(ForgeServerSettings.FindRoot(Application.dataPath)));
            ShowMenu();
            var showcase = Showcase.Setup(ForgeServerSettings.FindRoot(Application.dataPath));
            if (showcase != null && Showcase.Port > 0)
            {
                // Developer capture rig: Forge already runs (started by the rig), just connect to it.
                menu.Hide();
                lastSetup = showcase;
                Connect("127.0.0.1", Showcase.Port);
            }
            else if (showcase != null) StartGame(showcase); // developer capture rig only (environment variable)
            if (clicked != null) inviteCard.Open(clicked, out _);
            if (Updater.CanUpdate) _ = Updater.Check(quiet: true); // the Settings nav gets a dot when something is new
            // Forge's card list for the deck builder's offline search: built once in the background, then loaded.
            try { Cards.CardIndexFile.Ensure(ForgeServerSettings.CreateDefault(Application.dataPath)); }
            catch (InvalidOperationException) { /* Forge not found: the deck editor uses Scryfall */ }
        }

        /// <summary>Stops any running game and returns to the start menu.</summary>
        public void ShowMenu()
        {
            bool local = connection?.IsLocalStandard == true;
            CleanUp();
            statusScreen.gameObject.SetActive(false);
            if (local) menu?.RestoreAfterLocalGame();
            else menu.Show();
        }

        /// <summary>
        /// Internal only: no menu or environment switch. Accepts two local deck files from an idle menu;
        /// rejection leaves the current game untouched. A retained online engine/seat belongs to another game.
        /// </summary>
        internal bool StartLocalStandard(string humanDeck, string aiDeck) => TryStartLocalStandard(humanDeck, aiDeck, out _);

        bool TryStartLocalStandard(string humanDeck, string aiDeck, out string notice)
        {
            notice = null;
            if (!IsReady || !menu.CanStartLocalGame || menu.OverlayOpen || statusScreen.gameObject.activeSelf || escMenu.IsOpen ||
                session != null || connection != null || table != null || server != null || campaign != null ||
                hosting || hostNet != null || rejoining || ticketSaved || reconnectUntil != 0 ||
                string.IsNullOrEmpty(humanDeck) || string.IsNullOrEmpty(aiDeck)) return false;

            // Returning to the page cancels the child immediately, but its reader still owns cleanup.
            // Never allocate or start a replacement until that worker confirms it released everything.
            notice = LocalStandardRetryNotice(localStandardCleanup);
            if (notice != null) return false;

            var local = new ForgeConnection();
            try
            {
                local.ConnectLocalStandardAsync(ForgeServerSettings.FindRoot(Application.dataPath), humanDeck, aiDeck);
            }
            catch (Exception)
            {
                local.Dispose();
                return false;
            }
            localStandardCleanup.Add(local.LocalStandardCleanup);
            connection = local;
            menu.Hide();
            ShowStatus("Checking both decks with the bundled Standard rules...");
            Ui.Size(Ui.Button(statusScreen.Find("Buttons"), "Cancel", ShowMenu, 18), 200);
            closedShown = false;
            autopilot = null;
            return true;
        }

        static string LocalStandardRetryNotice(List<Task<bool>> cleanups)
        {
            // Read Result only after successful task completion. A running cleanup never blocks the UI.
            cleanups.RemoveAll(task => task.Status == TaskStatus.RanToCompletion && task.Result);
            if (cleanups.Any(task => task.IsCanceled || task.IsFaulted ||
                (task.Status == TaskStatus.RanToCompletion && !task.Result)))
                return "The previous Standard game could not finish cleanup. Restart MTG Fabric before trying again.";
            return cleanups.Count == 0 ? null : "Finishing the previous game; try again.";
        }

        // Never pass through the lobby, ordinary Connect, protocol log, rejoin logic or retry/Commander path.
        void UpdateLocalStandard()
        {
            if (closedShown) return;
            if (session == null)
            {
                if (connection.Status == ConnectionStatus.Connecting) return;
                if (connection.Status != ConnectionStatus.Connected && connection.Incoming.IsEmpty)
                {
                    LocalStandardFailure();
                    return;
                }
                session = new GameSession(connection);
                table = new TableScreen(canvas.transform, session, ShowMenu, ShowMenu)
                {
                    Continue = ShowMenu, // one game, no rematch via StartGame
                    OpenMenu = OpenGameMenu,
                };
                statusScreen.SetAsLastSibling();
            }
            session.Pump(); // drain paced gameOver before treating an EOF as a lost game
            if (session.FatalError != null && session.GameOver == null)
            {
                LocalStandardFailure();
                return;
            }
            if (session.State != null && statusScreen.gameObject.activeSelf) statusScreen.gameObject.SetActive(false);
            table.Tick();
            HandleKeyboard();
        }

        void LocalStandardFailure()
        {
            closedShown = true;
            connection.Dispose();
            ShowStatus(session?.State == null
                ? "Could not start local Standard.\nCheck both decks and the installed Forge engine."
                : "The local Standard game stopped. This game cannot be rejoined.");
            statusSpinner.gameObject.SetActive(false);
            Ui.Size(Ui.Button(statusScreen.Find("Buttons"), "Menu", ShowMenu, 18), 200);
        }

        /// <summary>
        /// Stops any running game and Forge server, then starts a new one.
        /// Deck files: yours first, then the AI opponents. null = the default test decks (or MTGFABRIC_DECKS).
        /// </summary>
        public void StartGame(GameSetup setup = null)
        {
            CleanUp();
            ForgetLeftGame(); // one game at a time: a new game ends the one you left
            menu.Hide();
            lastSetup = setup;
            connectStarted = false;
            ShowStatus("Shuffling up and dealing...");
            try
            {
                settings = ForgeServerSettings.CreateDefault(Application.dataPath);
                if (setup != null)
                {
                    settings.DeckFiles = setup.DeckFiles.ToList();
                    PrefetchDecks(settings.DeckFiles); // card pictures load while the engine starts
                    settings.ConfigFile = setup.Save(Path.Combine(Application.persistentDataPath, "Games"));
                }
            }
            catch (InvalidOperationException e)
            {
                ShowError("Setup problem", e.Message);
                return;
            }

            joinMessage = null;
            waitingText = null;
            int port = FreePort();
            if (setup != null && setup.HostPort > 0)
            {
                // Campaign fight: the lobby already opened the router and tells friends where to join.
                port = setup.HostPort;
                settings.Bind = "0.0.0.0";
                settings.JoinCode = setup.JoinCode;
                joinMessage = new JObject { ["type"] = "join", ["name"] = "Host", ["code"] = settings.JoinCode, ["claim"] = setup.HostClaim };
                waitingText = "Waiting for the team...";
            }
            else if (setup != null && setup.Friends > 0)
            {
                // Hosting: listen on the network with a join code, on a port friends can be told about.
                port = ForgeServerSettings.HostPort;
                settings.Bind = "0.0.0.0";
                settings.JoinCode = NewJoinCode();
                joinMessage = MyProfile.Dress(new JObject { ["type"] = "join", ["name"] = MyProfile.Name.Length > 0 ? MyProfile.Name : "Host", ["code"] = settings.JoinCode, ["hostId"] = friends.Book.MyId });
                // Ask the router to open the port (UPnP) in the background; the invite code follows when it answers.
                hostFriends = setup.Friends;
                hosting = true;
                hostPort = port;
                hostJoinCode = settings.JoinCode;
                inviteCode = null;
                hostNet = null;
                hostNetReady = false;
                waitingText = HostWaitingText();
                string gameExe = Firewall.GameExe, javaExe = settings.JavaExecutable;
                int game = ++hostGame;
                // The router can be slow or never answer: after a few seconds the code is made without it (it still
                // has this PC's own and Tailscale addresses), and updated if the router answers later.
                inviteDeadline = Time.realtimeSinceStartup + InviteWait;
                System.Threading.Tasks.Task.Run(() =>
                {
                    try
                    {
                        bool blocked = !Firewall.IsOpen(gameExe, javaExe);
                        var net = PortMapper.Open(port);
                        if (game != hostGame) { PortMapper.Close(net, port); return; } // that game is gone: undo
                        firewallBlocked = blocked;
                        hostNet = net;
                    }
                    catch (Exception e) { NetLog.Write("Hosting: router/firewall check failed: " + e.Message); }
                    finally { if (game == hostGame) hostNetReady = true; }
                });
            }
            string launchDeck = CommanderDeckBackdrop.SetupSleeveFile(setup);
            // A host with a per-deck mat but no sleeve pin still needs an exact launch snapshot.
            bool holdMat = joinMessage != null && setup?.HostPort == 0 && setup.Friends > 0 &&
                launchDeck != null && CommanderDeckBackdrop.Local.Read(launchDeck).HasValue;
            launchSleeve = holdMat ? CommanderDeckSleeve.Local.PinAppearanceForLaunch(launchDeck)
                : CommanderDeckSleeve.Local.PinForLaunch(launchDeck);
            if (launchSleeve != null) launchSleeveUntil = Time.realtimeSinceStartup + 45;
            server = new ForgeServerProcess();
            try { server.Start(settings, port, logDirectory); }
            catch { ReleaseLaunchSleeve(discard: true); throw; }
            Debug.Log($"[MTG Fabric] Forge server starting on port {port}. Log: {server.LogFilePath}");
        }

        // Hosting: the router's answer, the invite code built from it, and what the waiting screen says.
        PortMapper.Result hostNet;
        volatile bool hostNetReady;
        /// <summary>Which hosted game the background router check belongs to (an old one's answer is ignored).</summary>
        volatile int hostGame;
        /// <summary>When the invite code is made without the router's answer (0 = not waiting).</summary>
        float inviteDeadline;
        const float InviteWait = 6;
        int hostFriends, hostPort;
        /// <summary>This PC is hosting the online game being set up (its lobby shows the invite code).</summary>
        bool hosting;
        LobbyScreen lobbyScreen;
        InviteCard inviteCard;
        FriendTables friends;
        float inviteFileAt;

        /// <summary>Hosting: the one thing that keeps friends from joining, if we know of one.</summary>
        LobbyScreen.HostWarning WhatKeepsFriendsOut()
        {
            if (!hosting || inviteCode == null) return null;
            if (firewallBlocked && settings != null)
                return new LobbyScreen.HostWarning { Text = "Windows is blocking your friends", Button = "Allow", Fix = AllowThroughFirewall };
            if (hostNet?.Problem == null || hasTailscale) return null; // with Tailscale the router doesn't matter
            return new LobbyScreen.HostWarning { Text = "Friends in other homes can't reach you yet", Button = "Fix", Fix = () => OnlineHelp.Show(canvas.transform) };
        }
        bool hasTailscale;

        void AllowThroughFirewall()
        {
            string gameExe = Firewall.GameExe, javaExe = settings.JavaExecutable;
            System.Threading.Tasks.Task.Run(() =>
            {
                firewallBlocked = !Firewall.Allow(gameExe, javaExe);
                hostNetReady = true; // redraw the waiting text
            });
        }

        /// <summary>Accepting an invite.</summary>
        void JoinTable(List<string> addresses, int port, string code, string name)
        {
            CloseCampaign(); // or its next fight would pull you out of your friend's game
            friends.Joining(addresses, port);
            JoinGame(string.Join(",", addresses), port, code, null, name);
        }

        /// <summary>Every frame: invites from a clicked link or a friend, and who is at the table.</summary>
        void UpdateInvites()
        {
            if (Time.realtimeSinceStartup > inviteFileAt)
            {
                inviteFileAt = Time.realtimeSinceStartup + 0.5f;
                string clicked = InviteLink.Take(Application.persistentDataPath);
                if (clicked != null) inviteCard.Open(clicked, out _);
            }
            inviteCard.Tick();
            friends.Tick(session, hosting, connection?.ConnectedHost);
            friends.LookForTables(session == null && server == null && campaign == null && menu != null && menu.Visible);
        }
        string hostJoinCode, inviteCode;

        string HostWaitingText()
        {
            string head = "<b>Waiting for " + hostFriends + (hostFriends == 1 ? " friend" : " friends") + "</b>\n\n";
            if (inviteCode == null) return head + "<size=18><color=#8A93A6>Preparing the invite code...</color></size>";
            string router = hostNet != null && hostNet.Problem == null
                ? "<color=#5CC27A>Router: port " + hostPort + " open</color>"
                : "<color=#F0A04B>" + (hostNet?.Problem ?? "") + "</color>\n<color=#8A93A6>Same network or Tailscale still works.</color>";
            string wall = firewallBlocked ? "\n<color=#F0A04B>Windows Firewall: not allowed yet</color>" : "";
            return head + "<size=40><color=#6FDCA8>" + inviteCode + "</color></size>\n\n<size=16>" + router + wall + "</size>";
        }

        /// <summary>The invite code: this PC's addresses (home network, VPN, then the public one) + port + join code.</summary>
        string BuildInvite()
        {
            return InviteCode.ForThisPc(hostPort, hostJoinCode, hostNet?.External);
        }

        /// <summary>The waiting screen; while hosting, with a button that copies the invite code.</summary>
        void ShowWaiting()
        {
            ShowStatus(waitingText ?? "Connecting to Forge...");
            if (inviteCode == null) return;
            var buttons = statusScreen.Find("Buttons");
            Button copy = null;
            copy = Ui.Primary(Ui.Button(buttons, "Copy invite code", () =>
            {
                GUIUtility.systemCopyBuffer = inviteCode;
                Ui.SetLabel(copy, "Copied");
            }, 20));
            Ui.Size(copy, 280, 56);
            if (firewallBlocked && settings != null)
            {
                var fix = Ui.Button(buttons, "Allow through firewall", AllowThroughFirewall, 18);
                Ui.Size(fix, 240, 56);
            }
        }

        void Update()
        {
            HandleEscape();
            if (connection?.IsLocalStandard == true)
            {
                UpdateLocalStandard();
                return;
            }
            menu?.Tick();
            UpdateInvites();
            Updater.Tick();
            UpdateCampaign();
            if (inviteDeadline > 0 && inviteCode == null && Time.realtimeSinceStartup > inviteDeadline) hostNetReady = true;
            if (hostNetReady)
            {
                hostNetReady = false;
                inviteDeadline = 0;
                try
                {
                    inviteCode = BuildInvite();
                    hasTailscale = InviteCode.Decode(inviteCode, out _)?.Addresses.Any(a => InviteCode.Rank(a) == 1) == true;
                }
                catch (Exception e) { Debug.LogWarning("[MTG Fabric] Invite code: " + e.Message); }
                waitingText = HostWaitingText();
                if (statusScreen.gameObject.activeSelf && connectStarted && session != null && session.State == null) ShowWaiting();
            }
            // A joined (online) game has no local server: only the connection.
            if (server != null)
            {
                switch (server.Status)
                {
                    case ServerStatus.FailedToStart:
                        if (statusScreen.gameObject.activeSelf && !statusText.text.StartsWith("<b>"))
                            ShowError("The Forge rules engine could not start", server.FailureReason + "\n\n" + server.Tail);
                        return;
                    case ServerStatus.Starting:
                        if (launchSleeve != null && Time.realtimeSinceStartup >= launchSleeveUntil)
                            ReleaseLaunchSleeve(discard: true);
                        server.CheckStartupTimeout(settings.StartupTimeoutSeconds);
                        return;
                    case ServerStatus.Ready when !connectStarted:
                        Connect("127.0.0.1", server.Port);
                        break;
                    // A started session drains its paced queue (including gameOver) before handling EOF.
                    case ServerStatus.Exited when session == null:
                        ShowError("The Forge rules engine stopped", "Exit code " + server.ExitCode + ".\n\n" + server.Tail);
                        server = null;
                        return;
                }
            }

            if (launchSleeve != null && Time.realtimeSinceStartup >= launchSleeveUntil)
                ReleaseLaunchSleeve(discard: true);
            lobbyScreen?.Tick(session);
            if (session != null)
            {
                session.Pump();
                if (session.State != null) ReleaseLaunchSleeve(discard: false);
                KeepRejoinTicket();
                if (session.State != null && statusScreen.gameObject.activeSelf && session.FatalError == null)
                    statusScreen.gameObject.SetActive(false);
                if (session.FatalError != null && session.GameOver == null)
                    HandleLostConnection();
                table?.Tick();
                autopilot?.Tick();
                HandleKeyboard();
            }
        }

        /// <summary>The "lobby closed" screen is up (a joined game ended before it began).</summary>
        bool closedShown;

        /// <summary>
        /// Leaving the lobby. The host's engine is stopped a moment later, so it can tell the others the host left
        /// (they see "The host left" and go back to their menu instead of waiting to reconnect).
        /// </summary>
        void LeaveLobby()
        {
            var engine = server;
            server = null;
            connection?.Dispose();
            connection = null;
            ShowMenu();
            if (engine != null) StartCoroutine(StopLater(engine));
        }

        static System.Collections.IEnumerator StopLater(ForgeServerProcess engine)
        {
            yield return new WaitForSecondsRealtime(1.2f);
            engine.Dispose();
        }

        string lastHost;
        int lastPort;
        float reconnectUntil, nextAttemptAt;
        ForgeConnection attempt;

        /// <summary>
        /// The connection dropped mid-game: try to take the seat back (the server keeps it for 3 minutes).
        /// Only when that fails, or the local server itself stopped, does the error screen appear.
        /// </summary>
        void HandleLostConnection()
        {
            // Rejoining a saved seat failed before the game came back: it has ended, or can't be reached right now.
            if (rejoining && session.State == null)
            {
                if (!closedShown)
                {
                    closedShown = true;
                    ShowRejoinFailed();
                }
                return;
            }
            // Before the game began (waiting, or in the lobby) there is no seat to take back: say why it closed.
            if (session.State == null && server == null)
            {
                if (!closedShown)
                {
                    closedShown = true;
                    var why = session.LastError;
                    ShowStatus("<b>" + (why?.title ?? "The lobby closed") + "</b>\n\n<size=20><color=#D6CEBF>" +
                               Escape(why?.message ?? "The connection to the host was lost.") + "</color></size>");
                    statusSpinner.gameObject.SetActive(false);
                    Ui.Size(Ui.Primary(Ui.Button(statusScreen.Find("Buttons"), "Menu", ShowMenu, 20)), 220, 56);
                }
                return;
            }
            bool serverGone = server != null && server.Status == ServerStatus.Exited;
            if (!session.CanRejoin || serverGone)
            {
                if (!statusScreen.gameObject.activeSelf)
                {
                    ShowError("Lost the game connection", session.FatalError + "\n\nServer log:\n" + server?.Tail);
                    AddRejoinButton();
                }
                return;
            }
            if (reconnectUntil == 0)
            {
                reconnectUntil = Time.realtimeSinceStartup + 150;
                ShowStatus("<b>Connection lost</b>\n\nReconnecting to the game...");
            }
            if (attempt != null && attempt.Status == ConnectionStatus.Connected)
            {
                attempt.RawLog = WriteProtocolLog;
                session.Reconnect(attempt);
                attempt = null;
                reconnectUntil = 0;
                statusScreen.gameObject.SetActive(false);
                return;
            }
            if (Time.realtimeSinceStartup > reconnectUntil)
            {
                reconnectUntil = 0;
                ShowError("Lost the game connection", "Could not reconnect within 2.5 minutes. Your seat waits for you until " +
                                                      "the game ends: rejoin from here or from the menu.\n\n" + session.FatalError);
                AddRejoinButton();
                return;
            }
            if ((attempt == null || attempt.Status == ConnectionStatus.Closed) && Time.realtimeSinceStartup > nextAttemptAt)
            {
                attempt?.Dispose();
                attempt = new ForgeConnection();
                attempt.ConnectAsync(lastHost, lastPort, 5, session.RejoinMessage);
                nextAttemptAt = Time.realtimeSinceStartup + 2;
            }
        }

        /// <param name="greeting">First line sent on connecting: a rejoin message when taking a saved seat back.</param>
        void Connect(string host, int port, string greeting = null)
        {
            lastHost = host;
            lastPort = port;
            ticketSaved = greeting != null; // a rejoined seat is already saved
            reconnectUntil = 0;
            connectStarted = true;
            closedShown = false;
            if (host != "127.0.0.1") NetLog.Write($"Game: connecting to {host}:{port}");
            ShowWaiting();
            OpenProtocolLog();
            connection = new ForgeConnection { RawLog = WriteProtocolLog };
            session = new GameSession(connection) { JoinMessage = joinMessage };
            // Only a host-controlled Commander setup has both this saved slot and the held
            // launch snapshot. A Campaign claim only identifies a seat, not a saved deck.
            if (greeting == null && server != null && joinMessage != null && lastSetup?.HostPort == 0 &&
                lastSetup.Friends > 0 && launchSleeve != null)
            {
                var lease = launchSleeve;
                var launchDeck = CommanderDeckBackdrop.SetupSleeveFile(lastSetup);
                session.VerifiedJoinAppearance = () =>
                    launchDeck != null && ReferenceEquals(lease, launchSleeve) && Time.realtimeSinceStartup < launchSleeveUntil
                        ? PublicCosmeticSelection.Read(launchDeck, lease.Revision) : null;
            }
            if (greeting == null && lastSetup?.mode == "Commander")
                CommanderDeckBackdrop.Local.BindLocal(session, lastSetup, launchSleeve?.Revision);
            session.Log += m => Debug.Log("[MTG Fabric] " + m);
            table = new TableScreen(canvas.transform, session, ShowMenu, () => StartGame(lastSetup));
            autopilot = Showcase.Enabled ? new Autopilot(session) : null;
            if (campaign != null) table.Continue = ReturnToCampaign;
            table.OpenMenu = OpenGameMenu; // a campaign fight: back to the map after it
            // Hosting also connects to its own engine over loopback; the owned launch must be offline.
            // This only controls panel visibility. Forge independently enforces developer access.
            if (lastSetup?.dev == true && server != null && settings != null &&
                settings.Bind == null && settings.JoinCode == null && joinMessage == null && greeting == null &&
                host == "127.0.0.1")
                table.EnableDevTools(lastSetup.board,
                    Path.Combine(ForgeServerSettings.FindRoot(Application.dataPath), "content", "devtests", "saved"));
            statusScreen.SetAsLastSibling();
            connection.ConnectAsync(host, port, greeting != null ? (host == "127.0.0.1" ? 8 : 20) : host == "127.0.0.1" ? 15 : 30, greeting);
        }

        /// <summary>Joins a friend's hosted game: no local server; my deck travels with the join message.</summary>
        public void JoinGame(string host, int port, string code, string deckFile, string playerName) =>
            JoinGame(host, port, code, deckFile, playerName, null);

        /// <param name="claim">Campaign: my hero id (the host's game already has my deck).</param>
        public void JoinGame(string host, int port, string code, string deckFile, string playerName, string claim)
        {
            lastSetup = null; // not a local game: no Test table tools
            CleanUp();
            ForgetLeftGame(); // one game at a time: a new game ends the one you left
            menu.Hide();
            joinMessage = MyProfile.Dress(new JObject { ["type"] = "join", ["name"] = playerName, ["code"] = code });
            if (deckFile != null) joinMessage["deckText"] = File.ReadAllText(deckFile);
            if (deckFile != null) PrefetchDecks(new[] { deckFile });
            if (claim != null) joinMessage["claim"] = claim;
            inviteCode = null;
            waitingText = "Waiting for the host to start the game...";
            Connect(host, port);
        }

        /// <summary>Starts downloading the pictures of every card in these decks (behind anything on screen).</summary>
        static void PrefetchDecks(IEnumerable<string> files)
        {
            foreach (string file in files)
            {
                try
                {
                    if (string.IsNullOrEmpty(file) || !File.Exists(file)) continue;
                    var deck = Cards.DeckModel.Load(file);
                    // Commanders first: they're on the table from the start.
                    Cards.CardImages.Instance.Prefetch(deck.Commanders.Concat(deck.Main).Select(e => (e.Name, e.Printing)));
                }
                catch (Exception e) { Debug.LogWarning("[MTG Fabric] Prefetch " + file + ": " + e.Message); }
            }
        }

        static string NewJoinCode()
        {
            const string letters = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789"; // no look-alikes (0/O, 1/I)
            var rng = new System.Random();
            return new string(Enumerable.Range(0, 6).Select(_ => letters[rng.Next(letters.Length)]).ToArray());
        }

        void HandleKeyboard()
        {
            if (table == null) return;
            // Hold Alt: show every stack object's target arrows (normally only the next to resolve, or the hovered one).
            table.RevealArrows(Input.GetKey(KeyCode.LeftAlt) || Input.GetKey(KeyCode.RightAlt));
            if (EscapeMenu.HasKeyboard) { table.ResetPopupKeyboard(); return; } // also the Esc frame after closing
            if (Input.GetKeyDown(KeyCode.F2)) table.ToggleDevTools(); // works while typing in its search box too
            if (PrintingPicker.IsOpen || CardDetails.IsOpen) { table.ResetPopupKeyboard(); return; }
            // Same dispatch point for local Standard and normal tables. A modal Submit may destroy its own
            // controls synchronously; never fall through to the match's Enter/Space binding on that frame.
            if (table.HandlePopupKeyboard()) return;
            if (table.RequestOpen) return;
            if (Ui.Typing()) return;
            // Settings or the auto-pass page is open: Enter or Space there (say, just after Enter left its search box,
            // when no field has focus any more) must not pass priority or press OK behind it. Esc closes the page.
            if (table.PageOpen)
            {
                if (Input.GetKeyDown(KeyCode.Escape)) table.Cancel();
                return;
            }
            // P over a card: choose the art you want to see for it (saved, used everywhere).
            if (Input.GetKeyDown(KeyCode.P) && table.HoveredCardName != null) { PrintingPicker.Show(canvas.transform, table.HoveredCardName); return; }
            bool shift = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
            bool enter = Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter);
            // Arena: Space = pass / OK; Enter = pass the turn but stop if an opponent acts; Shift+Enter = pass the turn
            // even if they do. Outside priority (Keep, OK, a target) Enter confirms like Space.
            bool priority = session.Prompt?.message?.StartsWith("Priority:") == true;
            if (enter && priority) session.PassUntilEndOfTurn(ignoreInterrupts: shift);
            else if ((enter || Input.GetKeyDown(KeyCode.Space)) && session.Buttons.ok.enabled) session.PressOk();
            // Arena: hold Ctrl = full control while held; Ctrl+Shift = full control locked on / off.
            bool ctrl = Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl);
            bool ctrlDown = Input.GetKeyDown(KeyCode.LeftControl) || Input.GetKeyDown(KeyCode.RightControl);
            bool shiftDown = Input.GetKeyDown(KeyCode.LeftShift) || Input.GetKeyDown(KeyCode.RightShift);
            if ((ctrlDown && shift) || (shiftDown && ctrl))
            {
                session.FullControlLocked = !session.FullControlLocked;
                session.SetFullControl(session.FullControlLocked);
            }
            else if (ctrlDown && !session.FullControlLocked) session.SetFullControl(true);
            if ((Input.GetKeyUp(KeyCode.LeftControl) || Input.GetKeyUp(KeyCode.RightControl)) && !session.FullControlLocked)
                session.SetFullControl(false);
            if (Input.GetKeyDown(KeyCode.Z)) session.Undo();
            if (Input.GetKeyDown(KeyCode.Escape)) table.Cancel();
            if (Input.GetKeyDown(KeyCode.F1)) table.ToggleHelp();
        }

        // ------------------------------------------------------------------
        //  Esc menu
        // ------------------------------------------------------------------

        EscapeMenu escMenu;
        bool typingBefore; // a text field had the keyboard last frame: that Esc only leaves the field

        /// <summary>
        /// Esc everywhere: closes the menu or the online help when open. In a game the table decides (cancel what you
        /// started, close a popup, otherwise the menu: see HandleKeyboard). Elsewhere it opens the menu, unless the
        /// screen uses Esc itself (leaving a text field, the art picker, an open pack, the campaign deck builder).
        /// </summary>
        void HandleEscape()
        {
            bool typing = Typing();
            bool wasTyping = typingBefore;
            typingBefore = typing;
            if (escMenu == null || !Input.GetKeyDown(KeyCode.Escape)) return;
            if (OnlineHelp.IsOpen) { OnlineHelp.Hide(); return; }
            if (escMenu.IsOpen) { escMenu.Close(); return; }
            if (inviteCard != null && inviteCard.Visible) { inviteCard.Close(); return; }
            if (lobbyScreen != null && lobbyScreen.OverlayOpen) // before the table: it already waits behind the lobby
            {
                if (!typing && !wasTyping) lobbyScreen.CloseOverlay(); // the first Esc only leaves a text field
                EscapeMenu.MarkClosed();
                return;
            }
            if (table != null) return;
            if (typing || wasTyping || PrintingPicker.IsOpen || PackOpening.IsOpen) return;
            if (campaignScreen != null && campaignScreen.DeckOpen) return;
            if (menu != null && menu.OverlayOpen) return; // the deck chooser closes itself
            OpenAppMenu();
        }

        static bool Typing()
        {
            var selected = EventSystem.current != null ? EventSystem.current.currentSelectedGameObject : null;
            var field = selected != null ? selected.GetComponent<TMP_InputField>() : null;
            return field != null && field.isFocused;
        }

        /// <summary>In a game (Esc with nothing to cancel, or from the table).</summary>
        void OpenGameMenu()
        {
            if (table == null) return;
            var t = table;
            var items = new List<EscapeMenu.Item>
            {
                new EscapeMenu.Item("Resume", null, EscapeMenu.Kind.Primary),
                new EscapeMenu.Item("Settings", t.ShowSettings),
                new EscapeMenu.Item("Auto-pass", t.ShowAutoPass),
                new EscapeMenu.Item("How to play", t.ToggleHelp),
                new EscapeMenu.Item("Playing online", () => OnlineHelp.Show(canvas.transform)),
            };
            if (t.CanConcede) items.Add(new EscapeMenu.Item("Concede", t.Concede, EscapeMenu.Kind.Danger, "Concede this game?"));
            items.Add(new EscapeMenu.Item("Leave game", t.Leave, EscapeMenu.Kind.Danger,
                session?.GameOver != null ? null : ticketSaved ? "Leave the game? You can rejoin it from the menu." : "Leave the game?"));
            items.Add(new EscapeMenu.Item("Quit MTG Fabric", Quit, EscapeMenu.Kind.Danger, "Quit MTG Fabric?"));
            escMenu.Open("MENU", items);
        }

        /// <summary>On the menus, the campaign map, or a loading screen.</summary>
        void OpenAppMenu()
        {
            var items = new List<EscapeMenu.Item> { new EscapeMenu.Item("Resume", null, EscapeMenu.Kind.Primary) };
            if (statusScreen.gameObject.activeSelf) items.Add(new EscapeMenu.Item("Main menu", ShowMenu));
            if (campaignScreen != null && campaignScreen.Visible)
                items.Add(new EscapeMenu.Item("Leave run", LeaveCampaign, EscapeMenu.Kind.Danger,
                    campaign is Campaign.CampaignHost ? (campaign.Problem == null ? "Close the run for everyone? It's saved."
                          : "Close the paused run? The last changes were not confirmed saved.") : "Leave the run?"));
            items.Add(new EscapeMenu.Item("Playing online", () => OnlineHelp.Show(canvas.transform)));
            bool inSomething = campaign != null || session != null || statusScreen.gameObject.activeSelf;
            items.Add(new EscapeMenu.Item("Quit MTG Fabric", Quit, EscapeMenu.Kind.Danger, inSomething ? "Quit MTG Fabric?" : null));
            escMenu.Open("MENU", items);
        }

        // ------------------------------------------------------------------
        //  Status / error screens
        // ------------------------------------------------------------------

        void ShowStatus(string text)
        {
            statusScreen.gameObject.SetActive(true);
            statusScreen.SetAsLastSibling();
            statusText.text = text;
            statusSpinner.gameObject.SetActive(true);
            Ui.Anchor(statusText.rectTransform, 0.15f, 0.18f, 0.85f, 0.4f);
            Ui.Clear(statusScreen.Find("Buttons"));
        }

        void ShowError(string title, string details)
        {
            ReleaseLaunchSleeve(discard: true);
            Debug.LogError("[MTG Fabric] " + title + ": " + details);
            statusScreen.gameObject.SetActive(true);
            statusScreen.SetAsLastSibling();
            statusText.text = "<b>" + title + "</b>\n\n<size=18><color=#D6CEBF>" + Escape(details) + "</color></size>";
            statusSpinner.gameObject.SetActive(false);
            Ui.Anchor(statusText.rectTransform, 0.15f, 0.18f, 0.85f, 0.74f); // room for the details where the orbit was
            var buttons = statusScreen.Find("Buttons");
            Ui.Clear(buttons);
            Ui.Size(Ui.Primary(Ui.Button(buttons, "Try again", () => StartGame(lastSetup), 20)), 220);
            Ui.Size(Ui.Button(buttons, "Menu", ShowMenu, 18), 200);
            if (server?.LogFilePath != null || Directory.Exists(logDirectory))
                Ui.Size(Ui.Button(buttons, "Open log folder", () => Application.OpenURL("file:///" + logDirectory.Replace('\\', '/')), 18), 200);
            Ui.Size(Ui.Button(buttons, "Quit", Quit, 18), 200);
        }

        static string Escape(string s) => (s ?? "").Replace("<", "<noparse><</noparse>");

        static void Quit()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        // ------------------------------------------------------------------
        //  Setup helpers
        // ------------------------------------------------------------------

        void BuildCanvas()
        {
            var go = new GameObject("Canvas", typeof(RectTransform));
            go.transform.SetParent(transform, false);
            canvas = go.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = go.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            // Wide screens (ultrawide 21:9, 32:9) keep the layout's height and get the extra width as room;
            // narrower ones (16:10, 4:3) keep the width and get extra height. Follows window resizes.
            go.AddComponent<AspectScaler>();
            go.AddComponent<GraphicRaycaster>();
            FpsCounter.Create(transform, Game.Preferences.ShowFps);

            // Keep the message and controls on a quiet surface, separate from the rotating tip.
            var bg = Ui.Panel(canvas.transform, "Status", Color.white);
            bg.sprite = Theme.TableSurface();
            statusScreen = Ui.Stretch(bg.rectTransform);
            var surface = Ui.Panel(statusScreen, "Message surface", new Color(0.035f, 0.045f, 0.04f, 0.88f), false).rectTransform;
            Ui.Anchor(surface, 0.125f, 0.085f, 0.875f, 0.93f);
            var rule = Ui.Panel(surface, "Rule", new Color(Theme.Gold.r, Theme.Gold.g, Theme.Gold.b, 0.50f), false).rectTransform;
            Ui.Anchor(rule, 0.04f, 0.82f, 0.96f, 0.82f);
            rule.sizeDelta = new Vector2(0, 1);
            // Online games: the lobby (seats, decks, ready, the invite) over the waiting screen until the game starts.
            lobbyScreen = new LobbyScreen(canvas.transform, ForgeServerSettings.FindRoot(Application.dataPath),
                () => hosting ? (inviteCode ?? "") : null, LeaveLobby, friends, WhatKeepsFriendsOut);
            inviteCard = new InviteCard(canvas.transform, JoinTable, () => session != null || campaign != null, () => OnlineHelp.Show(canvas.transform));
            var title = Ui.Text(statusScreen, "MTG FABRIC", 50, Theme.Text, TextAlignmentOptions.Center, "Title");
            if (Theme.Display != null) title.font = Theme.Display;
            title.characterSpacing = 12;
            Ui.Anchor(title.rectTransform, 0.1f, 0.78f, 0.9f, 0.9f);
            statusText = Ui.Text(statusScreen, "", 26, Theme.Text, TextAlignmentOptions.Top);
            Ui.Anchor(statusText.rectTransform, 0.15f, 0.18f, 0.85f, 0.4f);
            statusText.overflowMode = TextOverflowModes.Truncate;
            statusSpinner = LoadingOrbit.Create(statusScreen, 150);
            statusSpinner.anchorMin = statusSpinner.anchorMax = new Vector2(0.5f, 0.58f);
            var tip = Ui.Text(statusScreen, "", 19, Theme.Text, TextAlignmentOptions.Center, "Tip");
            Ui.Anchor(tip.rectTransform, 0.12f, 0.012f, 0.88f, 0.072f);
            tip.gameObject.AddComponent<TipCycler>();
            var buttons = Ui.Rect(statusScreen, "Buttons");
            Ui.Anchor(buttons, 0.15f, 0.105f, 0.85f, 0.165f);
            Ui.HRow(buttons, 16, 0, TextAnchor.MiddleCenter);
        }

        static void EnsureCameraAndEventSystem()
        {
            if (Camera.main == null)
            {
                var cam = new GameObject("Main Camera", typeof(Camera)).GetComponent<Camera>();
                cam.tag = "MainCamera";
                cam.clearFlags = CameraClearFlags.SolidColor;
                cam.backgroundColor = Theme.Background;
                DontDestroyOnLoad(cam.gameObject);
            }
            if (FindAnyObjectByType<EventSystem>() == null)
            {
                var es = new GameObject("EventSystem", typeof(EventSystem), typeof(StandaloneInputModule));
                // Our own shortcuts handle Space/Z; without this, Space would also "press" the last clicked button.
                es.GetComponent<EventSystem>().sendNavigationEvents = false;
                DontDestroyOnLoad(es);
            }
        }

        /// <summary>Asks Windows for a free local port, so two copies (or a stuck old server) never collide.</summary>
        static int FreePort()
        {
            var l = new TcpListener(IPAddress.Loopback, 0);
            l.Start();
            int port = ((IPEndPoint)l.LocalEndpoint).Port;
            l.Stop();
            return port;
        }

        void OpenProtocolLog()
        {
            Directory.CreateDirectory(logDirectory);
            string path = Path.Combine(logDirectory, "protocol-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".log");
            lock (protocolLogLock) protocolLog = new StreamWriter(path, false, new UTF8Encoding(false)) { AutoFlush = false };
        }

        // Called from the network threads.
        void WriteProtocolLog(string line)
        {
            lock (protocolLogLock)
            {
                if (protocolLog == null) return;
                protocolLog.Write(DateTime.Now.ToString("HH:mm:ss.fff "));
                protocolLog.WriteLine(Protocol.ProtocolLogSummary.Wire(line));
            }
        }

        // ------------------------------------------------------------------
        //  Campaign: the run between fights (host = authority, friends connected the whole run)
        // ------------------------------------------------------------------

        Campaign.ICampaignSession campaign;
        CampaignScreen campaignScreen;
        PortMapper.Result campaignNet, campaignFightNet;
        volatile bool firewallBlocked;

        /// <summary>Host lobby: one line on whether friends at other houses can get in (null while the router is asked).</summary>
        string CampaignNetStatus()
        {
            var lobby = campaignNet;
            if (lobby == null) return null;
            bool both = lobby.Mapped && campaignFightNet != null && campaignFightNet.Mapped;
            string router = both && lobby.Problem == null
                ? "<color=#4CC38A>●</color> Router: ports " + LobbyPort + "–" + (LobbyPort + 1) + " open"
                : "<color=#E5A04D>●</color> Router: " + (lobby.Problem ?? campaignFightNet?.Problem ?? "port " + (LobbyPort + 1) + " not open") +
                  " Forward TCP " + LobbyPort + "–" + (LobbyPort + 1) + " to this PC, or use Tailscale.";
            string wall = firewallBlocked ? "<color=#E5A04D>●</color> Firewall: not allowed yet" : "<color=#4CC38A>●</color> Firewall: allowed";
            return router + "    " + wall;
        }
        volatile bool campaignNetReady;
        string campaignCode, campaignInvite;
        /// <summary>The run's lobby listens on the usual host port; its fights use the next one.</summary>
        const int LobbyPort = ForgeServerSettings.HostPort;

        static string ContentRoot => Path.Combine(ForgeServerSettings.FindRoot(Application.dataPath), "content");
        static string CampaignSaveDirectory => Path.GetDirectoryName(Campaign.RunStore.DefaultPath);

        // Start on the Campaign page. Host creation joins that in-flight batch.
        // Only unassigned packs are shared across runs, always on the Unity thread.
        readonly List<Campaign.Pack> boosterReserve = new List<Campaign.Pack>();
        bool generatingBoosters;
        Action waitingForBoosters;

        void SupplyBoosters(int count, Action<List<Campaign.Pack>> done)
        {
            void Deliver()
            {
                var batch = boosterReserve.Take(count).ToList();
                boosterReserve.RemoveRange(0, batch.Count);
                done(batch);
            }
            if (boosterReserve.Count > 0)
            {
                if (done != null) Deliver();
                return;
            }
            if (generatingBoosters)
            {
                if (done != null) waitingForBoosters = Deliver;
                return;
            }
            ForgeServerSettings forge;
            try { forge = ForgeServerSettings.CreateDefault(Application.dataPath); }
            catch (InvalidOperationException) { done?.Invoke(null); return; }
            string res = Path.Combine(forge.ForgeGuiDirectory, "res");
            if (done != null) waitingForBoosters = Deliver;
            generatingBoosters = true;
            ForgeTool.Run(forge, "mtgbridge.BoosterPacks", new[] { res, Math.Max(20, count).ToString() }, line => MainThread.Post(() =>
            {
                List<Campaign.Pack> packs = null;
                try
                {
                    var result = Newtonsoft.Json.Linq.JObject.Parse(line ?? "{}");
                    packs = result["packs"]?.Select(p => new Campaign.Pack
                    {
                        set = (string)p["set"], setName = (string)p["name"],
                        cards = p["cards"].ToObject<List<Campaign.PackCard>>(),
                    }).ToList();
                    if (packs == null || packs.Count == 0) Debug.LogWarning("[MTG Fabric] No booster packs: " + line);
                }
                catch (Exception e) { Debug.LogWarning("[MTG Fabric] Booster packs failed: " + e.Message + " " + line); }
                generatingBoosters = false;
                if (packs != null) boosterReserve.AddRange(packs);
                var requested = waitingForBoosters;
                waitingForBoosters = null;
                requested?.Invoke();
            }));
        }

        void HostCampaign(Campaign.RunCheckpoint selected)
        {
            CloseCampaign();
            string name = PlayerPrefs.GetString("PlayerName", "");
            Campaign.CampaignHost host;
            try
            {
                host = Campaign.CampaignHost.OpenSlot(LobbyPort, CampaignSaveDirectory, selected, InviteCode.NewJoinCode(),
                    string.IsNullOrWhiteSpace(name) ? "Host" : name, ContentRoot, PlayerPrefs.GetString("CampaignDifficulty", "Medium"));
            }
            catch (Campaign.CampaignSlotInUseException)
            {
                menu.CampaignHostProblem("Couldn't lock this adventure. Close any other host and check that the save folder is writable, then refresh.");
                return;
            }
            catch (SocketException)
            {
                menu.CampaignHostProblem("Could not open the host port. Close other games and try again.");
                return;
            }
            catch (InvalidDataException)
            {
                menu.CampaignHostProblem("This adventure changed or can no longer be resumed. Choose an available save.");
                return;
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                menu.CampaignHostProblem(selected == null
                    ? "Could not create an adventure save. No existing save was replaced."
                    : "Could not read the selected adventure save.");
                return;
            }
            campaignCode = host.Run.joinCode;
            // Reward choices come from Scryfall (Standard cards); names only, the run stores names.
            host.FindCards = (query, done) => Cards.CardData.Instance.Search(query, found => done(found.Select(c => (Cards.CardData.Front(c.name), c.rarity)).ToList()));
            host.MakePacks = (count, done) => SupplyBoosters(count, packs =>
            {
                if (campaign == host) done(packs);
            });
            // AI allies: Forge rates their cards and picks deck swaps (mtgbridge.AllyUpgrade), a few seconds in the background.
            host.UpgradeAlly = (request, done) =>
            {
                ForgeServerSettings forge;
                try { forge = ForgeServerSettings.CreateDefault(Application.dataPath); }
                catch (InvalidOperationException) { done(null); return; }
                string res = Path.Combine(forge.ForgeGuiDirectory, "res");
                // The request goes in a file: a deck plus a pool is too long for a command line.
                string file = Path.Combine(Application.temporaryCachePath, "ally-upgrade-" + Guid.NewGuid().ToString("N").Substring(0, 8) + ".json");
                try { File.WriteAllText(file, request); }
                catch (IOException e) { Debug.LogWarning("[MTG Fabric] Ally upgrade: can't write " + file + ": " + e.Message); done(null); return; }
                ForgeTool.Run(forge, "mtgbridge.AllyUpgrade", new[] { res, file }, line => MainThread.Post(() =>
                {
                    try { File.Delete(file); } catch (IOException) { }
                    if (line == null || !line.Contains("\"ok\":true")) Debug.LogWarning("[MTG Fabric] Ally upgrade failed: " + line);
                    done(line);
                }));
            };

            campaign = host;
            menu.Hide();
            campaignInvite = null;
            campaignNetReady = false;
            // Ask the router to open the lobby port and the fight port, in the background.
            campaignNet = null;
            campaignFightNet = null;
            string gameExe = Firewall.GameExe, javaExe = ForgeServerSettings.FindJava(ForgeServerSettings.FindRoot(Application.dataPath));
            firewallBlocked = false;
            System.Threading.Tasks.Task.Run(() =>
            {
                firewallBlocked = !Firewall.IsOpen(gameExe, javaExe);
                NetLog.Write("Firewall rules for " + gameExe + " / " + javaExe + ": " + (firewallBlocked ? "missing" : "present"));
                campaignFightNet = PortMapper.Open(LobbyPort + 1);
                campaignNet = PortMapper.Open(LobbyPort);
                campaignNetReady = true;
            });
            campaignScreen = new CampaignScreen(canvas.transform, campaign, ContentRoot, () => campaignInvite, LeaveCampaign)
            {
                NetStatus = CampaignNetStatus,
                FirewallBlocked = () => firewallBlocked,
                FixFirewall = () => System.Threading.Tasks.Task.Run(() => firewallBlocked = !Firewall.Allow(gameExe, javaExe)),
            };
        }

        void JoinCampaign(string hosts, int port, string code, string name)
        {
            CloseCampaign();
            campaignCode = code;
            // The hero id from an earlier join of this run takes the same seat again.
            string heroId = PlayerPrefs.GetString("campaign.hero." + code, "");
            var client = new Campaign.CampaignClient(hosts, port, code, name, heroId.Length > 0 ? heroId : null);
            client.Changed += () => { if (client.MyHeroId != null) PlayerPrefs.SetString("campaign.hero." + code, client.MyHeroId); };
            // The host started a fight: join it with my hero's seat (the fight runs on the host's computer).
            client.FightCall += (fightPort, fightCode) =>
            {
                campaignScreen?.Hide();
                var me = client.Run.Hero(client.MyHeroId);
                JoinGame(client.HostAddress ?? hosts.Split(',')[0], fightPort, fightCode, null, me?.name ?? name, client.MyHeroId);
            };
            campaign = client;
            menu.Hide();
            campaignScreen = new CampaignScreen(canvas.transform, campaign, ContentRoot, () => null, LeaveCampaign);
        }

        void UpdateCampaign()
        {
            if (campaign == null) return;
            if (campaignNetReady)
            {
                campaignNetReady = false;
                try
                {
                    campaignInvite = InviteCode.ForThisPc(LobbyPort, campaignCode, campaignNet?.External);
                    NetLog.Write("Campaign invite generated");
                }
                catch (Exception e) { Debug.LogWarning("[MTG Fabric] Invite code: " + e.Message); }
            }
            campaign.Pump();
            campaignScreen?.Tick();
            if (campaign is Campaign.CampaignHost host && host.Problem == null) HostFights(host);
        }

        int fightNode = -1;          // the node whose fight the host started
        bool fightReported;

        /// <summary>
        /// Host: when the team chose a fight card, start Forge for it (every hero seated, friends told where to
        /// join); when the game ends, hand the result (final life per hero) to the run.
        /// </summary>
        void HostFights(Campaign.CampaignHost host)
        {
            var run = host.Run;
            // (After the chosen card has been shown: the reveal on the campaign screen runs out first.)
            if (run.status == Campaign.RunState.Status.Fight && fightNode != run.position && !(campaignScreen?.Busy ?? false))
            {
                fightNode = run.position;
                fightReported = false;
                var setup = Campaign.CampaignFight.Build(run, ContentRoot, Path.Combine(Application.persistentDataPath, "Campaign", "decks"));
                setup.HostPort = LobbyPort + 1;
                setup.HostClaim = host.MyHeroId;
                setup.JoinCode = campaignCode;
                campaignScreen.Hide();
                StartGame(setup);
                host.AnnounceFight(setup.HostPort, campaignCode);
            }
            var over = session?.GameOver;
            if (over != null && !fightReported && fightNode == run.position)
            {
                fightReported = true;
                var heroes = over.seats.Where(x => x.claim != null).ToList();
                bool won = !over.draw && over.seats.Where(x => x.team != 1).All(x => x.lost);
                host.FightOver(won, heroes.ToDictionary(x => x.claim, x => x.lost ? 0 : x.life));
            }
        }

        /// <summary>After a fight: the table closes and the run's screen comes back.</summary>
        void ReturnToCampaign()
        {
            CleanUp();
            statusScreen.gameObject.SetActive(false);
            campaignScreen?.Show();
        }

        void LeaveCampaign()
        {
            CloseCampaign();
            ShowMenu();
        }

        void CloseCampaign()
        {
            fightNode = -1;
            campaignScreen?.Destroy();
            campaignScreen = null;
            campaign?.Dispose();
            campaign = null;
            var net = campaignNet;
            var fightNet = campaignFightNet;
            campaignNet = null;
            campaignFightNet = null;
            System.Threading.Tasks.Task.Run(() => { PortMapper.Close(net, LobbyPort); PortMapper.Close(fightNet, LobbyPort + 1); });
        }

        // ------------------------------------------------------------------
        //  Rejoin: the seat of the game you're in is saved, so you can come back after leaving, a crash or a restart
        // ------------------------------------------------------------------

        static string RejoinPath => Path.Combine(Application.persistentDataPath, "rejoin.json");
        /// <summary>This game's seat is saved to <see cref="RejoinPath"/> (or it was rejoined from there).</summary>
        bool ticketSaved;
        /// <summary>Connecting with a saved seat: a failure before the board arrives means the game is gone.</summary>
        bool rejoining;
        /// <summary>The engine of a game this PC runs that you left (still going), handed back when you rejoin.</summary>
        ForgeServerProcess keptEngine;

        /// <summary>
        /// Every frame: saves the seat once the game has begun (not Campaign fights: they belong to the run, which has
        /// its own way back), and deletes it when the game is over.
        /// </summary>
        void KeepRejoinTicket()
        {
            if (rejoining && session.State != null) rejoining = false; // back in the game
            if (session.GameOver != null)
            {
                if (ticketSaved)
                {
                    RejoinTicket.Delete(RejoinPath);
                    ticketSaved = false;
                }
                return;
            }
            if (ticketSaved || campaign != null || session.State == null || session.Hello?.token == null) return;
            ticketSaved = true;
            var hello = session.Hello;
            var ticket = new RejoinTicket
            {
                Host = lastHost,
                Port = lastPort,
                Seat = hello.seat,
                Token = hello.token,
                GameId = hello.gameId,
                GameType = hello.gameType,
                LocalEngine = server != null,
                EnginePid = server != null ? hello.enginePid : 0,
                SavedAtUtc = DateTime.UtcNow,
            };
            try { ticket.Save(RejoinPath); }
            catch (Exception e) { Debug.LogWarning("[MTG Fabric] Could not save the seat for rejoining: " + e.Message); }
        }

        /// <summary>The game the menu offers to rejoin, or null (a game this PC ran that has since ended is forgotten).</summary>
        RejoinTicket LoadSavedGame()
        {
            if (keptEngine != null && keptEngine.Status == ServerStatus.Exited) ForgetLeftGame();
            return RejoinTicket.Load(RejoinPath);
        }

        /// <summary>The menu's REJOIN: connect again with the saved seat; the engine re-sends the board and open questions.</summary>
        void RejoinSavedGame()
        {
            var saved = RejoinTicket.Load(RejoinPath);
            if (saved == null) { ShowMenu(); return; }
            var engine = keptEngine;
            keptEngine = null;
            CleanUp();
            menu.Hide();
            lastSetup = null;
            joinMessage = null;
            inviteCode = null;
            waitingText = "Rejoining the game...";
            // A game this PC runs, left in this session: watch its engine again. After a restart the engine runs on
            // its own (no process object), so there is nothing to watch: only the connection.
            server = engine;
            rejoining = true;
            NetLog.Write("Rejoin: " + saved.Describe() + " at " + (saved.LocalEngine ? "this PC" : saved.Host) + ":" + saved.Port);
            Connect(saved.Host, saved.Port, saved.RejoinMessage());
        }

        /// <summary>
        /// Gives the saved game up: a game this PC runs is stopped (the others see it end), a friend's game just keeps
        /// your seat away until its host concedes it. Called by "Forget it" and before any new game starts.
        /// </summary>
        public void ForgetLeftGame()
        {
            var saved = RejoinTicket.Load(RejoinPath);
            if (keptEngine != null)
            {
                keptEngine.Dispose();
                keptEngine = null;
            }
            else saved?.StopLocalEngine(); // left before a restart: stop it by its process id
            RejoinTicket.Delete(RejoinPath);
        }

        /// <summary>Rejoining didn't work: the game ended (the engine said so, or this PC's engine is gone), or can't be reached.</summary>
        void ShowRejoinFailed()
        {
            var saved = RejoinTicket.Load(RejoinPath);
            var why = session.LastError; // the engine answered, but not with this seat: a different (newer) game
            if (why != null || saved == null || saved.LocalEngine)
            {
                ForgetLeftGame();
                ShowStatus("<b>That game has ended</b>\n\n<size=20><color=#D6CEBF>" +
                           Escape(why?.message ?? "It isn't running any more.") + "</color></size>");
                statusSpinner.gameObject.SetActive(false);
                Ui.Size(Ui.Primary(Ui.Button(statusScreen.Find("Buttons"), "Menu", ShowMenu, 20)), 220, 56);
                return;
            }
            ShowStatus("<b>Couldn't reach the game</b>\n\n<size=20><color=#D6CEBF>It may have ended, or the host's PC can't be " +
                       "reached right now. Your seat stays saved.</color></size>");
            statusSpinner.gameObject.SetActive(false);
            var buttons = statusScreen.Find("Buttons");
            Ui.Size(Ui.Primary(Ui.Button(buttons, "Try again", RejoinSavedGame, 20)), 220, 56);
            Ui.Size(Ui.Button(buttons, "Forget it", () => { ForgetLeftGame(); ShowMenu(); }, 18), 200, 56);
            Ui.Size(Ui.Button(buttons, "Menu", ShowMenu, 18), 200, 56);
        }

        /// <summary>On a "lost the connection" screen: a REJOIN button when the seat is saved.</summary>
        void AddRejoinButton()
        {
            if (RejoinTicket.Load(RejoinPath) == null) return;
            var b = Ui.Primary(Ui.Button(statusScreen.Find("Buttons"), "Rejoin", RejoinSavedGame, 18));
            Ui.Size(b, 200);
            b.transform.SetAsFirstSibling();
        }

        void ReleaseLaunchSleeve(bool discard)
        {
            if (launchSleeve == null) return;
            launchSleeve.Dispose();
            launchSleeve = null;
            if (discard) session?.DiscardUnconfirmedLaunchSleeve();
        }

        void CleanUp()
        {
            ReleaseLaunchSleeve(discard: true);
            if (connection?.IsLocalStandard == true)
            {
                connection.Dispose();
                connection = null;
                session = null;
                DisposeTable();
                return; // never retain or stop an unrelated hosted engine, or touch its logs
            }
            // A hosted game's router forwarding is removed again (in the background; it also expires on its own).
            var net = hostNet;
            int port = hostPort;
            hostNet = null;
            inviteCode = null;
            inviteDeadline = 0;
            hosting = false;
            hostGame++; // a router check still running belongs to the old game
            if (net != null && net.Mapped) System.Threading.Tasks.Task.Run(() => PortMapper.Close(net, port));
            connection?.Dispose();
            connection = null;
            if (server != null && ticketSaved && session != null && session.GameOver == null && server.Status == ServerStatus.Ready)
            {
                // Leaving (or quitting) a game this PC runs: the engine keeps the game going for the others, and for
                // you to rejoin from the menu. It stops by itself when the game ends or nobody is connected for 10 min.
                if (keptEngine != null && keptEngine != server) keptEngine.Dispose();
                keptEngine = server;
            }
            else server?.Dispose();
            server = null;
            session = null;
            ticketSaved = false;
            rejoining = false;
            DisposeTable();
            lock (protocolLogLock)
            {
                protocolLog?.Dispose();
                protocolLog = null;
            }
        }

        void DisposeTable()
        {
            if (table != null)
            {
                table.Dispose();
                var t = canvas.transform.Find("Table");
                if (t != null) Destroy(t.gameObject);
                table = null;
            }
        }

        void OnApplicationQuit() => ShutDown();
        void OnDestroy() => ShutDown();

        void ShutDown()
        {
            try { CleanUp(); }
            finally
            {
                // Ordinary cancellation stays nonblocking. At shutdown only, let the reader finish
                // releasing its own Java process and deck snapshots before Unity tears down the runtime.
                if (!LocalStandardChild.WaitForCleanup(localStandardCleanup, 3500))
                    Debug.LogWarning("[MTG Fabric] Local Standard cleanup did not finish before shutdown.");
                CloseCampaign();
            }
        }
    }
}
