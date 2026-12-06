using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;

namespace MTGFabric.Engine
{
    /// <summary>
    /// One code that holds everything a friend needs to join: the host's addresses (home network, VPN such as
    /// Tailscale, public internet; tried in that order), the port and the join code.
    /// Written like "FAB-K7QM-2XPA-…" with the join code's alphabet (no 0/O, 1/I) and a check value, so a mistyped
    /// code is reported instead of failing to connect. Pure C#, unit-tested.
    ///
    /// Bytes: version (1) · address count (1) · addresses (4 each, IPv4) · port (2) · join code (4: six 5-bit letters)
    /// · check (1: sum of the bytes before it).
    /// </summary>
    public static class InviteCode
    {
        public const string Prefix = "FAB";
        const string Letters = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789"; // same as the join code: 32 letters = 5 bits each
        const byte Version = 1;
        public const int MaxAddresses = 5;

        /// <summary>
        /// The invite code for this PC: its addresses (home network, VPN, then <paramref name="external"/>, the
        /// router's public one when known) + port + join code.
        /// </summary>
        public static string ForThisPc(int port, string joinCode, IPAddress external = null)
        {
            var addresses = System.Net.NetworkInformation.NetworkInterface.GetAllNetworkInterfaces()
                .Where(n => n.OperationalStatus == System.Net.NetworkInformation.OperationalStatus.Up)
                .SelectMany(n => n.GetIPProperties().UnicastAddresses)
                .Select(a => a.Address)
                .Where(a => a.AddressFamily == AddressFamily.InterNetwork && !IPAddress.IsLoopback(a) && a.GetAddressBytes()[0] != 169)
                .OrderBy(Rank)
                .ToList();
            if (external != null) addresses.Add(external);
            return Encode(addresses.Distinct().Take(MaxAddresses), port, joinCode);
        }

        /// <summary>A random join code: six letters/digits without look-alikes (0/O, 1/I).</summary>
        public static string NewJoinCode()
        {
            const string letters = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";
            var rng = new Random();
            return new string(Enumerable.Range(0, 6).Select(_ => letters[rng.Next(letters.Length)]).ToArray());
        }

        public sealed class Invite
        {
            public List<IPAddress> Addresses = new List<IPAddress>();
            public int Port;
            public string JoinCode;
        }

        public static string Encode(IEnumerable<IPAddress> addresses, int port, string joinCode)
        {
            var list = addresses.Where(a => a != null && a.AddressFamily == AddressFamily.InterNetwork)
                .Distinct().Take(MaxAddresses).ToList();
            if (joinCode == null || joinCode.Length != 6) throw new ArgumentException("The join code must be 6 letters.");
            var bytes = new List<byte> { Version, (byte)list.Count };
            foreach (var a in list) bytes.AddRange(a.GetAddressBytes());
            bytes.Add((byte)(port >> 8));
            bytes.Add((byte)port);
            uint code = 0;
            foreach (char c in joinCode.ToUpperInvariant())
            {
                int i = Letters.IndexOf(c);
                if (i < 0) throw new ArgumentException("The join code has a letter outside the alphabet: " + c);
                code = (code << 5) | (uint)i;
            }
            bytes.Add((byte)(code >> 24));
            bytes.Add((byte)(code >> 16));
            bytes.Add((byte)(code >> 8));
            bytes.Add((byte)code);
            bytes.Add(Check(bytes));

            string body = ToLetters(bytes.ToArray());
            var sb = new StringBuilder(Prefix);
            for (int i = 0; i < body.Length; i += 4) sb.Append('-').Append(body, i, Math.Min(4, body.Length - i));
            return sb.ToString();
        }

        /// <summary>Reads a code (spaces, dashes and case don't matter). Null with <paramref name="error"/> set if it isn't valid.</summary>
        public static Invite Decode(string text, out string error)
        {
            error = null;
            string s = new string((text ?? "").ToUpperInvariant().Where(char.IsLetterOrDigit).ToArray());
            if (!s.StartsWith(Prefix)) { error = "That isn't an invite code (they start with FAB)."; return null; }
            s = s.Substring(Prefix.Length);
            byte[] bytes = FromLetters(s);
            if (bytes == null) { error = "The invite code has a typo (it uses no 0, O, 1 or I)."; return null; }
            if (bytes.Length < 2 + 2 + 4 + 1) { error = "The invite code is incomplete."; return null; }
            if (bytes[0] != Version) { error = "This invite code is from a different version of the game."; return null; }
            int n = bytes[1];
            int length = 2 + 4 * n + 2 + 4 + 1;
            if (n > MaxAddresses || bytes.Length < length) { error = "The invite code is incomplete."; return null; }
            if (Check(bytes.Take(length - 1)) != bytes[length - 1]) { error = "The invite code has a typo (its check doesn't match)."; return null; }
            var invite = new Invite();
            for (int i = 0; i < n; i++) invite.Addresses.Add(new IPAddress(bytes.Skip(2 + 4 * i).Take(4).ToArray()));
            int p = 2 + 4 * n;
            invite.Port = (bytes[p] << 8) | bytes[p + 1];
            uint code = ((uint)bytes[p + 2] << 24) | ((uint)bytes[p + 3] << 16) | ((uint)bytes[p + 4] << 8) | bytes[p + 5];
            var letters = new char[6];
            for (int i = 5; i >= 0; i--) { letters[i] = Letters[(int)(code & 31)]; code >>= 5; }
            invite.JoinCode = new string(letters);
            return invite;
        }

        /// <summary>
        /// The order a friend's game tries the addresses: home network first (fast when you're in the same house),
        /// then VPN-style addresses (Tailscale 100.64/10 and others), public internet last.
        /// </summary>
        public static int Rank(IPAddress a)
        {
            byte[] b = a.GetAddressBytes();
            bool home = b[0] == 10 || (b[0] == 172 && b[1] >= 16 && b[1] <= 31) || (b[0] == 192 && b[1] == 168);
            bool vpn = b[0] == 100 && b[1] >= 64 && b[1] <= 127;
            return home ? 0 : vpn ? 1 : 2;
        }

        static byte Check(IEnumerable<byte> bytes)
        {
            int sum = 0x5A;
            foreach (byte b in bytes) sum = (sum * 31 + b) & 0xFF;
            return (byte)sum;
        }

        static string ToLetters(byte[] bytes)
        {
            var sb = new StringBuilder();
            int buffer = 0, bits = 0;
            foreach (byte b in bytes)
            {
                buffer = (buffer << 8) | b;
                bits += 8;
                while (bits >= 5) { sb.Append(Letters[(buffer >> (bits - 5)) & 31]); bits -= 5; }
                buffer &= (1 << bits) - 1; // keep only the bits not yet written
            }
            if (bits > 0) sb.Append(Letters[(buffer << (5 - bits)) & 31]);
            return sb.ToString();
        }

        static byte[] FromLetters(string s)
        {
            var bytes = new List<byte>();
            int buffer = 0, bits = 0;
            foreach (char c in s)
            {
                int v = Letters.IndexOf(c);
                if (v < 0) return null;
                buffer = (buffer << 5) | v;
                bits += 5;
                if (bits >= 8) { bytes.Add((byte)(buffer >> (bits - 8))); bits -= 8; buffer &= (1 << bits) - 1; }
            }
            return bytes.ToArray();
        }
    }
}
