using System;
using System.Collections.Concurrent;
using System.IO;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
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

        const int PrivateLobbyQueueLimit = 16;
        const int LobbyAckAwaited = 1, LobbyAckReceived = 2, LobbyChatEnded = 3;
        enum OutgoingKind { Ordinary, LobbyOptIn, LobbyText }
        readonly BlockingCollection<(string line, OutgoingKind kind)> outgoing =
            new BlockingCollection<(string line, OutgoingKind kind)>();
        int queuedPrivateLobby, unreadLobbyChat, unreadLobbyStatus, lobbyAckState;
        TcpClient client;
        Thread reader, writer;
        volatile ConnectionStatus status = ConnectionStatus.Idle;
        volatile string closeReason;
        volatile bool disposed;
        string greeting;
        readonly object lifecycle = new object();
        LocalStandardChild localStandard;
        TaskCompletionSource<bool> localCleanup;

        internal bool IsLocalStandard => localStandard != null;
        internal Task<bool> LocalStandardCleanup => localCleanup.Task;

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
            if (status != ConnectionStatus.Idle) throw new InvalidOperationException("Already used; create a new connection.");
            this.greeting = greeting;
            status = ConnectionStatus.Connecting;
            reader = new Thread(() => ConnectAndRead(host, port, timeoutSeconds)) { IsBackground = true, Name = "forge-reader" };
            reader.Start();
        }

        /// <summary>Start only our private child. No external endpoint, greeting, reconnect or alternate server.</summary>
        internal void ConnectLocalStandardAsync(string root, string humanDeck, string aiDeck)
        {
            if (status != ConnectionStatus.Idle) throw new InvalidOperationException("Already used; create a new connection.");
            localStandard = new LocalStandardChild(root, humanDeck, aiDeck);
            localCleanup = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            status = ConnectionStatus.Connecting;
            reader = new Thread(ReadLocalStandard) { IsBackground = true, Name = "standard-child-reader" };
            reader.Start();
        }

        void ReadLocalStandard()
        {
            try
            {
                using (localStandard)
                {
                    var stream = localStandard.Open(out var hello);
                    ConnectedHost = StandardChildHandshake.LoopbackHost;
                    ReadProtocol(stream, hello);
                }
            }
            catch (Exception)
            {
                // The child handles private deck paths and a launch secret: never forward arbitrary exception text.
                Close("The local Standard game could not start. Check both decks and the installed Forge engine.");
            }
            finally { localCleanup.TrySetResult(localStandard.CleanedUp); }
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

            ReadProtocol();
        }

        void ReadProtocol(Stream stream = null, HelloMessage verifiedHello = null)
        {
            // Disposal (including a cancelled launch) must not race this handoff back to Connected.
            lock (lifecycle)
            {
                if (status != ConnectionStatus.Connecting)
                {
                    client?.Close(); // a regular connection can finish a TCP attempt just after disposal
                    return;
                }
                stream ??= client.GetStream();
                if (verifiedHello != null)
                {
                    verifiedHello.ReceivedAt = MTGFabric.Game.Latency.Clock;
                    Incoming.Enqueue(verifiedHello);
                }
                writer = new Thread(() => WriteLoop(stream)) { IsBackground = true, Name = "forge-writer" };
                writer.Start();
                status = ConnectionStatus.Connected;
                if (!IsLocalStandard && greeting != null) outgoing.Add((greeting, OutgoingKind.Ordinary));
            }

            try
            {
                using (var sr = new StreamReader(stream, new UTF8Encoding(false)))
                {
                    string line;
                    while ((line = sr.ReadLine()) != null)
                    {
                        if (line.Length == 0) continue;
                        ServerMessage parsed;
                        try { parsed = ProtocolParser.Parse(line); }
                        catch (Exception)
                        {
                            // An unreadable frame can contain private text. Never log its raw line or token values.
                            Diagnostics.Enqueue("Ignored an unreadable protocol message.");
                            continue;
                        }
                        if (parsed == null || !AdmitLobbyFrame(parsed)) continue; // private frames stay out of diagnostics
                        if (parsed is not PrivateLobbyChatMessage) RawLog?.Invoke("< " + line);
                        if (IsLocalStandard && (parsed is HelloMessage || parsed is LobbyMessage || parsed is PresenceMessage))
                        {
                            Close("Unexpected online message in a local Standard game.");
                            return;
                        }
                        parsed.ReceivedAt = MTGFabric.Game.Latency.Clock;
                        if (parsed is StateMessage state) state.Line = line;
                        Incoming.Enqueue(parsed);
                    }
                }
                Close("The Forge server closed the connection.");
            }
            catch (Exception e) when (e is IOException || e is ObjectDisposedException || e is SocketException)
            {
                Close(disposed ? "Disconnected." : "Connection lost: " + e.Message);
            }
        }

        bool AdmitLobbyFrame(ServerMessage frame)
        {
            switch (frame)
            {
                case LobbyChatAckMessage:
                    // The first exact ACK after this socket's opt-in has its own slot. Neither text nor status
                    // can displace it, and duplicates cannot fill the queue even with Unity paused.
                    return Interlocked.CompareExchange(ref lobbyAckState, LobbyAckReceived, LobbyAckAwaited) == LobbyAckAwaited;
                case LobbyChatMessage chat:
                    if (Volatile.Read(ref lobbyAckState) != LobbyAckReceived) return false;
                    if (Interlocked.Increment(ref unreadLobbyChat) > PrivateLobbyQueueLimit)
                    {
                        Interlocked.Decrement(ref unreadLobbyChat);
                        return false;
                    }
                    chat.CountedInTransport = true;
                    return true;
                case LobbyChatStatusMessage statusFrame:
                    // Keep the first unread status in wire order; later status frames may be dropped.
                    if (Volatile.Read(ref lobbyAckState) != LobbyAckReceived ||
                        Interlocked.CompareExchange(ref unreadLobbyStatus, 1, 0) != 0) return false;
                    statusFrame.CountedInTransport = true;
                    return true;
                case LobbyStartedMessage:
                case StateMessage:
                case NoticeMessage { lobbyClosed: true }:
                    // End chat on receipt, even if the main thread still displays the lobby. Serialize
                    // the transition with private enqueue; no socket operation holds this lock.
                    if (Volatile.Read(ref lobbyAckState) != LobbyChatEnded)
                        lock (lifecycle) Interlocked.Exchange(ref lobbyAckState, LobbyChatEnded);
                    return true;
                default:
                    return true;
            }
        }

        internal void ReleaseLobbyChatFrame(ServerMessage frame)
        {
            if (frame is not PrivateLobbyChatMessage counted || !counted.CountedInTransport) return;
            counted.CountedInTransport = false;
            if (counted is LobbyChatMessage) Interlocked.Decrement(ref unreadLobbyChat);
            else if (counted is LobbyChatStatusMessage) Interlocked.Exchange(ref unreadLobbyStatus, 0);
        }

        void WriteLoop(Stream stream)
        {
            try
            {
                foreach (var frame in outgoing.GetConsumingEnumerable())
                {
                    bool privateLobby = frame.kind != OutgoingKind.Ordinary;
                    try
                    {
                        byte[] bytes = Encoding.UTF8.GetBytes(frame.line + "\n");
                        // A buffered private line may outlive its lobby. Once this final check passes,
                        // its write is in flight; do not hold a reader/UI lock across stream I/O.
                        if (privateLobby && !CanWriteLobbyFrame(frame.kind)) continue;
                        stream.Write(bytes, 0, bytes.Length);
                        stream.Flush();
                        if (!privateLobby) RawLog?.Invoke("> " + frame.line);
                    }
                    finally
                    {
                        if (privateLobby) Interlocked.Decrement(ref queuedPrivateLobby);
                    }
                }
            }
            catch (Exception e) when (e is IOException || e is ObjectDisposedException || e is InvalidOperationException)
            {
                Close("Could not send to the Forge server: " + e.Message);
            }
        }

        /// <summary>Queues one JSON line for sending. Returns false (and sends nothing) if not connected.</summary>
        public bool Send(string jsonLine) => Queue(jsonLine, OutgoingKind.Ordinary);

        internal bool SendLobbyChatOptIn()
        {
            lock (lifecycle)
            {
                if (IsLocalStandard || status != ConnectionStatus.Connected ||
                    Interlocked.CompareExchange(ref lobbyAckState, LobbyAckAwaited, 0) != 0) return false;
                if (Queue(ProtocolParser.LobbyChatOptIn(), OutgoingKind.LobbyOptIn)) return true;
                Interlocked.CompareExchange(ref lobbyAckState, 0, LobbyAckAwaited);
                return false;
            }
        }

        internal bool SendPrivateLobbyChat(string jsonLine)
        {
            lock (lifecycle)
                return !IsLocalStandard && CanWriteLobbyFrame(OutgoingKind.LobbyText) &&
                    Queue(jsonLine, OutgoingKind.LobbyText);
        }

        bool CanWriteLobbyFrame(OutgoingKind kind)
        {
            int eligible = kind == OutgoingKind.LobbyOptIn ? LobbyAckAwaited : LobbyAckReceived;
            return status == ConnectionStatus.Connected && Volatile.Read(ref lobbyAckState) == eligible;
        }

        bool Queue(string jsonLine, OutgoingKind kind)
        {
            if (status != ConnectionStatus.Connected) return false;
            bool privateLobby = kind != OutgoingKind.Ordinary;
            if (privateLobby && Interlocked.Increment(ref queuedPrivateLobby) > PrivateLobbyQueueLimit)
            {
                Interlocked.Decrement(ref queuedPrivateLobby);
                return false;
            }
            try
            {
                outgoing.Add((jsonLine, kind));
                return true;
            }
            catch (InvalidOperationException)
            {
                if (privateLobby) Interlocked.Decrement(ref queuedPrivateLobby);
                return false; // closed concurrently
            }
        }

        void Close(string reason)
        {
            lock (lifecycle)
            {
                if (status == ConnectionStatus.Closed) return;
                closeReason = reason;
                status = ConnectionStatus.Closed;
                Interlocked.Exchange(ref lobbyAckState, LobbyChatEnded);
            }
            localStandard?.Cancel();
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
