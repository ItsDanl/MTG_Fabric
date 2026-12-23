using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using MTGFabric.App;
using MTGFabric.Cards;
using MTGFabric.Engine;
using MTGFabric.Game;
using MTGFabric.UI;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace MTGFabric.Tests
{
    /// <summary>
    /// The menu tour's "@" steps: screens that no button leads to. Online screens use the real app talking to a
    /// pretend host inside this test (loopback only: no engine, no router, no friends).
    /// </summary>
    sealed class MenuStage : IDisposable
    {
        const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;
        const string Hello = "{\"type\":\"hello\",\"protocolVersion\":2,\"lobbyV2\":true,\"gameType\":\"Commander\",\"seat\":2}";
        static FabricApp App => FabricApp.Instance;
        static string RejoinFile => Path.Combine(Application.persistentDataPath, "rejoin.json");
        TcpListener listener;
        TcpClient client;
        Action giveArtBack;

        static object Field(string name) => (typeof(FabricApp).GetField(name, Hidden) ?? throw new MissingFieldException(nameof(FabricApp), name)).GetValue(App);
        static void SetField(string name, object value) =>
            (typeof(FabricApp).GetField(name, Hidden) ?? throw new MissingFieldException(nameof(FabricApp), name)).SetValue(App, value);
        static void Call(string name, params object[] args) =>
            (typeof(FabricApp).GetMethod(name, Hidden) ?? throw new MissingMethodException(nameof(FabricApp), name)).Invoke(App, args);

        /// <summary>A match cut off in an earlier run leaves a seat to rejoin: every screen starts without one.</summary>
        public MenuStage() => RejoinTicket.Delete(RejoinFile);

        public IEnumerator Set(string scene)
        {
            switch (scene)
            {
                case "escape menu": Call("OpenAppMenu"); break;
                case "no card art": HideCardArt(); break;
                case "waiting": yield return Join(); break;
                case "waiting friends":
                    yield return Join();
                    SetField("inviteCode", InviteCode.Encode(new[] { IPAddress.Loopback }, 7777, "TESTER"));
                    SetField("waitingText", "Waiting for 2 friends\nFriends anywhere can join.");
                    Call("ShowWaiting");
                    break;
                case "lobby": yield return Join(Hello, Lobby(you: 2, full: false)); break;
                case "lobby full": yield return Join(Hello, Lobby(you: 2, full: true)); break;
                case "lobby host":
                case "lobby host full":
                    yield return Join(Hello);
                    SetField("inviteCode", InviteCode.Encode(new[] { IPAddress.Loopback }, 7777, "TESTER"));
                    SetField("hosting", true);
                    Send(Lobby(you: 1, full: scene == "lobby host full"));
                    break;
                case "lobby closed":
                    yield return Join(Hello, Lobby(you: 2, full: false));
                    yield return new WaitForSecondsRealtime(0.5f);
                    client.Close();
                    break;
                case "victory": yield return Result("Player 1 (green-omnath)"); break;
                case "defeat": yield return Result("AI 3 (eldrazi-kozilek)"); break;
                case "rejoin":
                    // Nothing answers on this port, so pressing Rejoin shows "Couldn't reach the game".
                    new RejoinTicket { Host = "127.0.0.1", Port = FreePort(), Seat = 1, Token = "tour", GameId = "tour", GameType = "Commander",
                        SavedAtUtc = new DateTime(2026, 1, 1, 17, 0, 0, DateTimeKind.Utc) }.Save(RejoinFile);
                    App.ShowMenu();
                    break;
                case "engine error":
                    LogAssert.Expect(LogType.Error, new Regex("The game couldn't start"));
                    Call("ShowError", "The game couldn't start",
                        "Try again. If it keeps happening, install the game again.", string.Join("\n", Enumerable.Repeat("at forge.example.Startup.run(Startup.java:42)", 12)), false);
                    break;
                case "invite":
                    ((InviteCard)Field("inviteCard")).Open(new Friends.Host { Id = "tour", Name = "Ana", Port = 7777 },
                        new TableInfo { name = "Ana", mode = "Commander", code = "TESTER", open = 2 });
                    break;
                case "invite unreachable":
                    Assert.IsTrue(((InviteCard)Field("inviteCard")).Open(InviteCode.Encode(new[] { IPAddress.Loopback }, FreePort(), "TESTER"), out string error), error);
                    break;
                default: Assert.Fail("MenuStage has no scene called " + scene); break;
            }
        }

        /// <summary>As on a new PC without internet: no picture in memory or on disk, and none can be downloaded.</summary>
        void HideCardArt()
        {
            var images = CardImages.Instance;
            FieldInfo Of(string name) => typeof(CardImages).GetField(name, Hidden) ?? throw new MissingFieldException(nameof(CardImages), name);
            FieldInfo folder = Of("folder"), policy = Of("fetchPolicy");
            object oldFolder = folder.GetValue(images), oldPolicy = policy.GetValue(images);
            var memory = (Dictionary<string, Texture2D>)Of("memory").GetValue(images);
            var pictures = new Dictionary<string, Texture2D>(memory);
            memory.Clear();
            folder.SetValue(images, Path.Combine(Application.persistentDataPath, "NoCardImages")); // never made
            policy.SetValue(images, new CardImagesFetchPolicy(true, "1"));
            giveArtBack = () =>
            {
                folder.SetValue(images, oldFolder);
                policy.SetValue(images, oldPolicy);
                foreach (var p in pictures) memory[p.Key] = p.Value;
            };
        }

        /// <summary>The app joins a pretend host, which then says these lines.</summary>
        IEnumerator Join(params string[] lines)
        {
            listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            var accepted = listener.AcceptTcpClientAsync();
            App.JoinGame("127.0.0.1", ((IPEndPoint)listener.LocalEndpoint).Port, "TESTER", null, "Dan");
            for (float end = Time.realtimeSinceStartup + 10; !accepted.IsCompleted && Time.realtimeSinceStartup < end;) yield return null;
            Assert.IsTrue(accepted.Status == TaskStatus.RanToCompletion, "the app did not connect to the pretend host");
            client = accepted.Result;
            Send(lines);
            yield return null;
        }

        void Send(params string[] lines)
        {
            byte[] bytes = Encoding.UTF8.GetBytes(string.Concat(lines.Select(l => l + "\n")));
            client.GetStream().Write(bytes, 0, bytes.Length);
        }

        static string Lobby(int you, bool full)
        {
            string Seat(int n, string state, string name, string more) =>
                $"{{\"seat\":{n},\"state\":\"{state}\",\"connected\":true,\"name\":\"{name}\"{more}}}";
            const string Omnath = ",\"ready\":true,\"deckState\":\"ok\",\"deckName\":\"Green Omnath\",\"commander\":\"Omnath, Locus of Mana\"";
            // The deck the app itself brings: a clean profile's first one. The strip under the seats shows the same.
            const string Mine = ",\"ready\":true,\"deckState\":\"ok\",\"deckName\":\"Eldrazi Kozilek\",\"commander\":\"Kozilek, the Great Distortion\"";
            return $"{{\"type\":\"lobby\",\"mode\":\"Commander\",\"you\":{you},\"host\":1,\"canStart\":{(full ? "true" : "false")},\"seats\":[" + string.Join(",",
                Seat(1, "player", "Ana", Omnath),
                Seat(2, "player", "Dan", full ? Mine : ",\"deckState\":\"checking\""),
                Seat(3, "ai", "Computer 3", ",\"ai\":true,\"ready\":true,\"deckState\":\"ok\",\"deckName\":\"Eldrazi Kozilek\",\"commander\":\"Kozilek, Butcher of Truth\""),
                full ? Seat(4, "player", "A friend with a very long name", Omnath) : Seat(4, "open", "", "")) + "]}";
        }

        /// <summary>A finished four-player game: the recorded board, then the engine's result.</summary>
        IEnumerator Result(string winner)
        {
            string file = Path.Combine(Application.dataPath, "MTGFabric/Tests/EditMode/Fixtures/crowded-target-prompt.jsonl");
            yield return Join(File.ReadLines(file).Where(l => l.Length > 0).Take(3).ToArray());
            for (float end = Time.realtimeSinceStartup + 15; App.Session?.Me == null && Time.realtimeSinceStartup < end;) yield return null;
            Assert.IsNotNull(App.Session?.Me, "the recorded board did not load");
            Send("{\"type\":\"gameOver\",\"draw\":false,\"winner\":\"" + winner + "\",\"turns\":14,\"seats\":[" + string.Join(",",
                new[] { "Player 1 (green-omnath)", "AI 2 (eldrazi-kozilek)", "AI 3 (eldrazi-kozilek)", "AI 4 (eldrazi-kozilek)" }.Select((name, i) =>
                    $"{{\"name\":\"{name}\",\"team\":0,\"life\":{(name == winner ? 23 : -2 * i)},\"lost\":{(name == winner ? "false" : "true")}}}")) + "]}");
        }

        static int FreePort()
        {
            var probe = new TcpListener(IPAddress.Loopback, 0);
            probe.Start();
            int port = ((IPEndPoint)probe.LocalEndpoint).Port;
            probe.Stop();
            return port;
        }

        /// <summary>Closes what outlives a page: popups on their own layer, the pretend host, the saved seat.</summary>
        public void Dispose()
        {
            giveArtBack?.Invoke();
            (Field("escMenu") as EscapeMenu)?.Close();
            var invite = Field("inviteCard") as InviteCard;
            if (invite?.Visible == true) invite.Close();
            OnlineHelp.Hide();
            PrintingPicker.Close();
            var gallery = GameObject.Find("Printing gallery"); // the editor's own art picker stays open when the page under it changes
            if (gallery != null) UnityEngine.Object.DestroyImmediate(gallery.transform.parent.gameObject);
            App.ShowMenu(); // hangs up first, so the pretend host closing is not a "lost connection"
            client?.Close();
            listener?.Stop();
            RejoinTicket.Delete(RejoinFile);
        }
    }
}
