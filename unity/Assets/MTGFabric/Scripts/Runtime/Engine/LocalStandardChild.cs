using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using MTGFabric.Protocol;

namespace MTGFabric.Engine
{
    /// <summary>
    /// One private, single-use Standard game. Not a GameSetup: no host, join, port, rejoin or
    /// arbitrary server parameters. The connection's reader owns this object and final cleanup;
    /// cancellation from another thread interrupts startup as well as an active JSON stream.
    /// </summary>
    internal sealed class LocalStandardChild : IDisposable
    {
        const int DeckLimit = 256 * 1024; // Matches LocalStandardDeckBounds; Forge checks the actual registrations.
        const int StartupMs = 105000; // The child's startup budget is 90 s, plus JVM startup.
        const int AuthenticationMs = 5000;
        readonly object gate = new object();
        readonly string root, humanDeck, aiDeck;
        string scratch;
        Process process;
        Stream owner;
        TcpClient peer;
        bool cancelled, admitted;

        internal LocalStandardChild(string root, string humanDeck, string aiDeck)
        {
            this.root = root;
            this.humanDeck = humanDeck;
            this.aiDeck = aiDeck;
        }

        internal NetworkStream Open(out HelloMessage hello)
        {
            lock (gate)
                if (cancelled || admitted) throw new OperationCanceledException();
            var elapsed = Stopwatch.StartNew();
            using var proof = new StandardChildHandshake();
            using var deadline = new Timer(_ => Cancel(onlyIfPending: true), null, StartupMs, Timeout.Infinite);
            var start = Prepare();
            lock (gate)
                if (cancelled) throw new OperationCanceledException();
            // Never make application shutdown wait on the OS starting Java while holding the cancellation lock.
            var launched = Process.Start(start) ?? throw new IOException();
            lock (gate)
            {
                process = launched;
                if (cancelled)
                {
                    StopProcess();
                    throw new OperationCanceledException();
                }
                owner = process.StandardInput.BaseStream;
            }

            // Neither stream goes into the ordinary server/protocol logs. Only this process's
            // stdout can select a port. Drain both pipes for the rest of the child's lifetime.
            Drain(process.StandardError.BaseStream);
            WriteStart(owner, proof);
            Stream output = process.StandardOutput.BaseStream;
            int port = ReadReady(output, proof);
            Drain(output);
            File.Delete(Path.Combine(scratch, "human.txt"));
            File.Delete(Path.Combine(scratch, "ai.txt"));

            if (elapsed.ElapsedMilliseconds >= StartupMs) throw new TimeoutException();
            elapsed.Restart();
            deadline.Change(AuthenticationMs, Timeout.Infinite);
            lock (gate)
            {
                if (cancelled) throw new OperationCanceledException();
                peer = new TcpClient(AddressFamily.InterNetwork) { NoDelay = true };
            }
            peer.Connect(IPAddress.Loopback, port);
            var stream = peer.GetStream();
            Authenticate(stream, proof);
            // Read the very first JSON line only AFTER ACCEPT, from this same NetworkStream.
            // A stale or incompatible child must not receive game actions or expose any state.
            hello = ReadHello(stream);
            lock (gate)
            {
                if (cancelled || elapsed.ElapsedMilliseconds >= AuthenticationMs) throw new OperationCanceledException();
                admitted = true;
            }
            return stream;
        }

        static void WriteStart(Stream input, StandardChildHandshake proof)
        {
            byte[] record = new byte[StandardChildHandshake.StartRecordLength];
            try
            {
                if (!proof.TryWriteStartRecord(record)) throw new InvalidDataException();
                input.Write(record, 0, record.Length); // binary ASCII, no BOM, exactly one LF
                input.Flush(); // keep the pipe open: EOF revokes ownership
            }
            finally { CryptographicOperations.ZeroMemory(record); }
        }

        static int ReadReady(Stream output, StandardChildHandshake proof)
        {
            // Forge emits boot diagnostics. Never accumulate a line or log beyond this fixed buffer.
            var prefix = new byte[80];
            int used = 0;
            for (;;)
            {
                int b = output.ReadByte();
                if (b < 0) throw new EndOfStreamException();
                if (b != '\n')
                {
                    if (used < prefix.Length) prefix[used++] = (byte)b;
                    continue;
                }
                if (used > 0 && prefix[used - 1] == '\r') used--;
                string line = Encoding.ASCII.GetString(prefix, 0, used);
                if (line.StartsWith("READY", StringComparison.Ordinal))
                {
                    if (!proof.TryReadReady(line, out int port)) throw new InvalidDataException();
                    return port;
                }
                used = 0;
            }
        }

