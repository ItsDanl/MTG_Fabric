using System;
using System.Collections.Concurrent;
using System.IO;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using MTGFabric.Protocol;

namespace MTGFabric.Engine
{
    public enum ConnectionStatus { Idle, Connecting, Connected, Closed }

    /// <summary>
    /// The TCP connection to the Forge bridge (JSON Lines, see docs/PROTOCOL.md).
    ///
    /// Threading (important in Unity: only the main thread may touch GameObjects/UI):
    ///  - a reader thread reads lines, parses them and puts the messages in <see cref="Incoming"/>;
    ///  - a writer thread sends queued lines, so <see cref="Send"/> never blocks the caller;
    ///  - the main thread drains <see cref="Incoming"/> once per frame (see GameSession.Pump).
    /// </summary>
    public sealed class ForgeConnection : IDisposable
    {
        public readonly ConcurrentQueue<ServerMessage> Incoming = new ConcurrentQueue<ServerMessage>();
        /// <summary>Problems worth showing/logging (bad JSON, disconnect reason). Drained on the main thread.</summary>
        public readonly ConcurrentQueue<string> Diagnostics = new ConcurrentQueue<string>();

        readonly BlockingCollection<string> outgoing = new BlockingCollection<string>();
        TcpClient client;
        Thread reader, writer;
        volatile ConnectionStatus status = ConnectionStatus.Idle;
        volatile string closeReason;
        volatile bool disposed;
        string greeting;

        public ConnectionStatus Status => status;
        public string CloseReason => closeReason;
        /// <summary>Optional: every raw line in both directions ("&lt;" = received, "&gt;" = sent). Called from background threads.</summary>
        public Action<string> RawLog;

        /// <summary>The address that answered (one of several when joining with an invite code).</summary>
        public string ConnectedHost { get; private set; }

        /// <summary>Connects in the background, retrying until <paramref name="timeoutSeconds"/>. Check <see cref="Status"/>.</summary>
        /// <param name="greeting">Optional first line sent right after connecting (e.g. a rejoin message).</param>
        public void ConnectAsync(string host, int port, int timeoutSeconds = 15, string greeting = null)
        {
            this.greeting = greeting;
            if (status != ConnectionStatus.Idle) throw new InvalidOperationException("Already used; create a new connection.");
            status = ConnectionStatus.Connecting;
            reader = new Thread(() => ConnectAndRead(host, port, timeoutSeconds)) { IsBackground = true, Name = "forge-reader" };
            reader.Start();
        }

        void ConnectAndRead(string host, int port, int timeoutSeconds)
        {
            DateTime deadline = DateTime.UtcNow.AddSeconds(timeoutSeconds);
            // Several addresses (an invite code: home network, VPN, internet) are tried in turn, each briefly;
            // the first that answers is used. A single address keeps retrying until the deadline as before.
            string[] hosts = host.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries);
            string lastError = "";
            while (client == null)
            {
                foreach (string h in hosts)
                {
                    if (disposed) return;
                    var c = new TcpClient { NoDelay = true };
                    try
                    {
                        var attempt = c.ConnectAsync(h.Trim(), port);
                        if (attempt.Wait(hosts.Length > 1 ? 2500 : 15000) && c.Connected)
                        {
                            client = c;
                            ConnectedHost = h.Trim();
                            break;
                        }
                        lastError = "no answer";
                    }
                    catch (AggregateException e) { lastError = e.InnerException?.Message ?? e.Message; }
                    catch (SocketException e) { lastError = e.Message; }
                    if (client == null) c.Close();
                }
                if (client != null) break;
                if (disposed) return;
                if (DateTime.UtcNow > deadline)
                {
                    Close("Could not connect to the game on " + string.Join(", ", hosts) + " (port " + port + "): " + lastError);
                    return;
                }
                Thread.Sleep(250);
            }

            NetworkStream stream = client.GetStream();
            writer = new Thread(() => WriteLoop(stream)) { IsBackground = true, Name = "forge-writer" };
            writer.Start();
            status = ConnectionStatus.Connected;
            if (greeting != null) outgoing.Add(greeting);

            try
            {
                using (var sr = new StreamReader(stream, new UTF8Encoding(false)))
                {
                    string line;
                    while ((line = sr.ReadLine()) != null)
                    {
                        if (line.Length == 0) continue;
                        RawLog?.Invoke("< " + line);
                        try
                        {
                            var parsed = ProtocolParser.Parse(line);
                            if (parsed != null) parsed.ReceivedAt = MTGFabric.Game.Latency.Clock;
                            if (parsed is StateMessage state) state.Line = line;
                            Incoming.Enqueue(parsed);
                        }
                        catch (Exception e)
                        {
                            // One bad message must not kill the connection; report it and keep reading.
                            Diagnostics.Enqueue("Ignored a message the client could not read: " + e.Message);
                        }
                    }
                }
                Close("The Forge server closed the connection.");
            }
            catch (Exception e) when (e is IOException || e is ObjectDisposedException || e is SocketException)
            {
                Close(disposed ? "Disconnected." : "Connection lost: " + e.Message);
            }
        }

        void WriteLoop(NetworkStream stream)
        {
            try
            {
                foreach (string line in outgoing.GetConsumingEnumerable())
                {
                    byte[] bytes = Encoding.UTF8.GetBytes(line + "\n");
                    stream.Write(bytes, 0, bytes.Length);
                    stream.Flush();
                    RawLog?.Invoke("> " + line);
                }
            }
            catch (Exception e) when (e is IOException || e is ObjectDisposedException || e is InvalidOperationException)
            {
                Close("Could not send to the Forge server: " + e.Message);
            }
        }

        /// <summary>Queues one JSON line for sending. Returns false (and sends nothing) if not connected.</summary>
        public bool Send(string jsonLine)
        {
            if (status != ConnectionStatus.Connected) return false;
            try
            {
                outgoing.Add(jsonLine);
                return true;
            }
            catch (InvalidOperationException)
            {
                return false; // closed concurrently
            }
        }

        void Close(string reason)
        {
            if (status == ConnectionStatus.Closed) return;
            closeReason = reason;
            status = ConnectionStatus.Closed;
            Diagnostics.Enqueue(reason);
            outgoing.CompleteAdding();
            try { client?.Close(); } catch (Exception) { /* already closed */ }
        }

        public void Dispose()
        {
            disposed = true;
            Close("Disconnected.");
        }
    }
}
