using System;
using System.IO;
using Newtonsoft.Json;

namespace MTGFabric.Engine
{
    /// <summary>
    /// The seat of the game you're in, saved to disk so you can take it back after leaving, a crash or a restart
    /// (the menu's "Rejoin game"). Written when the game begins, deleted when it ends.
    ///
    /// The <see cref="Token"/> is the secret the engine gave this seat in its hello; sending it back in a
    /// {"type":"rejoin"} message proves the seat is yours. Only one game is remembered: the latest.
    ///
    /// Plain data with no Unity types, so EditMode tests can use it. The app passes the file path
    /// (<c>Application.persistentDataPath/rejoin.json</c>).
    /// </summary>
    public sealed class RejoinTicket
    {
        /// <summary>The address(es) to connect to: "127.0.0.1" for a game this PC runs, else the host's addresses.</summary>
        public string Host;
        public int Port;
        public int Seat;
        public string Token;
        /// <summary>Names the game (from hello); a newer game on the same port is a different game.</summary>
        public string GameId;
        /// <summary>"Commander", "Overlord", ... (from hello), shown on the Rejoin button.</summary>
        public string GameType;
        /// <summary>This PC runs the game's engine (it was the host, or a game against the AI).</summary>
        public bool LocalEngine;
        /// <summary>The engine's process id, when <see cref="LocalEngine"/>: lets a restarted app stop a game it left.</summary>
        public int EnginePid;
        /// <summary>When the game began (UTC). Also used to make sure <see cref="EnginePid"/> wasn't reused by another program.</summary>
        public DateTime SavedAtUtc;

        /// <summary>The message that takes this seat back (the first line on a new connection).</summary>
        public string RejoinMessage() =>
            new Newtonsoft.Json.Linq.JObject { ["type"] = "rejoin", ["seat"] = Seat, ["token"] = Token }
                .ToString(Formatting.None);

        /// <summary>What the menu says about it, e.g. "Commander · started 14:05".</summary>
        public string Describe() =>
            (string.IsNullOrEmpty(GameType) ? "Game" : GameType) + " · started " + SavedAtUtc.ToLocalTime().ToString("HH:mm");

        /// <summary>Usable at all: has somewhere to connect to and the seat's secret.</summary>
        public bool IsValid => !string.IsNullOrEmpty(Host) && Port > 0 && !string.IsNullOrEmpty(Token);

        public void Save(string path)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            // Write to a temporary file first, then swap it in: a crash mid-write never leaves half a file.
            string temp = path + ".tmp";
            File.WriteAllText(temp, JsonConvert.SerializeObject(this, Formatting.Indented));
            if (File.Exists(path)) File.Delete(path);
            File.Move(temp, path);
        }

        /// <summary>The saved seat, or null if there is none (or the file is unreadable, which is treated as none).</summary>
        public static RejoinTicket Load(string path)
        {
            try
            {
                if (!File.Exists(path)) return null;
                var t = JsonConvert.DeserializeObject<RejoinTicket>(File.ReadAllText(path));
                return t != null && t.IsValid ? t : null;
            }
            catch (Exception) { return null; }
        }

        public static void Delete(string path)
        {
            try { if (File.Exists(path)) File.Delete(path); }
            catch (Exception) { /* in use or read-only: it's checked again before use */ }
        }

        /// <summary>
        /// Stops the engine of a game this PC ran and the player gave up (a new game started, or "Forget").
        /// Only kills the process if it is still Java and started before the ticket was saved, so a reused
        /// process id never hits another program. Returns true if something was stopped.
        /// </summary>
        public bool StopLocalEngine()
        {
            if (!LocalEngine || EnginePid <= 0) return false;
            try
            {
                var p = System.Diagnostics.Process.GetProcessById(EnginePid);
                string name = p.ProcessName.ToLowerInvariant();
                if (name != "java" && name != "javaw") return false;
                if (p.StartTime.ToUniversalTime() > SavedAtUtc) return false;
                p.Kill();
                p.WaitForExit(3000);
                return true;
            }
            catch (Exception) { return false; } // already gone, or not ours to stop
        }
    }
}
