using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Text;

namespace MTGFabric.Engine
{
    public enum ServerStatus { NotStarted, Starting, Ready, Exited, FailedToStart }

    /// <summary>
    /// Starts and stops the Java rules server as a child process.
    ///
    /// - Everything Java prints goes to a log file (see <see cref="LogFilePath"/>) and to a small in-memory tail
    ///   used for error messages.
    /// - The server prints "READY - waiting for ..." once Forge has loaded; only then do we connect.
    /// - We pass our own process id (--parent-pid), so Java exits by itself if Unity crashes (no orphans).
    ///
    /// Thread safety: Java output arrives on thread-pool threads. Status fields are volatile; read them from the
    /// main thread (e.g. every frame) rather than subscribing to callbacks.
    /// </summary>
    public sealed class ForgeServerProcess : IDisposable
    {
        public const string ReadyMarker = "READY - waiting for";

        readonly object logLock = new object();
        readonly LinkedList<string> tail = new LinkedList<string>();
        const int TailLines = 40;

        Process process;
        StreamWriter log;
        volatile ServerStatus status = ServerStatus.NotStarted;
        volatile int exitCode;
        volatile bool monitoringFailed;
        DateTime startedAt;
        /// <summary>Forge reads loose card files (slow); used to explain a startup timeout.</summary>
        bool looseCardFiles;

        public ServerStatus Status => status;
        public int ExitCode => exitCode;
        public string LogFilePath { get; private set; }
        public string FailureReason { get; private set; }
        public int Port { get; private set; }
        public TimeSpan Uptime => status == ServerStatus.NotStarted ? TimeSpan.Zero : DateTime.Now - startedAt;

        /// <summary>Last lines Java printed (for showing why something failed).</summary>
        public string Tail
        {
            get { lock (logLock) return string.Join("\n", tail); }
        }

