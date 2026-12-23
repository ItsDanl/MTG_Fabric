using System.Linq;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace MTGFabric.EditorTools
{
    /// <summary>
    /// Builds the Windows game to unity/Builds/Windows/MTG Fabric.exe.
    ///   Menu: MTG Fabric ▸ Build Windows
    ///   Command line: Unity.exe -batchmode -quit -projectPath unity -executeMethod MTGFabric.EditorTools.BuildWindows.Run
    /// For now the build finds Forge and the bridge in this repository (it walks up from its own folder);
    /// a self-contained package with a bundled Java runtime is a Phase 7 task.
    /// </summary>
    public static class BuildWindows
    {
        [MenuItem("MTG Fabric/Build Windows")]
        public static void Run()
        {
            var options = new BuildPlayerOptions
            {
                scenes = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray(),
                // tools/test-copy.ps1 builds under another product name, in its own folder.
                locationPathName = PlayerSettings.productName == "MTG Fabric" ? "Builds/Windows/MTG Fabric.exe" : $"Builds/{PlayerSettings.productName}/{PlayerSettings.productName}.exe",
                target = BuildTarget.StandaloneWindows64,
                options = BuildOptions.None,
            };
            BuildReport report = BuildPipeline.BuildPlayer(options);
            Debug.Log($"[MTG Fabric] Build {report.summary.result}: {report.summary.outputPath} " +
                      $"({report.summary.totalErrors} errors, {report.summary.totalTime.TotalSeconds:F0}s)");
            if (Application.isBatchMode && report.summary.result != BuildResult.Succeeded) EditorApplication.Exit(1);
        }
    }
}
