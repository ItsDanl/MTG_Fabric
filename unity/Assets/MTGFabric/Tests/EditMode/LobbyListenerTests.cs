using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Threading;
using MTGFabric.Campaign;
using NUnit.Framework;

namespace MTGFabric.Tests
{
    public class LobbyListenerTests
    {
        /// <summary>A friend accepted but never taken by the host (it closed first) sees the connection close.</summary>
        [Test, Timeout(10000)]
        public void ClosingTheHostClosesConnectionsNobodyTook()
        {
            using var host = new LobbyListener(0, IPAddress.Loopback);
            var socket = (TcpListener)typeof(LobbyListener).GetField("listener", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(host);
            var endpoint = (IPEndPoint)socket.LocalEndpoint;
            Assert.AreEqual(IPAddress.Loopback, endpoint.Address, "test listener must not bind other interfaces");
            using (var guest = new TcpClient())
            {
                guest.Connect(IPAddress.Loopback, endpoint.Port);
                for (int i = 0; i < 100 && host.NewLinks.IsEmpty; i++) Thread.Sleep(20);
                Assert.IsFalse(host.NewLinks.IsEmpty, "accepted");
                host.Dispose();
                Assert.IsTrue(host.NewLinks.IsEmpty, "nothing left waiting");
                guest.ReceiveTimeout = 3000;
                int read = guest.GetStream().Read(new byte[1], 0, 1); // 0 = closed (a hang throws on the timeout)
                Assert.AreEqual(0, read, "the guest sees the close");
            }
        }
    }
}
