using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using MTGFabric.Engine;
using MTGFabric.Game;
using MTGFabric.UI;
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
        GameSession session;
        TableScreen table;
        Canvas canvas;
        RectTransform statusScreen;
        TextMeshProUGUI statusText;
        StreamWriter protocolLog;
        readonly object protocolLogLock = new object();
        string logDirectory;
        bool connectStarted;
        MenuScreen menu;
        GameSetup lastSetup;

        /// <summary>The running app (null before startup). Used by PlayMode tests and debug tools.</summary>
        public static FabricApp Instance { get; private set; }
        /// <summary>The current game, built from Forge's messages (null until connected).</summary>
        public GameSession Session => session;
        public ForgeServerProcess Server => server;
        /// <summary>True once the UI (menu) exists and games can be started.</summary>
        public bool IsReady => menu != null;

        void Awake() => Instance = this;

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
            Application.targetFrameRate = 60;
            Application.runInBackground = true; // keep talking to Forge while the window is unfocused
            logDirectory = Path.Combine(Application.persistentDataPath, "Logs");
            EnsureCameraAndEventSystem();
            BuildCanvas();
            menu = new MenuScreen(canvas.transform, ForgeServerSettings.FindRoot(Application.dataPath), StartGame);
            ShowMenu();
        }

        /// <summary>Stops any running game and returns to the start menu.</summary>
        public void ShowMenu()
        {
            CleanUp();
            statusScreen.gameObject.SetActive(false);
            menu.Show();
        }

        /// <summary>
        /// Stops any running game and Forge server, then starts a new one.
        /// Deck files: yours first, then the AI opponents. null = the default test decks (or MTGFABRIC_DECKS).
        /// </summary>
        public void StartGame(GameSetup setup = null)
        {
            CleanUp();
            menu.Hide();
            lastSetup = setup;
            connectStarted = false;
            ShowStatus("Starting the Forge rules engine...\n<size=16><color=#8A93A6>Loading about 34,000 cards takes 5–15 seconds.</color></size>");
            try
            {
                settings = ForgeServerSettings.CreateDefault(Application.dataPath);
                if (setup != null)
                {
                    settings.DeckFiles = setup.DeckFiles.ToList();
                    settings.ConfigFile = setup.Save(Path.Combine(Application.persistentDataPath, "Games"));
                }
            }
            catch (InvalidOperationException e)
            {
                ShowError("Setup problem", e.Message);
                return;
            }

            int port = FreePort();
            server = new ForgeServerProcess();
            server.Start(settings, port, logDirectory);
            Debug.Log($"[MTG Fabric] Forge server starting on port {port}. Log: {server.LogFilePath}");
        }

        void Update()
        {
            if (server == null) return;

            switch (server.Status)
            {
                case ServerStatus.FailedToStart:
                    if (statusScreen.gameObject.activeSelf && !statusText.text.StartsWith("<b>"))
                        ShowError("The Forge rules engine could not start", server.FailureReason + "\n\n" + server.Tail);
                    return;
                case ServerStatus.Starting:
                    server.CheckStartupTimeout(settings.StartupTimeoutSeconds);
                    return;
                case ServerStatus.Ready when !connectStarted:
                    Connect();
                    break;
                case ServerStatus.Exited when session == null || (session.GameOver == null && session.FatalError == null):
                    ShowError("The Forge rules engine stopped", "Exit code " + server.ExitCode + ".\n\n" + server.Tail);
                    server = null;
                    return;
            }

            if (session != null)
            {
                session.Pump();
                if (session.State != null && statusScreen.gameObject.activeSelf && session.FatalError == null)
                    statusScreen.gameObject.SetActive(false);
                if (session.FatalError != null && session.GameOver == null && !statusScreen.gameObject.activeSelf)
                    ShowError("Lost the game connection", session.FatalError + "\n\nServer log:\n" + server?.Tail);
                table?.Tick();
                HandleKeyboard();
            }
        }

        void Connect()
        {
            connectStarted = true;
            ShowStatus("Connecting to Forge...");
            OpenProtocolLog();
            connection = new ForgeConnection { RawLog = WriteProtocolLog };
            session = new GameSession(connection);
            session.Log += m => Debug.Log("[MTG Fabric] " + m);
            table = new TableScreen(canvas.transform, session, ShowMenu);
            statusScreen.SetAsLastSibling();
            connection.ConnectAsync("127.0.0.1", server.Port);
        }

        void HandleKeyboard()
        {
            if (table == null || table.RequestOpen) return;
            if (EventSystem.current != null && EventSystem.current.currentSelectedGameObject != null &&
                EventSystem.current.currentSelectedGameObject.GetComponent<TMP_InputField>() != null) return;
            bool shift = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
            bool enter = Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter);
            if (enter && shift) session.PassUntilEndOfTurn();
            else if ((enter || Input.GetKeyDown(KeyCode.Space)) && session.Buttons.ok.enabled) session.PressOk();
            if (Input.GetKeyDown(KeyCode.LeftControl) || Input.GetKeyDown(KeyCode.RightControl))
                session.SetFullControl(!session.FullControl);
            if (Input.GetKeyDown(KeyCode.Z)) session.Undo();
        }

        // ------------------------------------------------------------------
        //  Status / error screens
        // ------------------------------------------------------------------

        void ShowStatus(string text)
        {
            statusScreen.gameObject.SetActive(true);
            statusScreen.SetAsLastSibling();
            statusText.text = text;
            Ui.Clear(statusScreen.Find("Buttons"));
        }

        void ShowError(string title, string details)
        {
            Debug.LogError("[MTG Fabric] " + title + ": " + details);
            statusScreen.gameObject.SetActive(true);
            statusScreen.SetAsLastSibling();
            statusText.text = "<b>" + title + "</b>\n\n<size=15><color=#C9CED8>" + Escape(details) + "</color></size>";
            var buttons = statusScreen.Find("Buttons");
            Ui.Clear(buttons);
            Ui.Size(Ui.Button(buttons, "Try again", () => StartGame(lastSetup), 18), 200);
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
            scaler.matchWidthOrHeight = 0.5f;
            go.AddComponent<GraphicRaycaster>();

            var bg = Ui.Panel(canvas.transform, "Status", Theme.Background);
            statusScreen = Ui.Stretch(bg.rectTransform);
            statusText = Ui.Text(statusScreen, "", 26, Theme.Text, TextAlignmentOptions.Center);
            Ui.Anchor(statusText.rectTransform, 0.15f, 0.2f, 0.85f, 0.85f);
            statusText.overflowMode = TextOverflowModes.Truncate;
            var buttons = Ui.Rect(statusScreen, "Buttons");
            Ui.Anchor(buttons, 0.2f, 0.08f, 0.8f, 0.16f);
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
                protocolLog.WriteLine(line);
            }
        }

        void CleanUp()
        {
            connection?.Dispose();
            connection = null;
            server?.Dispose();
            server = null;
            session = null;
            if (table != null)
            {
                var t = canvas.transform.Find("Table");
                if (t != null) Destroy(t.gameObject);
                table = null;
            }
            lock (protocolLogLock)
            {
                protocolLog?.Dispose();
                protocolLog = null;
            }
        }

        void OnApplicationQuit() => CleanUp();
        void OnDestroy() => CleanUp();
    }
}
