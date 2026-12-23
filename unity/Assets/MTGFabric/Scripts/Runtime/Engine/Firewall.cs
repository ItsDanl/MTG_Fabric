using System;
using System.Diagnostics;
using System.IO;

namespace MTGFabric.Engine
{
    /// <summary>
    /// Windows Firewall: friends at other houses can only reach a hosted game if Windows lets the game (lobby) and
    /// its Java engine (fights) accept connections. Windows asks once per program path, and every new zip is a new
    /// path, so the prompt is easy to miss or answer "private networks only". This checks for our own rules and
    /// adds them (one admin prompt) for the current paths, on every network type, inbound TCP only.
    /// </summary>
    public static class Firewall
    {
        static string GameRule => TestCopy.On ? "MTG Fabric Test (game)" : "MTG Fabric (game)";
        static string JavaRule => TestCopy.On ? "MTG Fabric Test (engine)" : "MTG Fabric (engine)";

        /// <summary>True when our rules exist for exactly these program paths (false if unsure or not Windows).</summary>
        public static bool IsOpen(string gameExe, string javaExe)
        {
            if (Environment.OSVersion.Platform != PlatformID.Win32NT) return true;
            return RuleFor(GameRule, gameExe) && RuleFor(JavaRule, javaExe);
        }

        static bool RuleFor(string name, string program)
        {
            try
            {
                var p = Process.Start(new ProcessStartInfo("netsh", $"advfirewall firewall show rule name=\"{name}\" verbose")
                {
                    UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true,
                });
                string text = p.StandardOutput.ReadToEnd();
                p.WaitForExit(5000);
                return text.IndexOf(Path.GetFullPath(program), StringComparison.OrdinalIgnoreCase) >= 0;
            }
            catch (Exception) { return false; }
        }

        /// <summary>Replaces our two rules with ones for these paths. Shows Windows' admin prompt; false if declined.</summary>
        public static bool Allow(string gameExe, string javaExe)
        {
            string Rule(string name, string program) =>
                $"netsh advfirewall firewall delete rule name=\"{name}\" >nul & " +
                $"netsh advfirewall firewall add rule name=\"{name}\" dir=in action=allow protocol=TCP program=\"{Path.GetFullPath(program)}\" enable=yes profile=any";
            try
            {
                var p = Process.Start(new ProcessStartInfo("cmd.exe", "/c " + Rule(GameRule, gameExe) + " & " + Rule(JavaRule, javaExe))
                {
                    UseShellExecute = true, Verb = "runas", WindowStyle = ProcessWindowStyle.Hidden,
                });
                p.WaitForExit(15000);
                bool ok = IsOpen(gameExe, javaExe);
                NetLog.Write("Firewall rules " + (ok ? "added" : "NOT added") + " for " + gameExe + " and " + javaExe);
                return ok;
            }
            catch (Exception e)
            {
                NetLog.Write("Firewall: admin prompt declined or failed (" + e.Message + ")");
                return false;
            }
        }

        /// <summary>The running game's program (the Unity editor when testing in the editor).</summary>
        public static string GameExe => Process.GetCurrentProcess().MainModule.FileName;
    }
}
