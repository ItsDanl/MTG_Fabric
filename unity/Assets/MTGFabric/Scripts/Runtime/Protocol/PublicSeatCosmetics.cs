using System;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace MTGFabric.Protocol
{
    // Wire v1 is an allowlisted catalogue, not serialized preferences, files or player IDs.
    [JsonConverter(typeof(PublicSeatCosmeticsConverter))]
    public sealed class PublicSeatCosmetics
    {
        public string mat { get; }
        public string icon { get; }
        public string sleeve { get; }

        public PublicSeatCosmetics(string mat, string icon, string sleeve)
        {
            this.mat = mat == "astral" ? "astral" : "stone";
            this.icon = icon == "owl" ? "owl" : "plain";
            this.sleeve = sleeve == "tideweave" || sleeve == "emberglass" || sleeve == "moonveil" ? sleeve : "compass";
        }

        public static PublicSeatCosmetics ForOtherSeat(StateMessage state,
            System.Collections.Generic.HashSet<int> local, PlayerState player, bool live)
        {
            if (!live || state?.players == null || state.gameOver || player?.cosmetics == null ||
                player.id < 0 || player.lost || local == null || local.Count != 1 || local.Contains(player.id)) return null;
            bool ownFound = false, otherFound = false;
            foreach (var row in state.players)
            {
                if (row == null) continue;
                if (local.Contains(row.id))
                {
                    if (row.id < 0 || ownFound) return null;
                    ownFound = true;
                }
                if (row.id == player.id)
                {
                    if (otherFound || !ReferenceEquals(row, player)) return null;
                    otherFound = true;
                }
            }
            return ownFound && otherFound ? player.cosmetics : null;
        }

        public static void AddJoinAppearance(JObject join, HelloMessage hello,
            Func<PublicSeatCosmetics> verifiedCommanderDeck, Func<PublicSeatCosmetics> profile)
        {
            if (join == null || hello?.seatCosmeticsV1 != true ||
                hello.protocolVersion != ProtocolParser.SupportedProtocolVersion) return;
            var appearance = (hello.gameType == "Commander" ? verifiedCommanderDeck?.Invoke() : null) ?? profile?.Invoke();
            if (appearance != null) join["cosmetics"] = appearance.ToWire();
        }

        public static bool CanReuseVerifiedBoard(string previousGame, HelloMessage hello, string previousLine, string replayLine) =>
            hello?.seatCosmeticsV1 == true && hello.protocolVersion == ProtocolParser.SupportedProtocolVersion &&
            !string.IsNullOrEmpty(previousGame) && hello.gameId == previousGame &&
            !string.IsNullOrEmpty(previousLine) && previousLine == replayLine;

        public JObject ToWire() => new JObject { ["mat"] = mat, ["icon"] = icon, ["sleeve"] = sleeve };
    }

    public sealed class PublicSeatCosmeticsConverter : JsonConverter
    {
        public override bool CanConvert(Type t) => t == typeof(PublicSeatCosmetics);
        public override object ReadJson(JsonReader reader, Type t, object existing, JsonSerializer serializer)
        {
            if (reader.TokenType == JsonToken.Null) return null;
            var token = JToken.ReadFrom(reader);
            if (!(token is JObject o)) return null;
            string Id(string key) => o[key]?.Type == JTokenType.String ? (string)o[key] : null;
            return new PublicSeatCosmetics(Id("mat"), Id("icon"), Id("sleeve"));
        }
        public override void WriteJson(JsonWriter writer, object value, JsonSerializer serializer)
        {
            if (value is PublicSeatCosmetics style) style.ToWire().WriteTo(writer);
            else writer.WriteNull();
        }
    }
}
