using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace MTGFabric.Engine
{
    /// <summary>
    /// Everything needed to start the Java bridge (mtgbridge.human.HumanGameServer).
    ///
    /// Development layout (this repo):
    ///   &lt;repo&gt;/bridge/target/mtg-bridge.jar   built with `mvn -f bridge/pom.xml package`
    ///   &lt;repo&gt;/vendor/forge/forge-gui         Forge's data (cards, editions, AI profiles...)
    ///   &lt;repo&gt;/content/custom_cards           our custom cards; the server reads them relative to its working directory
    /// The server is started with the repo root as its working directory.
    /// A packaged build will ship these next to the game with a bundled Java runtime (Phase 7).
    /// </summary>
    [Serializable]
    public sealed class ForgeServerSettings
    {
        public string RootDirectory;
        public string JavaExecutable;
        public string BridgeJar;
        public string ForgeGuiDirectory;
        public int HumanSeats = 1;
        public List<string> DeckFiles = new List<string>();
        /// <summary>When set, the server reads the game (mode, seats, teams, emblems) from this JSON file instead.</summary>
        public string ConfigFile;
        /// <summary>Network address to listen on: null = this computer only; "0.0.0.0" = accept friends (hosting).</summary>
        public string Bind;
        /// <summary>Join code remote players must send (hosting).</summary>
        public string JoinCode;

        /// <summary>The port friends connect to when you host (fixed, so it can be shared and forwarded).</summary>
        public const int HostPort = 7777;
        public string MainClass = "mtgbridge.human.HumanGameServer";
        /// <summary>Generous on purpose: on a slow disk (antivirus scanning Forge's card files) startup can take minutes.</summary>
        public int StartupTimeoutSeconds = 300;
        public string MaxHeap = "3g";

        /// <summary>Marker file of a packaged game: &lt;game folder&gt;/engine/package.txt (written by tools/package-windows.ps1).</summary>
        public const string PackageMarker = "package.txt";

        /// <summary>
        /// Finds the repo root by walking up from <paramref name="startDirectory"/> (usually Application.dataPath)
        /// until a folder contains bridge/pom.xml. The MTGFABRIC_HOME environment variable overrides this.
        /// A packaged game (the zip for friends) has an "engine" folder next to the .exe laid out like the repo
        /// (bridge/target, bridge/test-decks, build/forge-gui, content, plus runtime = a bundled Java): that folder is the root.
        /// </summary>
        public static string FindRoot(string startDirectory)
        {
            string env = Environment.GetEnvironmentVariable("MTGFABRIC_HOME");
            if (!string.IsNullOrEmpty(env) && Directory.Exists(env)) return Path.GetFullPath(env);

            var dir = new DirectoryInfo(startDirectory);
            while (dir != null)
            {
                if (File.Exists(Path.Combine(dir.FullName, "bridge", "pom.xml"))) return dir.FullName;
                string engine = Path.Combine(dir.FullName, "engine");
                if (File.Exists(Path.Combine(engine, PackageMarker))) return engine;
                dir = dir.Parent;
            }
            return null;
        }

        /// <summary>
        /// Java to use: MTGFABRIC_JAVA, then the packaged game's own runtime (root\runtime\bin\java.exe),
        /// then JAVA_HOME\bin\java.exe, then "java" from PATH. Forge needs Java 17 or newer (tested with 25).
        /// </summary>
        public static string FindJava(string root = null)
        {
            string env = Environment.GetEnvironmentVariable("MTGFABRIC_JAVA");
            if (!string.IsNullOrEmpty(env) && File.Exists(env)) return env;
            if (root != null)
            {
                string bundled = Path.Combine(root, "runtime", "bin", "java.exe");
                if (File.Exists(bundled)) return bundled;
            }
            string home = Environment.GetEnvironmentVariable("JAVA_HOME");
            if (!string.IsNullOrEmpty(home))
            {
                string exe = Path.Combine(home, "bin", "java.exe");
                if (File.Exists(exe)) return exe;
                exe = Path.Combine(home, "bin", "java");
                if (File.Exists(exe)) return exe;
            }
            return "java";
        }

        /// <summary>
        /// Forge's data folder: build/forge-gui (made by tools/make-forge-runtime.ps1, cards in one fast zip) when it
        /// exists, else vendor/forge/forge-gui (34,000 loose card files: slow to open when antivirus checks each one).
        /// </summary>
        public static string FindForgeGui(string root)
        {
            string runtime = Path.Combine(root, "build", "forge-gui");
            if (File.Exists(Path.Combine(runtime, "res", "cardsfolder", "cardsfolder.zip"))) return runtime;
            return Path.Combine(root, "vendor", "forge", "forge-gui");
        }

        /// <summary>True when the slow layout (loose card files) is in use.</summary>
        public bool UsesLooseCardFiles => ForgeGuiDirectory != null &&
            !File.Exists(Path.Combine(ForgeGuiDirectory, "res", "cardsfolder", "cardsfolder.zip"));

        /// <summary>
        /// Default dev settings: 1 human (first deck) vs AI, using the repo's test decks.
        /// MTGFABRIC_DECKS (deck files separated by ';', relative to the repo root) overrides the decks.
        /// </summary>
        public static ForgeServerSettings CreateDefault(string startDirectory)
        {
            string root = FindRoot(startDirectory);
            if (root == null)
                throw new InvalidOperationException(
                    "Could not find the MTG Fabric folder (one containing bridge/pom.xml) above " + startDirectory +
                    ". Set the MTGFABRIC_HOME environment variable to the repository folder.");
            var decks = new List<string>
            {
                Path.Combine(root, "bridge", "test-decks", "green-omnath.txt"),
                Path.Combine(root, "bridge", "test-decks", "eldrazi-kozilek.txt"),
            };
            string envDecks = Environment.GetEnvironmentVariable("MTGFABRIC_DECKS");
            if (!string.IsNullOrEmpty(envDecks))
                decks = envDecks.Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries)
                    .Select(d => Path.Combine(root, d.Trim())).ToList();
            return new ForgeServerSettings
            {
                RootDirectory = root,
                JavaExecutable = FindJava(root),
                BridgeJar = Path.Combine(root, "bridge", "target", "mtg-bridge.jar"),
                ForgeGuiDirectory = FindForgeGui(root),
                HumanSeats = 1,
                DeckFiles = decks,
            };
        }

        /// <summary>Returns a list of problems that would stop the server from starting (empty = OK).</summary>
        public List<string> Validate()
        {
            var problems = new List<string>();
            if (!File.Exists(BridgeJar))
                problems.Add("Bridge jar not found: " + BridgeJar + "\nBuild it with:  mvn -f bridge/pom.xml package");
            if (!Directory.Exists(Path.Combine(ForgeGuiDirectory ?? "", "res")))
                problems.Add("Forge data not found: " + ForgeGuiDirectory + "\\res\nSee docs/HANDOFF.md (B1) to download Forge.");
            // With a game file (every menu game) the seats are in it, and friends bring their own decks over the
            // network: only this PC's deck files are listed here, so an online game with one friend has just one.
            // The bridge checks the seats itself ("A game needs at least two seats").
            if (ConfigFile == null && DeckFiles.Count < 2) problems.Add("At least two decks are needed.");
            foreach (string d in DeckFiles)
                if (d != null && !File.Exists(d)) problems.Add("Deck file not found: " + d);
            if (ConfigFile == null && (HumanSeats < 1 || HumanSeats > DeckFiles.Count))
                problems.Add("Human seats must be between 1 and the number of decks.");
            return problems;
        }
    }
}
