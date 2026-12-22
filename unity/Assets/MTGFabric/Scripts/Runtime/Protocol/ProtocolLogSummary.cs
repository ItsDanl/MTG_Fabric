using System;
using System.Globalization;

namespace MTGFabric.Protocol
{
    /// <summary>
    /// Routine diagnostics can be shared in a support bundle. Keep direction, a known category and
    /// size, never JSON, caller-provided field values or parser text. The transport's optional
    /// raw observer is separate; this does not alter the messages, session history or rejoin ticket.
    /// </summary>
    public static class ProtocolLogSummary
    {
        public static string Wire(string frame)
        {
            if (frame == null || frame.Length < 2 || frame[1] != ' ' || (frame[0] != '<' && frame[0] != '>'))
                return "Unrecognized protocol frame.";
            return (frame[0] == '<' ? "< " : "> ") + Describe(frame, 2);
        }

        public static string Send(string line) => "send " + Describe(line ?? "", 0);

        public static string Unreadable(int length) =>
            "Ignored a message the client could not read " + Size(length) + ".";

        static string Size(int length) => "(" + length.ToString(CultureInfo.InvariantCulture) + " chars)";

        static string Describe(string line, int offset)
        {
            // Recognize only the standard leading tag. This is a bounded hint, not validation or
            // a second JSON parse on every frame. Reordered, future or malformed tags stay generic.
            const string prefix = "{\"type\":\"";
            int start = offset + prefix.Length;
            string category = "unclassified";
            if (line.Length > start && string.CompareOrdinal(line, offset, prefix, 0, prefix.Length) == 0)
            {
                int end = line.IndexOf('"', start, Math.Min(24, line.Length - start));
                if (end > start)
                {
                    switch (line.Substring(start, end - start))
                    {
                        case "hello": case "join": case "rejoin": category = "handshake"; break;
                        case "lobby": case "lobbyDeck": case "lobbyStart": case "ready":
                        case "lobbyChat": case "lobbyNote": case "lobbyProfile": case "lobbySeat": case "lobbyDeckCheck": case "lobbyFriend": case "lobbyFriends": case "lobbyFriendSeen": category = "lobby"; break;
                        case "state": case "openView": case "presence": category = "table"; break;
                        case "prompt": case "buttons": case "selection": case "request": category = "decision"; break;
                        case "action": case "reply": case "concedeFor": category = "input"; break;
                        case "error": case "message": case "deckReport": category = "notice"; break;
                        case "gameOver": case "finishGame": case "afterGameEnd": category = "end"; break;
                        case "glossary": case "log": case "fx": case "emote": case "devBoard": category = "event"; break;
                    }
                }
            }
            return category + " " + Size(line.Length - offset);
        }
    }
}
