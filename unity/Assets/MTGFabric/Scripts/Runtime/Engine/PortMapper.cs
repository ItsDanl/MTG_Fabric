using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.RegularExpressions;

namespace MTGFabric.Engine
{
    /// <summary>
    /// Asks the home router to forward a TCP port to this PC (UPnP, the standard games use), so friends at other
    /// houses can reach a hosted game without anyone touching router settings. Also learns the public address.
    /// Blocking calls: run them on a background thread. Every failure is reported in <see cref="Result.Problem"/>,
    /// never thrown: hosting still works on the same network or over Tailscale without it.
    /// </summary>
    public static class PortMapper
    {
        public sealed class Result
        {
            /// <summary>The router now forwards the port to this PC.</summary>
            public bool Mapped;
            /// <summary>The public (internet) address, from the router or a lookup service; null if unknown.</summary>
            public IPAddress External;
            /// <summary>Why the port couldn't be opened (plain words), or null.</summary>
            public string Problem;
            internal string ControlUrl, ServiceType;
        }

        const string Multicast = "239.255.255.250";
        const int LeaseSeconds = 4 * 60 * 60;
        static readonly string[] SearchTargets =
        {
            "urn:schemas-upnp-org:device:InternetGatewayDevice:1",
            "urn:schemas-upnp-org:device:InternetGatewayDevice:2",
            "urn:schemas-upnp-org:service:WANIPConnection:1",
            "urn:schemas-upnp-org:service:WANPPPConnection:1",
        };

        public static Result Open(int port)
        {
            var result = new Result();
            try
            {
                var routers = Discover(TimeSpan.FromSeconds(3));
                NetLog.Write($"UPnP port {port}: {routers.Count} router answer(s): {string.Join(" ", routers)}");
                foreach (string location in routers)
                {
                    if (!FindService(location, out result.ControlUrl, out result.ServiceType)) { NetLog.Write("  no port service at " + location); continue; }
                    var local = LocalAddressToward(new Uri(location).Host);
                    NetLog.Write($"  asking {result.ControlUrl} ({result.ServiceType}) to forward {port} to {local}");
                    try
                    {
                        AddMapping(result, port, local, LeaseSeconds);
                    }
                    catch (Exception e)
                    {
                        NetLog.Write("  timed mapping refused (" + e.Message + "), trying a permanent one");
                        AddMapping(result, port, local, 0); // some routers only accept permanent mappings
                    }
                    result.Mapped = true;
                    NetLog.Write("  port " + port + " forwarded");
                    try
                    {
                        string xml = Soap(result.ControlUrl, result.ServiceType, "GetExternalIPAddress", "");
                        var m = Regex.Match(xml, "<NewExternalIPAddress>([^<]+)</NewExternalIPAddress>");
                        if (m.Success && IPAddress.TryParse(m.Groups[1].Value.Trim(), out var ip)) result.External = ip;
                    }
                    catch (Exception) { /* the mapping still works; the address comes from the lookup below */ }
                    break;
                }
                if (!result.Mapped) result.Problem = "Your router didn't answer (UPnP may be turned off in its settings).";
            }
            catch (Exception e)
            {
                result.Mapped = false;
                result.Problem = "Your router refused to open the port (" + e.Message + ").";
            }
            NetLog.Write($"UPnP port {port}: mapped={result.Mapped}, router public address={result.External?.ToString() ?? "?"}");

            if (result.External == null) result.External = LookUpPublicAddress();
            // A router whose own "public" address is private sits behind the internet provider's shared address
            // (carrier-grade NAT): an open port on it can't be reached from outside.
            if (result.Mapped && result.External != null && InviteCode.Rank(result.External) < 2)
            {
                result.Problem = "Your internet provider shares one public address between customers, so friends outside can't reach you directly.";
                result.External = LookUpPublicAddress();
            }
            NetLog.Write($"UPnP port {port}: public address {result.External?.ToString() ?? "unknown"}" + (result.Problem != null ? ", problem: " + result.Problem : ""));
            return result;
        }

        /// <summary>Removes the forwarding again (when the hosted game ends). Never throws.</summary>
        public static void Close(Result result, int port)
        {
            if (result == null || !result.Mapped) return;
            try
            {
                Soap(result.ControlUrl, result.ServiceType, "DeletePortMapping",
                    "<NewRemoteHost></NewRemoteHost><NewExternalPort>" + port + "</NewExternalPort><NewProtocol>TCP</NewProtocol>");
            }
            catch (Exception) { /* it expires on its own after the lease */ }
            result.Mapped = false;
        }

        static void AddMapping(Result r, int port, IPAddress local, int lease)
        {
            Soap(r.ControlUrl, r.ServiceType, "AddPortMapping",
                "<NewRemoteHost></NewRemoteHost><NewExternalPort>" + port + "</NewExternalPort><NewProtocol>TCP</NewProtocol>" +
                "<NewInternalPort>" + port + "</NewInternalPort><NewInternalClient>" + local + "</NewInternalClient>" +
                "<NewEnabled>1</NewEnabled><NewPortMappingDescription>MTG Fabric</NewPortMappingDescription>" +
                "<NewLeaseDuration>" + lease + "</NewLeaseDuration>");
        }

