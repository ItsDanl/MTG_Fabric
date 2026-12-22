using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Text;
using System.Threading.Tasks;
using UnityEngine;

namespace MTGFabric.Engine
{
    /// <summary>
    /// Runs a short Forge command (e.g. mtgbridge.DeckCheck) in the background with the same Java and jar as the
    /// server, and returns its last line of output. The callback runs on a background thread.
    /// Commands still running when the game quits are stopped: a thread waiting for Java's output can't be
    /// interrupted, so the closing game would freeze for good (seen while the card index was being built).
    /// </summary>
    public static class ForgeTool
    {
        static readonly HashSet<Process> running = new HashSet<Process>();
        static bool quitting;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void WatchForQuit()
        {
            lock (running) quitting = false; // the editor can keep statics from the last Play
            Application.quitting -= StopAll;
            Application.quitting += StopAll;
        }

        static void StopAll()
        {
            lock (running)
            {
                quitting = true;
                foreach (var p in running)
                {
                    try { p.Kill(); }
                    catch (Exception) { /* it finished by itself just now */ }
                }
            }
        }

        public static void Run(ForgeServerSettings settings, string mainClass, string[] args, Action<string> done)
        {
            Task.Run(() =>
            {
                var sb = new StringBuilder("-Xmx2g -Dfile.encoding=UTF-8 -cp \"" + settings.BridgeJar + "\" " + mainClass);
                foreach (string a in args) sb.Append(" \"").Append(a.TrimEnd('\\')).Append('"');
                var psi = new ProcessStartInfo(settings.JavaExecutable, sb.ToString())
                {
                    WorkingDirectory = settings.RootDirectory,
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    StandardOutputEncoding = Encoding.UTF8,
                };
                try
                {
                    Process p;
                    lock (running)
                    {
                        if (quitting) return;
                        p = Process.Start(psi);
                        running.Add(p);
                    }
                    using (p)
                    {
                        string output;
                        try
                        {
                            p.ErrorDataReceived += (_, __) => { }; // drain so the process never blocks on a full pipe
                            p.BeginErrorReadLine();
                            output = p.StandardOutput.ReadToEnd();
                            p.WaitForExit();
                        }
                        finally
                        {
                            lock (running) running.Remove(p);
                        }
                        var lines = output.Split(new[] { '\n' }, StringSplitOptions.RemoveEmptyEntries);
                        done(lines.Length == 0 ? null : lines[lines.Length - 1].Trim());
                    }
                }
                catch (Exception e)
                {
                    done("{\"ok\":false,\"problems\":[\"Could not run Forge: " + e.Message.Replace("\"", "'") + "\"]}");
                }
            });
        }
    }
}
