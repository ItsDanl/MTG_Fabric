using System.Globalization;
using System.Text;

namespace MTGFabric.UI
{
    /// <summary>Presentation only. These roles never change what the existing lobby controls can do.</summary>
    public static class CommanderLobbyStyle
    {
        public enum SeatState { Waiting, ChoosingDeck, NotReady, Ready, Computer, Disconnected }
        public enum PrimaryAction { None, Ready, Start }

        public const string ReadyInk = "#9FE5EB";
        public const string ReadyInlay = "#19383F";
        public const string QuietInk = "#B0BDCE";
        public const string QuietInlay = "#202D40";

        public static bool AppliesTo(string lobbyMode) =>
            string.Equals(lobbyMode, "Commander", System.StringComparison.Ordinal);

        public static SeatState SeatStatus(bool ai, bool vacant, bool ready, bool hasDeck, bool connected = true) =>
            ai ? SeatState.Computer : vacant ? SeatState.Waiting : !connected ? SeatState.Disconnected : ready ? SeatState.Ready :
            hasDeck ? SeatState.NotReady : SeatState.ChoosingDeck;

        public static string StatusLabel(SeatState state) => state switch
        {
            SeatState.Ready => "Ready",
            SeatState.ChoosingDeck => "Choosing a deck",
            SeatState.NotReady => "Not ready",
            SeatState.Computer => "Computer",
            SeatState.Disconnected => "Disconnected",
            _ => "Waiting to join",
        };

        public static bool IsVacant(MTGFabric.Protocol.LobbySeat seat) =>
            !seat.ai && !seat.connected && !seat.ready && string.IsNullOrEmpty(seat.deckName) &&
            string.IsNullOrEmpty(seat.commander) && seat.bracket == 0 &&
            string.Equals(seat.name, "Waiting for a player", System.StringComparison.Ordinal);

        public static string ProgressLabel(bool canStart, bool host, int empty, int notReady, bool disconnected)
        {
            if (disconnected) return "A player disconnected. Waiting for the lobby to update.";
            if (canStart && notReady == 0)
                return empty == 0 ? "Everyone is ready. Starting..."
                    : host ? "Everyone here is ready  ·  START now, or wait for more players"
                           : "Everyone here is ready  ·  waiting for the host to start";
            return notReady > 0 ? "Waiting for everyone to be ready  ·  " + notReady + " to go"
                                : empty == 0 ? "Waiting for the lobby to confirm readiness."
                : host ? "Waiting for players to join. Send them the invite code."
                       : "Waiting for players to join.";
        }

        public static PrimaryAction Primary(bool ready, bool readyEnabled, bool startVisible, bool startEnabled) =>
            !ready && readyEnabled ? PrimaryAction.Ready :
            startVisible && startEnabled ? PrimaryAction.Start : PrimaryAction.None;

        /// <summary>One inert display line. The original names are still used by the lobby and as deck identifiers.</summary>
        public static string DisplayLabel(string label, string fallback = "")
        {
            if (string.IsNullOrEmpty(label)) return fallback;
            const int limit = 96;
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