        static void Drain(Stream pipe)
        {
            new Thread(() =>
            {
                try { pipe.CopyTo(Stream.Null); }
                catch (IOException) { }
                catch (ObjectDisposedException) { }
            }) { IsBackground = true, Name = "standard-child-drain" }.Start();
        }

        static void Authenticate(Stream stream, StandardChildHandshake proof)
        {
            void Send(string frame)
            {
                var bytes = Encoding.ASCII.GetBytes(frame);
                stream.Write(bytes, 0, bytes.Length);
                stream.Flush();
            }

            if (!proof.TryCreateHello(out string hello)) throw new InvalidDataException();
            Send(hello);
            if (!proof.TryCreateClientProof(ReadFrame(stream), out string response)) throw new InvalidDataException();
            Send(response);
            if (!proof.TryVerifyAccept(ReadFrame(stream))) throw new InvalidDataException();
        }

        // Never use a buffered reader for the handshake. ACCEPT may share a packet with the JSON hello.
        static byte[] ReadFrame(Stream stream)
        {
            byte[] bytes = new byte[StandardChildHandshake.MaxFrameBytes];
            for (int i = 0; i < bytes.Length; i++)
            {
                int b = stream.ReadByte();
                if (b < 0) throw new EndOfStreamException();
                bytes[i] = (byte)b;
                if (b == '\n') return bytes.AsSpan(0, i + 1).ToArray();
            }
            throw new InvalidDataException();
        }

        static HelloMessage ReadHello(Stream stream)
        {
            var hello = ProtocolParser.Parse(Encoding.UTF8.GetString(ReadFrame(stream))) as HelloMessage;
            if (hello == null || hello.protocolVersion != ProtocolParser.SupportedProtocolVersion ||
                hello.gameType != "Standard" || hello.seat != 1 || hello.token != null ||
                hello.gameId != null || hello.enginePid != 0) throw new InvalidDataException();
            return hello;
        }

        /// <summary>
        /// Passive installation hint for menu entry/refresh, not a per-frame check or a deck verdict.
        /// No scratch, user data, or engine process. Recheck on launch; Java still owns legality.
        /// </summary>
        internal static bool IsAvailable(string root)
        {
            try { ResolveInstallation(root); return true; }
            catch (Exception) { return false; } // missing, stale, malformed or inaccessible installation
        }

        static (string java, string jar, string assets) ResolveInstallation(string root)
        {
            string engine = LocalPath(root);
            string jar = InstalledFile(Path.Combine(engine, "bridge", "target", "mtg-bridge.jar"));
            string assets = LocalPath(Path.Combine(engine, "build", "forge-gui"));
            string profile = Path.Combine(assets, "forge.profile.properties");
            if (File.Exists(profile) || Directory.Exists(profile) || jar.Contains(Path.PathSeparator))
                throw new InvalidDataException();

            // A packaged game never falls back to a developer override or a PATH executable.
            string marker = Path.Combine(engine, ForgeServerSettings.PackageMarker);
            bool packaged = File.Exists(marker);
            string descriptor = LocalPath(packaged ? marker : Path.Combine(engine, "bridge", "pom.xml"));
            if (!File.Exists(descriptor)) throw new InvalidDataException();
            string java = ResolveJava(engine, packaged);
            string executable = Path.GetFileName(java);
            if (!string.Equals(executable, "java.exe", StringComparison.OrdinalIgnoreCase) && executable != "java")
                throw new InvalidDataException();

            CheckBridge(jar);
            string lib = LocalPath(Path.Combine(Path.GetDirectoryName(jar), "lib"));
            foreach (string module in new[] { "ai", "core", "game", "gui" })
                InstalledFile(Directory.EnumerateFiles(lib, "forge-" + module + "-*.jar").FirstOrDefault());
            InstalledFile(Path.Combine(assets, "res", "cardsfolder", "cardsfolder.zip"));
            CheckCatalog(InstalledFile(Path.Combine(assets, "res", "formats", "Sanctioned", "Standard.txt")));
            return (java, jar, assets);
        }

