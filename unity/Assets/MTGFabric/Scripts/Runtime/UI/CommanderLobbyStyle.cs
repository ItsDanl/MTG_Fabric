using System.Collections.Generic;
using System.Globalization;
using System.Text;
using MTGFabric.Protocol;

namespace MTGFabric.UI
{
    /// <summary>The lobby's words. They only describe what the engine said; the engine decides.</summary>
    public static class CommanderLobbyStyle
    {
        public static bool AppliesTo(string lobbyMode) =>
            string.Equals(lobbyMode, "Commander", System.StringComparison.Ordinal);

        /// <summary>"player", "ai", "open" or "closed", also for an engine from before it told us.</summary>
        public static string StateOf(LobbySeat seat) =>
            !string.IsNullOrEmpty(seat.state) ? seat.state : seat.ai ? "ai" : IsVacant(seat) ? "open" : "player";

        /// <summary>A player who is ready with a deck that passed (an older engine says nothing about the deck).</summary>
        public static bool IsReady(LobbySeat seat) => StateOf(seat) == "player" && seat.connected && seat.ready &&
            (string.IsNullOrEmpty(seat.deckState) || seat.deckState == "ok");

        /// <summary>The words at the foot of a seat's banner.</summary>
        public static string SeatLabel(LobbySeat seat)
        {
            string state = StateOf(seat);
            if (state == "open") return "Open";
            if (state == "closed") return "Closed";
            if (seat.deckState == "checking") return "Checking deck";
            if (seat.deckState == "problem") return "Deck can't be played";
            if (state == "ai") return "Computer player";
            if (!seat.connected) return "Disconnected";
            return seat.ready ? "Ready" : string.IsNullOrEmpty(seat.deckName) ? "Choosing a deck" : "Not ready";
        }

        /// <summary>The seat's label where it says something the banner doesn't already show; otherwise "".</summary>
        public static string SeatNews(LobbySeat seat)
        {
            string label = SeatLabel(seat);
            return label == "Not ready" || label == "Computer player" ? "" : label;
        }

        /// <summary>The one line that says what the table is waiting for, most useful thing first.</summary>
        /// <param name="problem">What Forge said is wrong with your deck, if it said so.</param>
        public static string StatusLine(LobbyMessage lobby, bool host, bool haveDecks, string problem)
        {
            var me = lobby.seats.Find(s => s.seat == lobby.you);
            if (!haveDecks) return "You have no Commander deck yet. Leave, then import or build one under Decks.";
            if (me != null && me.deckState == "problem")
            {
                // Forge words most of them to follow the deck's name ("contains one or more cards that ...").
                string why = DisplayLabel(problem, "Pick another one, or fix it in the deck editor.", 240);
                return (char.IsLower(why[0]) ? "Your deck " : "Your deck can't be played. ") + why;
            }

            var waiting = new List<string>();
            int open = 0, playing = 0;
            LobbySeat computer = null;
            foreach (var seat in lobby.seats)
            {
                string state = StateOf(seat);
                if (state == "open") open++;
                if (state == "player" || state == "ai") playing++;
                if (state == "ai" && (seat.deckState == "checking" || seat.deckState == "problem")) computer = seat;
                if (state == "player" && !IsReady(seat))
                {
                    if (seat.seat == lobby.you) waiting.Insert(0, "you");
                    else waiting.Add(DisplayLabel(seat.name, "Player " + seat.seat));
                }
            }
            if (waiting.Count > 0)
            {
                if (me != null && me.deckState == "checking" && waiting.Count == 1 && waiting[0] == "you") return "Checking your deck";
                string last = waiting[waiting.Count - 1];
                waiting.RemoveAt(waiting.Count - 1);
                return "Waiting for " + (waiting.Count > 0 ? string.Join(", ", waiting) + " and " : "") + last;
            }
            if (computer != null)
                return computer.deckState == "checking" ? "Checking the computer's deck"
                    : host ? "The computer's deck can't be played. Pick another one for it." : "The host is picking a deck for the computer";
            if (playing < 2)
                return host ? open > 0 ? "Send a friend the invite, or add a computer player" : "Open a seat for a friend, or add a computer player"
                            : "Waiting for more players";
            if (lobby.canStart && open == 0) return "Everyone is ready. Starting";
            if (lobby.canStart) return host ? "Everyone is ready. Start now, or wait for more friends." : "Everyone is ready. Waiting for the host to start.";
            return "Waiting for more players";
        }

        /// <summary>An older engine's words for a seat nobody took.</summary>
        public static bool IsVacant(LobbySeat seat) =>
            !seat.ai && !seat.connected && !seat.ready && string.IsNullOrEmpty(seat.deckName) &&
            string.IsNullOrEmpty(seat.commander) && seat.bracket == 0 &&
            string.Equals(seat.name, "Waiting for a player", System.StringComparison.Ordinal);

        /// <summary>One inert display line. The original names are still used by the lobby and as deck identifiers.</summary>
        public static string DisplayLabel(string label, string fallback = "", int limit = 96)
        {
            if (string.IsNullOrEmpty(label)) return fallback;
            var result = new StringBuilder(System.Math.Min(label.Length, limit));
            int i = 0;
            for (; i < label.Length && result.Length < limit; i++)
            {
                char c = label[i];
                // TMP expands some backslash escapes even when parseCtrlCharacters and rich text are off.
                if (c == '\\') { result.Append('/'); continue; }
                if (char.IsLowSurrogate(c) || char.IsHighSurrogate(c) &&
                    (i + 1 >= label.Length || !char.IsLowSurrogate(label[i + 1])))
                {
                    result.Append(' ');
                    continue;
                }

                var category = CharUnicodeInfo.GetUnicodeCategory(label, i);
                if (category is UnicodeCategory.Control or UnicodeCategory.Format or
                    UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator)
                {
                    result.Append(' ');
                    if (char.IsHighSurrogate(c)) i++;
                    continue;
                }
                if (char.IsHighSurrogate(c))
                {
                    if (result.Length + 2 > limit) break;
                    result.Append(c).Append(label[++i]);
                }
                else result.Append(c);
            }
            string text = result.ToString().Trim();
            if (text.Length == 0) return fallback;
            return i < label.Length ? text + "…" : text;
        }
    }
}
