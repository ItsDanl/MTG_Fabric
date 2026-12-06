using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using UnityEditor;
using Debug = UnityEngine.Debug;

namespace MTGFabric.EditorTools
{
    /// <summary>
    /// Menu: MTG Fabric ▸ Build Java bridge. Runs tools/build-bridge.ps1 (Maven) in the background and prints the
    /// result to the Console, so the Java side can be rebuilt without leaving Unity. Stop Play mode first: a running
    /// game keeps the jar open.
    /// </summary>
    public static class BuildBridge
    {
        /// <summary>The repository folder (the one with tools/, bridge/, unity/).</summary>
        public static string Root => Path.GetFullPath(Path.Combine(UnityEngine.Application.dataPath, "..", ".."));

        [MenuItem("MTG Fabric/Build Java bridge")]
        public static void Run()
        {
            Debug.Log("[MTG Fabric] Building the Java bridge (Maven)...");
            PowerShell("& '.\\tools\\build-bridge.ps1'", (code, log) =>
            {
                if (code == 0) Debug.Log("[MTG Fabric] Java bridge built.\n" + log);
                else Debug.LogError("[MTG Fabric] Java bridge build FAILED (exit " + code + ").\n" + log);
            });
        }

        /// <summary>
        /// Runs PowerShell commands in the repository folder in the background; <paramref name="done"/> gets the exit
        /// code and everything printed, on Unity's main thread.
        /// </summary>
        public static void PowerShell(string commands, Action<int, string> done)
        {
            var output = new StringBuilder();
            var p = new Process
            {
                StartInfo = new ProcessStartInfo("powershell.exe",
                    "-NoProfile -ExecutionPolicy Bypass -Command \"$ErrorActionPreference='Stop'; " + commands.Replace("\"", "\\\"") + "\"")
                {
                    WorkingDirectory = Root,
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                },
            };
            p.OutputDataReceived += (_, e) => { if (e.Data != null) lock (output) output.AppendLine(e.Data); };
            p.ErrorDataReceived += (_, e) => { if (e.Data != null) lock (output) output.AppendLine(e.Data); };
            // Unity's API only works on its main thread: check the process from the editor's update loop.
            EditorApplication.CallbackFunction poll = null;
            poll = () =>
            {
                if (!p.HasExited) return;
                EditorApplication.update -= poll;
                p.WaitForExit(); // flush the last output lines
                string log;
                lock (output) log = output.ToString();
                done(p.ExitCode, log);
            };
            p.Start();
            EditorApplication.update += poll;
            p.BeginOutputReadLine();
            p.BeginErrorReadLine();
        }
    }
}
