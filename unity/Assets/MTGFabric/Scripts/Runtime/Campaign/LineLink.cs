using System;
using System.Collections.Concurrent;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;

namespace MTGFabric.Campaign
{
    /// <summary>
    /// One TCP connection that carries text lines (JSON) both ways: the campaign lobby between the host's game and a
    /// friend's game. Reading and writing happen on background threads; the main thread takes lines from
    /// <see cref="Incoming"/> (Unity's objects may only be touched on the main thread).
    /// </summary>
    public sealed class LineLink : IDisposable
    {
        public readonly ConcurrentQueue<string> Incoming = new ConcurrentQueue<string>();
        readonly BlockingCollection<string> outgoing = new BlockingCollection<string>();
        readonly TcpClient client;
        volatile bool open = true;

        public bool Open => open;
        public string Remote { get; }

        public LineLink(TcpClient client)
        {
            this.client = client;
            client.NoDelay = true;
            Remote = client.Client.RemoteEndPoint?.ToString();
            var stream = client.GetStream();
            new Thread(() => ReadLoop(stream)) { IsBackground = true, Name = "lobby-reader" }.Start();
            new Thread(() => WriteLoop(stream)) { IsBackground = true, Name = "lobby-writer" }.Start();
        }

        void ReadLoop(NetworkStream stream)
        {
            try
            {
                using (var reader = new StreamReader(stream, new UTF8Encoding(false)))
                {
                    string line;
                    while ((line = reader.ReadLine()) != null)
                        if (line.Length > 0) Incoming.Enqueue(line);
                }
            }
            catch (Exception) { /* closed */ }
            Dispose();
        }

        void WriteLoop(NetworkStream stream)
        {
            try
            {
                foreach (string line in outgoing.GetConsumingEnumerable())
                {
                    byte[] bytes = Encoding.UTF8.GetBytes(line + "\n");
                    stream.Write(bytes, 0, bytes.Length);
                }
            }
            catch (Exception) { /* closed */ }
            Dispose();
        }

        public void Send(string line)
        {
            if (!open) return;
            try { outgoing.Add(line); }
            catch (InvalidOperationException) { } // raced a completed writer or disconnected peer
        }

        /// <summary>Queue the final reply, then let the writer close the link after sending it.</summary>
        public void CloseAfterSending(string line)
        {
            Send(line);
            outgoing.CompleteAdding();
        }

        public void Dispose()
        {
            if (!open) return;
            open = false;
            outgoing.CompleteAdding();
            try { client.Close(); } catch { }
        }

        /// <summary>
        /// Connects to the first host that answers (the invite code lists home network, VPN and internet addresses,
        /// best first), on a background thread. <paramref name="done"/> gets the link or null; it runs on that
        /// thread, so callers hand the result to the main thread themselves.
        /// </summary>
        public static void ConnectAsync(string hosts, int port, Action<LineLink> done)
        {
            new Thread(() =>
            {
                foreach (string host in hosts.Split(',').Select(h => h.Trim()).Where(h => h.Length > 0))
                {
                    var c = new TcpClient();
                    try
                    {
                        if (c.ConnectAsync(host, port).Wait(4000) && c.Connected)
                        {
                            Engine.NetLog.Write($"Lobby: connected to {host}:{port}");
                            done(new LineLink(c));
                            return;
                        }
                        Engine.NetLog.Write($"Lobby: {host}:{port} didn't answer in 4 s");
                    }
                    catch (Exception e) { Engine.NetLog.Write($"Lobby: {host}:{port} failed ({(e.InnerException ?? e).Message})"); }
                    c.Close();
                }
                done(null);
            }) { IsBackground = true, Name = "lobby-connect" }.Start();
        }
    }

    /// <summary>The host's listener: every friend's game that connects becomes a <see cref="LineLink"/>.</summary>
    public sealed class LobbyListener : IDisposable
    {
        public readonly ConcurrentQueue<LineLink> NewLinks = new ConcurrentQueue<LineLink>();
        readonly TcpListener listener;
        volatile bool running = true;

        public LobbyListener(int port, IPAddress bindAddress = null)
        {
            listener = new TcpListener(bindAddress ?? IPAddress.Any, port); // default lets friends on other computers join
            listener.Start();
            new Thread(AcceptLoop) { IsBackground = true, Name = "lobby-accept" }.Start();
        }

        void AcceptLoop()
        {
            while (running)
            {
                try
                {
                    var link = new LineLink(listener.AcceptTcpClient());
                    NewLinks.Enqueue(link);
                    if (!running) DrainLinks(); // accepted while closing: nobody will take it now
                }
                catch (Exception) { if (!running) return; Thread.Sleep(100); }
            }
        }

        public void Dispose()
        {
            running = false;
            try { listener.Stop(); } catch { }
            DrainLinks();
        }

        /// <summary>
        /// Closes friends' connections that arrived but were never taken (the host closed before the next Pump):
        /// left open, such a guest waited forever instead of seeing the connection close.
        /// </summary>
        void DrainLinks()
        {
            while (NewLinks.TryDequeue(out var link)) link?.Dispose();
        }
    }
}
