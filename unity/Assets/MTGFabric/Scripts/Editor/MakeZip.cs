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
    ///   3. packages everything with its own Java and verifies the archives in dist/releases/&lt;run&gt;,
    /// then opens the dist folder. Steps 2–3 run in the background (a few minutes); the Console shows progress.
    /// </summary>
    public static class MakeZip
    {
        static bool running;

        [MenuItem("MTG Fabric/Make zip for friends", priority = 0)]
        public static void Run() => Make(false);

        /// <summary>
        /// Menu: MTG Fabric ▸ Publish update. Everything "Make zip" does, then tools/publish-update.ps1 puts it on
        /// GitHub (public releases): friends get it from Settings › Updates. Needs the GitHub CLI, signed in.
        /// </summary>
        [MenuItem("MTG Fabric/Publish update", priority = 1)]
        public static void Publish()
        {
            if (!EditorUtility.DisplayDialog("Publish update",
                    "Build, package and upload this version to GitHub? Friends get it from Settings › Updates.", "Publish", "Cancel")) return;
            Make(true);
        }

        static void Make(bool publish)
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
            var run = System.DateTime.UtcNow.ToString("yyyyMMdd-HHmmss", System.Globalization.CultureInfo.InvariantCulture)
                + "-" + System.Diagnostics.Process.GetCurrentProcess().Id;
            var folder = $"'.\\dist\\releases\\{run}'";
            string commands = "& '.\\tools\\build-bridge.ps1'; if ($LASTEXITCODE) { exit $LASTEXITCODE }; "
                + $"& '.\\tools\\package-windows.ps1' -RunId {run}; "
                + $"& '.\\tools\\check-package.ps1' -Dist {folder} -Prepare";
            if (publish) commands += $"; & '.\\tools\\publish-update.ps1' -Dist {folder}";
            BuildBridge.PowerShell(commands, (code, log) =>
            {
                running = false;
                string dist = Path.Combine(BuildBridge.Root, "dist", "releases", run);
                if (code != 0)
                {
                    Debug.LogError("[MTG Fabric] " + (publish ? "Publishing" : "Making the zip") + " FAILED (exit " + code + ").\n" + log);
                    // The reason, right in the dialog (the Console is cleared when Play starts, so it can be gone by then).
                    var tail = (log ?? "").Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0).Reverse().Take(6).Reverse();
                    EditorUtility.DisplayDialog(publish ? "Publish update" : "Make zip for friends",
                        "Something failed:\n\n" + string.Join("\n", tail) + "\n\nThe Console has the full log.", "OK");
                    return;
                }
                if (publish)
                {
                    Debug.Log("[MTG Fabric] Update published.\n" + log);
                    EditorUtility.DisplayDialog("Publish update", "Published. Friends: Settings › Updates › Check.\n\nThe Console has the release links.", "OK");
                    return;
                }
                Debug.Log("[MTG Fabric] Zip ready.\n" + log);
                var zip = new DirectoryInfo(dist).GetFiles("MTG-Fabric-20*.zip").OrderByDescending(f => f.LastWriteTime).FirstOrDefault();
                EditorUtility.DisplayDialog("Make zip for friends",
                    "Ready: " + (zip != null ? zip.Name + $" ({zip.Length / (1024 * 1024)} MB)" : "see the dist folder") +
                    "\n\nSend that file to your friends. They unzip it and run MTG Fabric.exe.", "Open folder");
                EditorUtility.RevealInFinder(zip != null ? zip.FullName : dist);
            });
        }
    }
}
