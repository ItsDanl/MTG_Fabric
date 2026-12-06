using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace MTGFabric.EditorTools
{
    /// <summary>
    /// Menu: MTG Fabric ▸ Make zip for friends. One click for the whole release:
    ///   1. builds the Windows game (unity/Builds/Windows),
    ///   2. builds the Java bridge (tools/build-bridge.ps1),
    ///   3. packages everything with its own Java (tools/package-windows.ps1) into dist/MTG-Fabric-&lt;date&gt;.zip,
    /// then opens the dist folder. Steps 2–3 run in the background (a few minutes); the Console shows progress.
    /// </summary>
    public static class MakeZip
    {
        static bool running;

        [MenuItem("MTG Fabric/Make zip for friends", priority = 0)]
        public static void Run()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                EditorUtility.DisplayDialog("Make zip for friends", "Stop Play mode first (a running game keeps the engine files open).", "OK");
                return;
            }
            if (running) { Debug.Log("[MTG Fabric] The zip is already being made."); return; }

            Debug.Log("[MTG Fabric] Zip 1/3: building the Windows game...");
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray(),
                locationPathName = "Builds/Windows/MTG Fabric.exe",
                target = BuildTarget.StandaloneWindows64,
                options = BuildOptions.None,
            });
            if (report.summary.result != BuildResult.Succeeded)
            {
                EditorUtility.DisplayDialog("Make zip for friends", "The Windows build failed: see the Console.", "OK");
                return;
            }

            running = true;
            Debug.Log("[MTG Fabric] Zip 2/3 and 3/3: Java bridge, then packaging (a few minutes; Unity stays usable)...");
            BuildBridge.PowerShell("& '.\\tools\\build-bridge.ps1'; if ($LASTEXITCODE) { exit $LASTEXITCODE }; & '.\\tools\\package-windows.ps1'", (code, log) =>
            {
                running = false;
                string dist = Path.Combine(BuildBridge.Root, "dist");
                if (code != 0)
                {
                    Debug.LogError("[MTG Fabric] Making the zip FAILED (exit " + code + ").\n" + log);
                    EditorUtility.DisplayDialog("Make zip for friends", "Something failed: the Console has the details.", "OK");
                    return;
                }
                Debug.Log("[MTG Fabric] Zip ready.\n" + log);
                var zip = new DirectoryInfo(dist).GetFiles("MTG-Fabric-*.zip").OrderByDescending(f => f.LastWriteTime).FirstOrDefault();
                EditorUtility.DisplayDialog("Make zip for friends",
                    "Ready: " + (zip != null ? zip.Name + $" ({zip.Length / (1024 * 1024)} MB)" : "see the dist folder") +
                    "\n\nSend that file to your friends. They unzip it and run MTG Fabric.exe.", "Open folder");
                EditorUtility.RevealInFinder(zip != null ? zip.FullName : dist);
            });
        }
    }
}
