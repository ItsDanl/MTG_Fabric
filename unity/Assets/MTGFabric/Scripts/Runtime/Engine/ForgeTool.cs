using System;
using System.Diagnostics;
using System.Text;
using System.Threading.Tasks;

namespace MTGFabric.Engine
{
    /// <summary>
    /// Runs a short Forge command (e.g. mtgbridge.DeckCheck) in the background with the same Java and jar as the
    /// server, and returns its last line of output. The callback runs on a background thread.
    /// </summary>
    public static class ForgeTool
    {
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
                    using (var p = Process.Start(psi))
                    {
                        p.ErrorDataReceived += (_, __) => { }; // drain so the process never blocks on a full pipe
                        p.BeginErrorReadLine();
                        string output = p.StandardOutput.ReadToEnd();
                        p.WaitForExit();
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
