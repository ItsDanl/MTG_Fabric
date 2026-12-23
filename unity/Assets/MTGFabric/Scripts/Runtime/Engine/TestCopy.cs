using System;
using System.IO;
using UnityEngine;

namespace MTGFabric.Engine
{
    /// <summary>
    /// A test copy (tools/test-copy.ps1) is this game under another product name, so Unity already gives it its own
    /// settings, decks, saves and logs. This keeps the rest apart too: Forge's own folder, the invite links and the
    /// firewall rules stay with the installed game.
    /// </summary>
    public static class TestCopy
    {
        public const string InstalledName = "MTG Fabric";
        /// <summary>Set once at startup (Unity only gives the name on its main thread; the firewall check runs on others).</summary>
        public static bool On { get; private set; }

        public static void Start()
        {
            On = !Application.isEditor && Application.productName != InstalledName;
            if (!On) return;
            // Forge keeps its preferences, replays and achievements under these two; every Java program we start inherits them.
            foreach (string name in new[] { "APPDATA", "LOCALAPPDATA" })
                Environment.SetEnvironmentVariable(name, Directory.CreateDirectory(Path.Combine(Application.persistentDataPath, "Engine", name)).FullName);
        }
    }
}
