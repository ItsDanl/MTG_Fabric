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
        [MenuItem("MTG Fabric/Build Java bridge")]
        public static void Run()
        {
            string root = Path.GetFullPath(Path.Combine(UnityEngine.Application.dataPath, "..", ".."));
            var output = new StringBuilder();
            var p = new Process
            {
                StartInfo = new ProcessStartInfo("powershell.exe",
                    "-NoProfile -ExecutionPolicy Bypass -File \"" + Path.Combine(root, "tools", "build-bridge.ps1") + "\"")
                {
                    WorkingDirectory = root,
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
                if (p.ExitCode == 0) Debug.Log("[MTG Fabric] Java bridge built.\n" + log);
                else Debug.LogError("[MTG Fabric] Java bridge build FAILED (exit " + p.ExitCode + ").\n" + log);
            };
            p.Start();
            EditorApplication.update += poll;
            p.BeginOutputReadLine();
            p.BeginErrorReadLine();
            Debug.Log("[MTG Fabric] Building the Java bridge (Maven)...");
        }
    }
}