        /// <summary>Starts the server. Never throws: on failure, <see cref="Status"/> is FailedToStart and <see cref="FailureReason"/> says why.</summary>
        public void Start(ForgeServerSettings settings, int port, string logDirectory)
        {
            if (process != null) throw new InvalidOperationException("Server already started.");
            monitoringFailed = false;
            Port = port;
            startedAt = DateTime.Now;
            looseCardFiles = settings.UsesLooseCardFiles;

            var problems = settings.Validate();
            if (problems.Count > 0)
            {
                Fail(string.Join("\n\n", problems));
                return;
            }

            Directory.CreateDirectory(logDirectory);
            LogFilePath = Path.Combine(logDirectory, "forge-server-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".log");
            log = new StreamWriter(LogFilePath, false, new UTF8Encoding(false)) { AutoFlush = true };

            var args = new StringBuilder();
            args.Append("-Xmx").Append(settings.MaxHeap).Append(' ');
            args.Append("-Dfile.encoding=UTF-8 ");
            args.Append("-cp ").Append(Quote(settings.BridgeJar)).Append(' ');
            args.Append(settings.MainClass).Append(' ');
            args.Append(Quote(settings.ForgeGuiDirectory)).Append(' ');
            args.Append("--port ").Append(port).Append(' ');
            if (settings.ConfigFile == null) args.Append("--humans ").Append(settings.HumanSeats).Append(' ');
            else args.Append("--config ").Append(Quote(settings.ConfigFile)).Append(' ');
            if (settings.Bind != null) args.Append("--bind ").Append(settings.Bind).Append(' ');
            if (settings.JoinCode != null) args.Append("--code ").Append(settings.JoinCode).Append(' ');
            args.Append("--parent-pid ").Append(Process.GetCurrentProcess().Id);
            if (settings.ConfigFile == null)
                foreach (string deck in settings.DeckFiles) args.Append(' ').Append(Quote(deck));

            var psi = new ProcessStartInfo(settings.JavaExecutable, args.ToString())
            {
                WorkingDirectory = settings.RootDirectory,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8,
            };
            // The command and working directory include private paths and may expose the join code in logs and Tail.
            WriteLog("> starting Forge server");

            bool started = false;
            try
            {
                process = new Process { StartInfo = psi, EnableRaisingEvents = true };
                process.OutputDataReceived += (sender, e) => OnLine((Process)sender, e.Data);
                process.ErrorDataReceived += (sender, e) => OnLine((Process)sender, e.Data);
                process.Exited += (sender, _) => OnExited((Process)sender);
                status = ServerStatus.Starting;
                started = process.Start();
                if (!started) throw new InvalidOperationException("No Java process was started.");
                process.BeginOutputReadLine();
                process.BeginErrorReadLine();
            }
            catch (Exception e)
            {
                if (started)
                {
                    Fail("Java started, but its output could not be monitored.\nTry again, or restart MTG Fabric if it keeps happening.", true);
                    // Do not hold logLock during Stop. Keep this handle for Dispose, including if Stop times out.
                    Stop();
                    return;
                }

                // The OS exception and executable can contain private launch paths. Keep only a numeric OS code.
                string summary = e is Win32Exception win32
                    ? "Could not start Java (system error " + win32.NativeErrorCode + ")."
                    : "Could not start Java.";
                Fail(summary + "\nCheck that Java can run. Install a JDK 17+ and set JAVA_HOME, or set MTGFABRIC_JAVA to the Java executable.");
                process = null;
            }
        }

        /// <summary>Call every frame while Starting: turns a too-slow startup into a failure.</summary>
        public void CheckStartupTimeout(int timeoutSeconds)
        {
            if (status == ServerStatus.Starting && Uptime.TotalSeconds > timeoutSeconds)
            {
                string hint = looseCardFiles
                    ? "\nForge was still reading its ~34,000 card files. Pack them into one fast file (PowerShell, repo folder):\n" +
                      "  .\\tools\\make-forge-runtime.ps1"
                    : "\nSee the forge-server log in the Logs folder for the last thing Forge printed.";
                Fail("The Forge server did not become ready within " + timeoutSeconds + " seconds." + hint);
                Stop();
            }
        }

        void OnLine(Process sender, string line)
        {
            if (line == null) return;
            lock (logLock)
            {
                if (monitoringFailed || !ReferenceEquals(sender, process)) return;
                WriteLog(line);
                if (status == ServerStatus.Starting && line.Contains(ReadyMarker)) status = ServerStatus.Ready;
            }
        }

        void OnExited(Process sender)
        {
            lock (logLock)
            {
                if (monitoringFailed || !ReferenceEquals(sender, process)) return;
                try { exitCode = sender.ExitCode; } catch (Exception) { exitCode = -1; }
                WriteLog("> server process exited with code " + exitCode);
                if (status == ServerStatus.Starting && FailureReason == null)
                    FailureReason = "The Forge server stopped during startup (exit code " + exitCode + ").";
                if (status != ServerStatus.FailedToStart) status = ServerStatus.Exited;
            }
        }

        void Fail(string reason, bool outputMonitoringFailed = false)
        {
            lock (logLock)
            {
                monitoringFailed = outputMonitoringFailed;
                FailureReason = reason;
                status = ServerStatus.FailedToStart;
                WriteLog("> FAILED: " + reason);
            }
        }

        void WriteLog(string line)
        {
            lock (logLock)
            {
                tail.AddLast(line);
                while (tail.Count > TailLines) tail.RemoveFirst();
                try { log?.WriteLine(line); }
                catch (ObjectDisposedException) { /* log closed during shutdown; line is still in the tail */ }
                catch (IOException) when (monitoringFailed) { /* keep the failure in the tail and continue cleanup */ }
            }
        }

        static string Quote(string s) => "\"" + s.TrimEnd('\\') + "\"";

        /// <summary>Kills the Java process if it is still running. Safe to call more than once.</summary>
        public void Stop()
        {
            var p = process;
            if (p == null) return;
            try
            {
                if (!p.HasExited)
                {
                    WriteLog("> stopping server");
                    p.Kill();
                    if (!p.WaitForExit(3000) && monitoringFailed)
                        WriteLog("> could not confirm the server stopped");
                }
            }
            catch (Exception e)
            {
                // Already exited between the check and Kill(), or access denied. Log it; nothing else to do.
                WriteLog(monitoringFailed ? "> could not confirm the server stopped" : "> stop: " + e.Message);
            }
        }

        public void Dispose()
        {
            Stop();
            process?.Dispose();
            process = null;
            lock (logLock)
            {
                log?.Dispose();
                log = null;
            }
        }
    }
}