        static string ResolveJava(string engine, bool packaged)
        {
            string bundled = Path.Combine(engine, "runtime", "bin", "java.exe");
            if (packaged) return InstalledFile(bundled);
            // Match the developer locations, but validate an override before any File.Exists probe
            // could follow a network path or junction. Never silently fall back from an unsafe override.
            string configured = Environment.GetEnvironmentVariable("MTGFABRIC_JAVA");
            if (!string.IsNullOrEmpty(configured)) return InstalledFile(configured);
            try { return InstalledFile(bundled); }
            catch (FileNotFoundException) { }
            catch (DirectoryNotFoundException) { }
            string home = LocalPath(Environment.GetEnvironmentVariable("JAVA_HOME"));
            return InstalledFile(Path.Combine(home, "bin", Path.DirectorySeparatorChar == '\\' ? "java.exe" : "java"));
        }

        static string InstalledFile(string path)
        {
            string local = LocalPath(path);
            if (new FileInfo(local).Length == 0) throw new InvalidDataException();
            return local;
        }

        static void CheckBridge(string jar)
        {
            // This small launcher JAR references separate libraries. Bound the central-directory read
            // and inspect metadata only; never extract an entry or enumerate the card archive.
            using var file = File.OpenRead(jar);
            if (file.Length > 4 * 1024 * 1024) throw new InvalidDataException();
            using var zip = new ZipArchive(file, ZipArchiveMode.Read);
            const string package = "mtgbridge/human/";
            // An older experimental child also had this main class, but did not bound decks before Forge boot.
            RequireBridgeEntry(package + "LocalStandardServer.class");
            RequireBridgeEntry(package + "LocalStandardDeckBounds.class");

            void RequireBridgeEntry(string name)
            {
                var entry = zip.Entries.SingleOrDefault(e => e.FullName == name);
                if (entry == null || entry.Length < 8 || entry.Length > 1024 * 1024 ||
                    entry.CompressedLength == 0 || entry.CompressedLength > file.Length) throw new InvalidDataException();
            }
        }

        static void CheckCatalog(string path)
        {
            // Same 16 KiB budget, CRLF canonicalization and reviewed Forge pin as BundledStandardCatalog.readPinned.
            const string pin = "9fedc0d18436fb8c5ab4bbcbdc6346ac41cde1549e7d0bc16eb358e7fb4f855f";
            using var file = new BinaryReader(File.OpenRead(path));
            byte[] bytes = file.ReadBytes(16385);
            if (bytes.Length > 16384) throw new InvalidDataException();
            string canonical = Encoding.UTF8.GetString(bytes).Replace("\r\n", "\n");
            using var sha = SHA256.Create();
            string digest = BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(canonical))).Replace("-", "");
            if (!string.Equals(digest, pin, StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException();
        }

        ProcessStartInfo Prepare()
        {
            if (scratch != null) throw new InvalidOperationException();
            var (java, jar, assets) = ResolveInstallation(root);

            string path = Path.Combine(LocalPath(Path.GetTempPath()), "mtgfabric-standard-" + Guid.NewGuid().ToString("N"));
            if (Directory.Exists(path)) throw new IOException();
            Directory.CreateDirectory(path);
            scratch = LocalPath(path);
            string human = Snapshot(humanDeck, "human.txt");
            string ai = Snapshot(aiDeck, "ai.txt");
            var start = new ProcessStartInfo(java)
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                WorkingDirectory = scratch,
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            };
            // Do not inherit user Forge directories or JVM command-line/classpath overrides.
            var env = start.EnvironmentVariables;
            env.Clear();
            foreach (string name in new[] { "SystemRoot", "WINDIR", "SystemDrive" })
                if (Environment.GetEnvironmentVariable(name) is string value) env[name] = value;
            foreach (string name in new[] { "HOME", "TEMP", "APPDATA", "LOCALAPPDATA", "USERPROFILE" })
                env[name] = Directory.CreateDirectory(Path.Combine(scratch, "profile", name)).FullName;
            env["TMP"] = env["TMPDIR"] = env["TEMP"];

            start.Arguments = "-Xmx3g -Djava.awt.headless=true -Dfile.encoding=UTF-8 "
                + Quote("-Duser.home=" + env["HOME"]) + " " + Quote("-Djava.io.tmpdir=" + env["TEMP"])
                + " -cp " + Quote(jar) + " mtgbridge.human.LocalStandardServer --local-standard-v1"
                + " --bind 127.0.0.1 --port 0 " + Quote(scratch) + " " + Quote(assets) + " " + Quote(human) + " " + Quote(ai);
            return start;
        }