        /// <summary>SSDP: ask the network for routers; returns their description URLs.</summary>
        static List<string> Discover(TimeSpan wait)
        {
            var found = new List<string>();
            using (var udp = new UdpClient(new IPEndPoint(IPAddress.Any, 0)))
            {
                udp.Client.ReceiveTimeout = 400;
                var target = new IPEndPoint(IPAddress.Parse(Multicast), 1900);
                foreach (string st in SearchTargets)
                {
                    byte[] msg = Encoding.ASCII.GetBytes("M-SEARCH * HTTP/1.1\r\nHOST: " + Multicast + ":1900\r\nMAN: \"ssdp:discover\"\r\nMX: 2\r\nST: " + st + "\r\n\r\n");
                    udp.Send(msg, msg.Length, target);
                }
                DateTime until = DateTime.UtcNow + wait;
                while (DateTime.UtcNow < until)
                {
                    try
                    {
                        var from = new IPEndPoint(IPAddress.Any, 0);
                        string reply = Encoding.ASCII.GetString(udp.Receive(ref from));
                        var m = Regex.Match(reply, @"^LOCATION:\s*(\S+)", RegexOptions.IgnoreCase | RegexOptions.Multiline);
                        if (m.Success && !found.Contains(m.Groups[1].Value)) found.Add(m.Groups[1].Value);
                        if (found.Count > 0 && DateTime.UtcNow > until - wait + TimeSpan.FromSeconds(1)) break; // got one: don't wait the full time
                    }
                    catch (SocketException) { /* receive timeout: keep listening until the deadline */ }
                }
            }
            return found;
        }

        /// <summary>Reads a router's description and finds its port-forwarding service.</summary>
        static bool FindService(string location, out string controlUrl, out string serviceType)
        {
            controlUrl = serviceType = null;
            string xml = Get(location);
            var baseUri = new Uri(location);
            var urlBase = Regex.Match(xml, "<URLBase>([^<]+)</URLBase>", RegexOptions.IgnoreCase);
            if (urlBase.Success && Uri.TryCreate(urlBase.Groups[1].Value.Trim(), UriKind.Absolute, out var b)) baseUri = b;
            foreach (Match service in Regex.Matches(xml, "<service>(.*?)</service>", RegexOptions.Singleline | RegexOptions.IgnoreCase))
            {
                string body = service.Groups[1].Value;
                string type = Regex.Match(body, "<serviceType>([^<]+)</serviceType>", RegexOptions.IgnoreCase).Groups[1].Value.Trim();
                if (!type.Contains(":WANIPConnection:") && !type.Contains(":WANPPPConnection:")) continue;
                string control = Regex.Match(body, "<controlURL>([^<]+)</controlURL>", RegexOptions.IgnoreCase).Groups[1].Value.Trim();
                if (control.Length == 0) continue;
                controlUrl = new Uri(baseUri, control).ToString();
                serviceType = type;
                return true;
            }
            return false;
        }

        /// <summary>This PC's address on the network the router is on (what the router must forward to).</summary>
        static IPAddress LocalAddressToward(string routerHost)
        {
            using (var s = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp))
            {
                s.Connect(routerHost, 1900); // no packet is sent: this only picks the outgoing interface
                return ((IPEndPoint)s.LocalEndPoint).Address;
            }
        }

        static string Soap(string url, string serviceType, string action, string args)
        {
            string body = "<?xml version=\"1.0\"?><s:Envelope xmlns:s=\"http://schemas.xmlsoap.org/soap/envelope/\" " +
                          "s:encodingStyle=\"http://schemas.xmlsoap.org/soap/encoding/\"><s:Body><u:" + action + " xmlns:u=\"" +
                          serviceType + "\">" + args + "</u:" + action + "></s:Body></s:Envelope>";
            var req = (HttpWebRequest)WebRequest.Create(url);
            req.Method = "POST";
            req.ContentType = "text/xml; charset=\"utf-8\"";
            req.Headers.Add("SOAPACTION", "\"" + serviceType + "#" + action + "\"");
            req.Timeout = req.ReadWriteTimeout = 4000;
            req.KeepAlive = false; // no pooled connections: a leftover one can block the next request for good
            byte[] data = Encoding.UTF8.GetBytes(body);
            req.ContentLength = data.Length;
            using (var s = req.GetRequestStream()) s.Write(data, 0, data.Length);
            try
            {
                using (var resp = req.GetResponse())
                using (var r = new StreamReader(resp.GetResponseStream())) return r.ReadToEnd();
            }
            catch (WebException e) when (e.Response != null)
            {
                using (e.Response)
                using (var r = new StreamReader(e.Response.GetResponseStream()))
                {
                    string error = r.ReadToEnd();
                    var d = Regex.Match(error, "<errorDescription>([^<]+)</errorDescription>");
                    throw new InvalidOperationException(d.Success ? d.Groups[1].Value : e.Message);
                }
            }
        }

        static string Get(string url)
        {
            var req = (HttpWebRequest)WebRequest.Create(url);
            req.Timeout = req.ReadWriteTimeout = 3000;
            req.KeepAlive = false;
            using (var resp = req.GetResponse())
            using (var r = new StreamReader(resp.GetResponseStream())) return r.ReadToEnd();
        }

        /// <summary>The public address as the internet sees it (a plain-text lookup service), or null.</summary>
        static IPAddress LookUpPublicAddress()
        {
            try
            {
                string text = Get("https://api.ipify.org").Trim();
                return IPAddress.TryParse(text, out var ip) && ip.AddressFamily == AddressFamily.InterNetwork ? ip : null;
            }
            catch (Exception) { return null; }
        }
    }
}
