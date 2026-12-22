using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using MTGFabric.Protocol;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace MTGFabric.Engine
{
    /// <summary>What a host's game answers when asked who is there (see "look" in docs/PROTOCOL.md).</summary>
    public sealed class TableInfo
    {
        public string name, mode, code;
        public PlayerProfile profile;
        public int open;
        public bool invited;
        /// <summary>The address that answered.</summary>
        [JsonIgnore] public string Address;
        /// <summary>A game answered, but an older one that doesn't know the question: joining still works.</summary>
        [JsonIgnore] public bool Old;
        /// <summary>Why there is no table: the host's own words.</summary>
        [JsonIgnore] public string Refused;

        /// <summary>Reads one line of the answer; null if it isn't about this.</summary>
        public static TableInfo Read(string line)
        {
            try
            {
                var o = JObject.Parse(line);
                switch ((string)o["type"])
                {
                    case "table": return o.ToObject<TableInfo>();
                    case "error": return new TableInfo { Refused = (string)o["message"] ?? "" };
                    default: return null;
                }
            }
            catch (JsonException) { return null; }
            catch (Exception e) when (e is ArgumentException || e is InvalidCastException || e is FormatException) { return null; }
        }
    }

    /// <summary>Asks a host's game who is at the table, without sitting down. All addresses at once; the first answer counts.</summary>
    public static class TableLook
    {
        const int ConnectMs = 4000, AnswerMs = 4000;

        public static Task<TableInfo> WithCode(IEnumerable<string> addresses, int port, string code) => Ask(addresses, port, "code", code);
        public static Task<TableInfo> AsFriend(IEnumerable<string> addresses, int port, string key) => Ask(addresses, port, "friend", key);

        /// <summary>Null if nobody answered.</summary>
        static async Task<TableInfo> Ask(IEnumerable<string> addresses, int port, string field, string value)
        {
            string question = new JObject { ["type"] = "look", [field] = value }.ToString(Formatting.None) + "\n";
            var asking = addresses.Distinct().Select(a => Task.Run(() => Ask(a, port, question))).ToList();
            TableInfo second = null; // some game answered, but not ours: another PC can have the same home address
            while (asking.Count > 0)
            {
                var done = await Task.WhenAny(asking).ConfigureAwait(false);
                asking.Remove(done);
                var info = done.Result;
                if (info != null && info.Refused == null && !info.Old) return info;
                second = second ?? info;
            }
            return second;
        }

        static TableInfo Ask(string address, int port, string question)
        {
            using var client = new TcpClient { NoDelay = true };
            Timer limit = null;
            bool greeted = false;
            try
            {
                if (!client.ConnectAsync(address, port).Wait(ConnectMs)) return null;
                limit = new Timer(_ => client.Close(), null, AnswerMs, Timeout.Infinite); // ends the reading below
                var stream = client.GetStream();
                var bytes = Encoding.UTF8.GetBytes(question);
                stream.Write(bytes, 0, bytes.Length);
                using var reader = new StreamReader(stream, new UTF8Encoding(false));
                string line;
                while ((line = reader.ReadLine()) != null)
                {
                    greeted |= line.StartsWith("{\"type\":\"hello\"", StringComparison.Ordinal);
                    var info = TableInfo.Read(line);
                    if (info == null) continue;
                    info.Address = address;
                    return info;
                }
            }
            catch (Exception) { /* nobody there, or it took too long */ }
            finally { limit?.Dispose(); }
            return greeted ? new TableInfo { Address = address, Old = true } : null;
        }
    }
}
