using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using MTGFabric.Protocol;
using Newtonsoft.Json;

namespace MTGFabric.Game
{
    /// <summary>
    /// The people you played with, remembered on this PC only: friends who joined your tables (you can invite them by
    /// name) and hosts whose tables you joined (your game looks whether they invite you). There is no server and no
    /// account: a friend is a secret their game made for yours, so nobody else can pass for them.
    ///
    /// Plain data with no Unity types, so EditMode tests can use it.
    /// </summary>
    public sealed class Friends
    {
        const int MaxHosts = 12, MaxFriends = 100;
        static readonly TimeSpan HostKept = TimeSpan.FromDays(120);

        public sealed class Friend
        {
            public string Key, Name;
            public PlayerProfile Profile;
            public DateTime LastUtc;
        }

        public sealed class Host
        {
            public string Id, Name;
            public PlayerProfile Profile;
            /// <summary>Where to look for their table; the address that worked last comes first.</summary>
            public List<string> Addresses = new List<string>();
            public int Port;
            public DateTime LastUtc;
        }

        /// <summary>What other games know this PC by. It says nothing about you.</summary>
        public string MyId;
        /// <summary>Never leaves this PC: the secrets for hosts are made from it.</summary>
        public string Secret;
        public List<Friend> People = new List<Friend>();
        public List<Host> Hosts = new List<Host>();
        [JsonIgnore] public string File;

        /// <summary>The secret that proves to one host that it's you. Every host gets a different one.</summary>
        public string KeyFor(string hostId)
        {
            using var hmac = new HMACSHA256(Encoding.UTF8.GetBytes(Secret));
            return Hex(hmac.ComputeHash(Encoding.UTF8.GetBytes(hostId))).Substring(0, 40);
        }

        /// <summary>A player at your table: from now on you can invite them by name.</summary>
        public void Remember(string key, string name, PlayerProfile profile, DateTime nowUtc)
        {
            var friend = People.Find(f => f.Key == key);
            if (friend == null) People.Add(friend = new Friend { Key = key });
            friend.Name = name;
            friend.Profile = profile;
            friend.LastUtc = nowUtc;
            People = People.OrderByDescending(f => f.LastUtc).Take(MaxFriends).ToList();
            Save();
        }

        public void Forget(string key)
        {
            if (People.RemoveAll(f => f.Key == key) > 0) Save();
        }

        /// <summary>A host whose table you joined: your game looks there again.</summary>
        public void RememberHost(string id, string name, PlayerProfile profile, IEnumerable<string> addresses, int port, DateTime nowUtc)
        {
            if (id == MyId) return;
            Hosts.RemoveAll(h => h.Id == id || nowUtc - h.LastUtc > HostKept);
            Hosts.Insert(0, new Host { Id = id, Name = name, Profile = profile, Addresses = addresses.Distinct().ToList(), Port = port, LastUtc = nowUtc });
            if (Hosts.Count > MaxHosts) Hosts.RemoveRange(MaxHosts, Hosts.Count - MaxHosts);
            Save();
        }

        void Save()
        {
            if (File == null) return;
            try
            {
                string temp = File + ".tmp"; // written beside it, then swapped: a crash never leaves half a file
                System.IO.File.WriteAllText(temp, JsonConvert.SerializeObject(this, Formatting.Indented));
                if (System.IO.File.Exists(File)) System.IO.File.Delete(File);
                System.IO.File.Move(temp, File);
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { Engine.NetLog.Write("Friends: not saved: " + e.Message); }
        }

        /// <summary>Your friends, or a fresh list if there is none yet (or the file can't be read).</summary>
        public static Friends Load(string file)
        {
            Friends f = null;
            try { if (System.IO.File.Exists(file)) f = JsonConvert.DeserializeObject<Friends>(System.IO.File.ReadAllText(file)); }
            catch (Exception e) when (e is JsonException || e is IOException || e is UnauthorizedAccessException) { }
            f = f ?? new Friends();
            f.File = file;
            f.People = (f.People ?? new List<Friend>()).Where(p => !string.IsNullOrEmpty(p?.Key)).ToList();
            f.Hosts = (f.Hosts ?? new List<Host>()).Where(h => !string.IsNullOrEmpty(h?.Id) && h.Addresses?.Count > 0).ToList();
            if (string.IsNullOrEmpty(f.MyId) || string.IsNullOrEmpty(f.Secret))
            {
                f.MyId = Random(20);
                f.Secret = Random(32);
                f.Save();
            }
            return f;
        }

        static string Random(int bytes)
        {
            var b = new byte[bytes];
            using var rng = RandomNumberGenerator.Create();
            rng.GetBytes(b);
            return Hex(b);
        }

        static string Hex(byte[] bytes) => string.Concat(bytes.Select(b => b.ToString("x2")));
    }
}
