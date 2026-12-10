using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using UnityEngine;

namespace MTGFabric.Engine
{
    /// <summary>
    /// Makes crashes on friends' PCs diagnosable:
    ///  - writes a header (versions, Windows, graphics card, memory) at the top of Unity's Player.log;
    ///  - copies every error and exception (with its stack trace) to Logs/errors-&lt;date&gt;.log;
    ///  - notices when the last run didn't close normally (a crash, or the window was killed): a marker file is
    ///    written at startup and removed on a normal quit, so if it's still there next time, the last run crashed;
    ///  - <see cref="Collect"/> zips all logs onto the Desktop (the same as "Collect logs.cmd" in the game folder,
    ///    which also works when the game can't start at all).
    /// Never throws.
    /// </summary>
    public static class CrashLog
    {
        static string folder;
        static readonly object gate = new object();
        static int written;
        const int MaxPerRun = 300; // a looping error shouldn't fill the disk

        /// <summary>When the last run ended without a normal quit; null if it closed normally.</summary>
        public static string LastRunCrashed { get; private set; }

        /// <summary>Where Unity writes Player.log (and our Logs folder).</summary>
        public static string DataFolder => Application.persistentDataPath;

        public static void Start(string logFolder)
        {
            try
            {
                folder = logFolder;
                Directory.CreateDirectory(folder);
                string marker = Path.Combine(folder, "running.txt");
                if (File.Exists(marker))
                {
                    LastRunCrashed = File.ReadAllText(marker).Trim();
                    Append("unexpected-exits.log", "The run started " + LastRunCrashed + " didn't close normally (crash, killed, or a second copy of the game was open).");
                }
                File.WriteAllText(marker, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + " (game " + Updater.GameVersion + ")");
                Application.quitting += () => { try { File.Delete(marker); } catch (Exception) { } };
                Application.logMessageReceivedThreaded += OnLog;

                Debug.Log("MTG Fabric " + Updater.GameVersion + " / engine " + Updater.EngineVersion +
                          " | " + SystemInfo.operatingSystem + " | " + SystemInfo.graphicsDeviceName + " (" + SystemInfo.graphicsDeviceType +
                          ", " + SystemInfo.graphicsMemorySize + " MB) | RAM " + SystemInfo.systemMemorySize + " MB | " + SystemInfo.processorType +
                          (LastRunCrashed != null ? " | LAST RUN DID NOT CLOSE NORMALLY (" + LastRunCrashed + ")" : ""));
            }
            catch (Exception) { }
        }

        static void OnLog(string message, string stack, LogType type)
        {
            if (type != LogType.Exception && type != LogType.Error && type != LogType.Assert) return;
            if (written >= MaxPerRun) return;
            written++;
            Append("errors-" + DateTime.Now.ToString("yyyyMMdd") + ".log",
                type + ": " + message + (string.IsNullOrEmpty(stack) ? "" : Environment.NewLine + stack.TrimEnd()));
        }

        static void Append(string file, string text)
        {
            try
            {
                if (folder == null) return;
                lock (gate)
                    File.AppendAllText(Path.Combine(folder, file), DateTime.Now.ToString("HH:mm:ss.fff") + "  " + text + Environment.NewLine);
            }
            catch (Exception) { }
        }

        /// <summary>
        /// Zips Player.log, Player-prev.log, the Logs folder (newest 40 files), Unity's newest crash reports and Java's
        /// hs_err files onto the Desktop. Returns the zip's path, or throws with a message to show.
        /// </summary>
        public static string Collect()
        {
            var files = new List<(string path, string name)>();
            foreach (string f in new[] { "Player.log", "Player-prev.log" })
                files.Add((Path.Combine(DataFolder, f), f));
            if (folder != null && Directory.Exists(folder))
                foreach (var f in new DirectoryInfo(folder).GetFiles().OrderByDescending(f => f.LastWriteTime).Take(40))
                    files.Add((f.FullName, "Logs/" + f.Name));
            string crashes = Path.Combine(Path.GetTempPath(), Application.companyName, Application.productName, "Crashes");
            if (Directory.Exists(crashes))
                foreach (var d in new DirectoryInfo(crashes).GetDirectories().OrderByDescending(d => d.LastWriteTime).Take(3))
                    foreach (var f in d.GetFiles()) files.Add((f.FullName, "Crashes/" + d.Name + "/" + f.Name));
            string install = Updater.InstallFolder;
            if (install != null)
            {
                foreach (string dir in new[] { install, Path.Combine(install, "engine") })
                    if (Directory.Exists(dir))
                        foreach (string f in Directory.GetFiles(dir, "hs_err_pid*.log")) files.Add((f, Path.GetFileName(f)));
                files.Add((Path.Combine(install, "version.json"), "version.json"));
            }

            string desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
            string zip = Path.Combine(desktop, "MTG Fabric logs " + DateTime.Now.ToString("yyyy-MM-dd_HHmm") + ".zip");
            using (var stream = File.Create(zip))
            using (var archive = new ZipArchive(stream, ZipArchiveMode.Create))
            {
                foreach (var (path, name) in files)
                {
                    if (!File.Exists(path)) continue;
                    try
                    {
                        // Player.log is open (we're writing it): read it with sharing allowed.
                        using (var from = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                        using (var to = archive.CreateEntry(name).Open())
                            from.CopyTo(to);
                    }
                    catch (Exception) { }
                }
                using (var w = new StreamWriter(archive.CreateEntry("system.txt").Open()))
                {
                    w.WriteLine("Collected: " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + " (from the game)");
                    w.WriteLine("Game " + Updater.GameVersion + ", engine " + Updater.EngineVersion + ", folder " + (install ?? "editor"));
                    w.WriteLine("OS: " + SystemInfo.operatingSystem);
                    w.WriteLine("Graphics: " + SystemInfo.graphicsDeviceName + " (" + SystemInfo.graphicsDeviceType + " " + SystemInfo.graphicsDeviceVersion + ", " + SystemInfo.graphicsMemorySize + " MB)");
                    w.WriteLine("CPU: " + SystemInfo.processorType + ", RAM " + SystemInfo.systemMemorySize + " MB");
                    w.WriteLine("Screen: " + Screen.width + "x" + Screen.height + (Screen.fullScreen ? " full screen" : " window"));
                    if (LastRunCrashed != null) w.WriteLine("Last run did not close normally: " + LastRunCrashed);
                }
            }
            return zip;
        }
    }
}