        static string Quote(string value) => "\"" + value + "\"";

        static string LocalPath(string path)
        {
            if (string.IsNullOrEmpty(path) || !Path.IsPathFullyQualified(path) || path.StartsWith(@"\\", StringComparison.Ordinal)
                || path.StartsWith("//", StringComparison.Ordinal) || path.IndexOfAny(new[] { '"', '\r', '\n' }) >= 0)
                throw new InvalidDataException();
            string full = Path.GetFullPath(path);
            if (full.StartsWith(@"\\", StringComparison.Ordinal) ||
                new DriveInfo(Path.GetPathRoot(full)).DriveType == DriveType.Network) throw new InvalidDataException();
            var parts = new Stack<string>();
            for (string current = full; current != null; current = Path.GetDirectoryName(current))
                parts.Push(current);
            foreach (string part in parts) // reject a link before inspecting any of its descendants
                if ((File.GetAttributes(part) & FileAttributes.ReparsePoint) != 0) throw new InvalidDataException();
            return full;
        }

        string Snapshot(string source, string name)
        {
            if (!string.Equals(Path.GetExtension(source), ".txt", StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException();
            string destination = Path.Combine(scratch, name);
            using var input = new FileStream(LocalPath(source), FileMode.Open, FileAccess.Read, FileShare.Read);
            if (input.Length < 1 || input.Length > DeckLimit) throw new InvalidDataException();
            using var output = new FileStream(destination, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            byte[] buffer = new byte[8192];
            int count;
            while ((count = input.Read(buffer, 0, buffer.Length)) != 0)
            {
                if (output.Length + count > DeckLimit) throw new InvalidDataException();
                output.Write(buffer, 0, count);
            }
            return destination;
        }

        internal void Cancel(bool onlyIfPending = false)
        {
            lock (gate)
            {
                if (cancelled || (onlyIfPending && admitted)) return;
                cancelled = true;
                try { peer?.Close(); } catch (Exception) { }
                try { owner?.Close(); } catch (Exception) { }
                // During a blocked boot the Java owner pipe alone cannot interrupt Forge initialization.
                if (!admitted) StopProcess();
            }
        }

        void StopProcess()
        {
            try { if (process != null && !process.HasExited) process.Kill(); }
            catch (Exception) { /* exit raced with cancellation */ }
        }

        public void Dispose()
        {
            Cancel();
            // Only the reader thread waits. Never inspect a PID from a ticket or touch another engine.
            if (process != null)
            {
                if (!process.WaitForExit(500)) StopProcess();
                bool exited = process.WaitForExit(2000);
                process.Dispose();
                process = null;
                if (!exited) return;
            }
            if (scratch == null) return;
            try
            {
                DeleteTree(LocalPath(scratch));
                scratch = null;
            }
            catch (IOException) { /* do not follow a changed path or force a locked file */ }
            catch (UnauthorizedAccessException) { }
        }

        internal bool CleanedUp => process == null && scratch == null;

        // Normal application exit, not a guarantee against forced process termination. The completion
        // signals are set directly by the owned reader threads, never by a Unity/main-thread continuation.
        // A single budget includes previously cancelled launches still releasing their private files.
        internal static bool WaitForCleanup(List<Task<bool>> workers, int timeoutMilliseconds)
        {
            if (workers.Count == 0) return true;
            try
            {
                return Task.WaitAll(workers.ToArray(), timeoutMilliseconds) && workers.TrueForAll(task => task.Result);
            }
            finally { workers.Clear(); }
        }

        static void DeleteTree(string directory)
        {
            foreach (var path in Directory.EnumerateFileSystemEntries(directory))
            {
                var attributes = File.GetAttributes(path);
                if ((attributes & FileAttributes.ReparsePoint) != 0) throw new IOException();
                if ((attributes & FileAttributes.Directory) != 0) DeleteTree(path);
                else File.Delete(path);
            }
            Directory.Delete(directory);
        }
    }
}
