using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace MTGFabric.EditorTools
{
    /// <summary>
    /// One-time project setup that would otherwise need clicks in the Editor. Safe to run again.
    ///   Menu: MTG Fabric ▸ Project Setup
    ///   Command line: Unity.exe -batchmode -projectPath unity -executeMethod MTGFabric.EditorTools.ProjectSetup.Run
    /// It:
    ///   1. imports TextMeshPro's "Essential Resources" (default font + settings) if missing;
    ///   2. creates Assets/MTGFabric/Scenes/Main.unity and makes it the only scene in the build;
    ///   3. sets the player settings (name, windowed 1920×1080, keep running in background).
    /// </summary>
    public static class ProjectSetup
    {
        const string ScenePath = "Assets/MTGFabric/Scenes/Main.unity";
        const string TmpSettingsPath = "Assets/TextMesh Pro/Resources/TMP Settings.asset";
        const string TmpEssentials = "Packages/com.unity.ugui/Package Resources/TMP Essential Resources.unitypackage";

        /// <summary>
        /// Run from the command line WITHOUT -quit: package import finishes asynchronously, so in batch mode
        /// this method exits Unity itself (exit code 0 = OK, 1 = failed) once everything is done.
        /// </summary>
        [MenuItem("MTG Fabric/Project Setup")]
        public static void Run()
        {
            CreateMainScene();
            ConfigurePlayer();
            AssetDatabase.SaveAssets();

            if (File.Exists(TmpSettingsPath))
            {
                Debug.Log("[MTG Fabric] TextMeshPro essentials already present.");
                Finish(true);
                return;
            }
            string full = Path.GetFullPath(TmpEssentials);
            if (!File.Exists(full))
            {
                Debug.LogError("[MTG Fabric] TextMeshPro essentials package not found at " + full);
                Finish(false);
                return;
            }
            AssetDatabase.importPackageCompleted += OnImported;
            AssetDatabase.importPackageFailed += OnImportFailed;
            AssetDatabase.ImportPackage(full, false);
        }

        static void OnImported(string package)
        {
            Unsubscribe();
            AssetDatabase.Refresh();
            bool ok = File.Exists(TmpSettingsPath);
            Debug.Log(ok ? "[MTG Fabric] Imported TextMeshPro essentials." : "[MTG Fabric] Import finished but TMP Settings is missing.");
            Finish(ok);
        }

        static void OnImportFailed(string package, string error)
        {
            Unsubscribe();
            Debug.LogError("[MTG Fabric] TextMeshPro essentials import failed: " + error);
            Finish(false);
        }

        static void Unsubscribe()
        {
            AssetDatabase.importPackageCompleted -= OnImported;
            AssetDatabase.importPackageFailed -= OnImportFailed;
        }

        static void Finish(bool ok)
        {
            Debug.Log("[MTG Fabric] Project setup " + (ok ? "complete." : "FAILED."));
            if (Application.isBatchMode) EditorApplication.Exit(ok ? 0 : 1);
        }

        static void CreateMainScene()
        {
            if (!File.Exists(ScenePath))
            {
                Directory.CreateDirectory(Path.GetDirectoryName(ScenePath));
                // The scene is intentionally almost empty: FabricApp creates itself at startup
                // ([RuntimeInitializeOnLoadMethod]) and builds the UI from code.
                var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                var cam = new GameObject("Main Camera", typeof(Camera), typeof(AudioListener)).GetComponent<Camera>();
                cam.tag = "MainCamera";
                cam.clearFlags = CameraClearFlags.SolidColor;
                cam.backgroundColor = new Color(0.06f, 0.07f, 0.09f);
                EditorSceneManager.SaveScene(scene, ScenePath);
                Debug.Log("[MTG Fabric] Created " + ScenePath);
            }
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };
        }

        static void ConfigurePlayer()
        {
            PlayerSettings.companyName = "MTG Fabric";
            PlayerSettings.productName = "MTG Fabric";
            PlayerSettings.runInBackground = true;
            PlayerSettings.fullScreenMode = FullScreenMode.Windowed;
            PlayerSettings.defaultScreenWidth = 1920;
            PlayerSettings.defaultScreenHeight = 1080;
            PlayerSettings.resizableWindow = true;
        }
    }
}
