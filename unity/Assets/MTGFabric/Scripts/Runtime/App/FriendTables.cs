using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using MTGFabric.Engine;
using MTGFabric.Game;
using MTGFabric.Protocol;
using MTGFabric.UI;
using UnityEngine;

namespace MTGFabric.App
{
    /// <summary>
    /// Inviting friends by name. In a lobby: the host learns who its players are and says whom it invites; a player
    /// tells the host "remember me" and remembers where the table was. In the menu: looks now and then whether one of
    /// those hosts has a table open and invites you.
    /// </summary>
    public sealed class FriendTables
    {
        const float LookEvery = 8, SeenFor = 25;

        public readonly Friends Book;
        /// <summary>A host invites you. Raised once per table.</summary>
        public event Action<Friends.Host, TableInfo> Invited;
        /// <summary>That host's table is gone, or doesn't invite you any more.</summary>
        public event Action<string> Withdrawn;

        // The lobby you host.
        GameSession session;
        bool hosting;
        readonly HashSet<string> invited = new HashSet<string>();
        readonly Dictionary<string, float> seen = new Dictionary<string, float>();
        readonly Dictionary<int, string> atTable = new Dictionary<int, string>();
        readonly Dictionary<string, string> savedAs = new Dictionary<string, string>();
        bool introduced;

        // The table you joined.
        List<string> joinedAt = new List<string>();
        int joinedPort;

        // Looking for tables, from the menu.
        readonly ConcurrentQueue<(Friends.Host host, TableInfo table)> answers = new ConcurrentQueue<(Friends.Host, TableInfo)>();
        readonly Dictionary<string, string> told = new Dictionary<string, string>(); // host -> the table you were told about
        readonly Dictionary<string, int> missed = new Dictionary<string, int>(); // host -> looks in a row without an answer
        Task looking;
        float lookAt;

        public FriendTables(Friends book) => Book = book;

        /// <summary>Goes up when the list a host sees may have changed.</summary>
        public int Version { get; private set; }

        public bool IsInvited(Friends.Friend f) => invited.Contains(f.Key);
        public bool InMenu(Friends.Friend f) => seen.TryGetValue(f.Key, out float at) && Time.realtimeSinceStartup - at < SeenFor;
        public bool AtTable(Friends.Friend f) => atTable.ContainsValue(f.Key);

        public void Invite(Friends.Friend f)
        {
            invited.Add(f.Key);
            Tell();
        }

        public void Forget(Friends.Friend f)
        {
            invited.Remove(f.Key);
            Book.Forget(f.Key);
            Tell();
        }

        void Tell()
        {
            Version++;
            session?.SendLobbyFriends(Book.People.Select(p => p.Key), invited);
        }

        /// <summary>Where the table is that you are about to join, so it can be found again.</summary>
        public void Joining(IEnumerable<string> addresses, int port)
        {
            joinedAt = addresses.ToList();
            joinedPort = port;
        }

        /// <summary>Every frame: the lobby this PC is in (null = none).</summary>
        public void Tick(GameSession s, bool host, string connectedTo)
        {
            if (s?.Lobby == null || s.State != null) s = null;
            if (session != s)
            {
                if (session != null) { session.LobbyFriend -= Met; session.LobbyFriendSeen -= Saw; }
                session = s;
                hosting = host;
                introduced = false;
                invited.Clear(); seen.Clear(); atTable.Clear(); savedAs.Clear();
                if (s != null) { s.LobbyFriend += Met; s.LobbyFriendSeen += Saw; }
            }
            if (s == null) return;
            if (!introduced)
            {
                introduced = true;
                if (host) Tell();
                else if (!string.IsNullOrEmpty(s.Lobby.hostId)) s.SendLobbyFriend(Book.KeyFor(s.Lobby.hostId));
            }
            if (host) KeepPlayers(s.Lobby);
            else KeepHost(s.Lobby, connectedTo);
        }

        void Met(LobbyFriendMessage m)
        {
            if (!hosting || string.IsNullOrEmpty(m.key)) return;
            atTable[m.seat] = m.key;
            KeepPlayers(session.Lobby);
            Tell();
        }

        void Saw(string key)
        {
            if (!Book.People.Any(p => p.Key == key)) return;
            seen[key] = Time.realtimeSinceStartup;
            Version++;
        }

        /// <summary>The host's list follows what its players look like and who left.</summary>
        void KeepPlayers(LobbyMessage lobby)
        {
            foreach (int number in atTable.Keys.ToList())
            {
                var seat = lobby.seats.Find(x => x.seat == number);
                if (seat == null || CommanderLobbyStyle.StateOf(seat) != "player")
                {
                    invited.Remove(atTable[number]); // they came and left: inviting them again is a new press
                    atTable.Remove(number);
                    Tell();
                    continue;
                }
                string look = seat.name + "\n" + seat.profile?.ToWire();
                if (savedAs.TryGetValue(atTable[number], out string before) && before == look) continue;
                savedAs[atTable[number]] = look;
                Book.Remember(atTable[number], CommanderLobbyStyle.DisplayLabel(seat.name, "A friend"), seat.profile, DateTime.UtcNow);
                Version++;
            }
        }

        void KeepHost(LobbyMessage lobby, string connectedTo)
        {
            var seat = lobby.seats.Find(x => x.seat == lobby.host);
            if (string.IsNullOrEmpty(lobby.hostId) || seat == null || joinedAt.Count == 0) return;
            string look = seat.name + "\n" + seat.profile?.ToWire();
            if (savedAs.TryGetValue(lobby.hostId, out string before) && before == look) return;
            savedAs[lobby.hostId] = look;
            Book.RememberHost(lobby.hostId, CommanderLobbyStyle.DisplayLabel(seat.name, "A friend"), seat.profile,
                new[] { connectedTo }.Where(a => !string.IsNullOrEmpty(a)).Concat(joinedAt), joinedPort, DateTime.UtcNow);
        }

        /// <summary>Every frame in the menu (nothing else happens there): asks the hosts you know, in the background.</summary>
        public void LookForTables(bool inMenu)
        {
            while (answers.TryDequeue(out var a))
            {
                if (!inMenu) continue;
                // One lost answer is only the network: the table counts as gone after three.
                int misses = missed[a.host.Id] = a.table != null ? 0 : (missed.TryGetValue(a.host.Id, out int m) ? m : 0) + 1;
                if (misses == 1 || misses == 2) continue;
                bool invites = a.table?.invited == true && a.table.open > 0;
                if (!invites)
                {
                    if (told.Remove(a.host.Id)) Withdrawn?.Invoke(a.host.Id);
                    continue;
                }
                if (told.TryGetValue(a.host.Id, out string code) && code == a.table.code) continue; // "Not now" stays no
                told[a.host.Id] = a.table.code;
                Invited?.Invoke(a.host, a.table);
            }
            if (!inMenu || Book.Hosts.Count == 0 || looking != null && !looking.IsCompleted || Time.realtimeSinceStartup < lookAt) return;
            lookAt = Time.realtimeSinceStartup + LookEvery;
            looking = Task.WhenAll(Book.Hosts.Select(async h =>
                answers.Enqueue((h, await TableLook.AsFriend(h.Addresses, h.Port, Book.KeyFor(h.Id)).ConfigureAwait(false)))).ToArray());
        }
    }
}
