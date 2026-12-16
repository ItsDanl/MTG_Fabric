using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace MTGFabric.Protocol
{
    /// <summary>
    /// Turns one JSON line from the Forge bridge into a typed message, and builds the JSON lines we send back.
    /// Pure C#: safe to call from any thread.
    /// </summary>
    public static class ProtocolParser
    {
        /// <summary>The bridge protocol version this client understands (HumanGameServer.PROTOCOL_VERSION).</summary>
        public const int SupportedProtocolVersion = 2;
        public const int LobbyChatVersion = 1;
        public const int LobbyChatTextLimit = 280;
        public const int LobbyChatNameLimit = 24;
        const int LobbyChatUtf8Limit = 1024;

        internal static bool IsPrivateLobbyChatType(string type) =>
            type != null && type.StartsWith("lobbyChat", StringComparison.OrdinalIgnoreCase);

        // Reject ambiguity before classifying a frame as ordinary or eligible for raw logging.
        static readonly JsonLoadSettings UniqueProperties = new JsonLoadSettings
        {
            DuplicatePropertyNameHandling = DuplicatePropertyNameHandling.Error,
        };

        static readonly JsonSerializer Serializer = JsonSerializer.Create(new JsonSerializerSettings
        {
            MissingMemberHandling = MissingMemberHandling.Ignore, // new fields from the server must not break old clients
            NullValueHandling = NullValueHandling.Ignore,
        });

        /// <summary>Parses one line. Throws <see cref="FormatException"/> if it isn't a JSON object with a "type".</summary>
        public static ServerMessage Parse(string line)
        {
            JObject json;
            try
            {
                using var input = new StringReader(line);
                using var reader = new JsonTextReader(input) { DateParseHandling = DateParseHandling.None };
                json = JObject.Load(reader, UniqueProperties);
                // Match JObject.Parse's full-document check and trailing-comment behavior.
                // JsonTextReader rejects another root or any other trailing content.
                while (reader.Read()) { }
            }
            catch (JsonException)
            {
                throw new FormatException("Not valid protocol JSON.");
            }

            foreach (var property in json.Properties())
                if (property.Name != "type" && property.Name.Equals("type", StringComparison.OrdinalIgnoreCase))
                    throw new FormatException("Protocol message has an ambiguous type.");
            string type = json["type"]?.Type == JTokenType.String ? (string)json["type"] : null;
            if (string.IsNullOrEmpty(type)) throw new FormatException("Protocol message has no type.");

            ServerMessage msg;
            switch (type)
            {
                case "hello": msg = json.ToObject<HelloMessage>(Serializer); break;
                case "openView": msg = json.ToObject<OpenViewMessage>(Serializer); break;
                case "state": msg = json.ToObject<StateMessage>(Serializer); break;
                case "prompt": msg = json.ToObject<PromptMessage>(Serializer); break;
                case "buttons": msg = json.ToObject<ButtonsMessage>(Serializer); break;
                case "selection": msg = json.ToObject<SelectionMessage>(Serializer); break;
                case "request": msg = json.ToObject<RequestMessage>(Serializer); break;
                case "gameOver": msg = json.ToObject<GameOverMessage>(Serializer); break;
                case "deckReport": msg = json.ToObject<DeckReportMessage>(Serializer); break;
                case "glossary": msg = json.ToObject<GlossaryMessage>(Serializer); break;
                case "log": msg = json.ToObject<LogMessage>(Serializer); break;
                case "emote": msg = json.ToObject<EmoteMessage>(Serializer); break;
                case "fx": msg = json.ToObject<FxMessage>(Serializer); break;
                case "lobby":
                    var lobby = json.ToObject<LobbyMessage>(Serializer);
                    if (IsLobbyChatVersion(json["chatVersion"])) lobby.chatVersion = LobbyChatVersion;
                    msg = lobby;
                    break;
                case "lobbyStart": msg = new LobbyStartedMessage(); break;
                case "lobbyChatAck":
                    if (!IsLobbyChatVersion(json["version"])) return null;
                    msg = new LobbyChatAckMessage();
                    break;
                case "lobbyChat":
                    if (json["seat"]?.Type != JTokenType.Integer ||
                        !int.TryParse(json["seat"].ToString(Formatting.None), NumberStyles.None, CultureInfo.InvariantCulture, out int seat) ||
                        seat <= 0 || !TryLobbyChatText(JsonString(json["text"]), LobbyChatTextLimit, out string text))
                        return null;
                    if (!TryLobbyChatText(JsonString(json["name"]), LobbyChatNameLimit, out string name)) name = "Player " + seat;
                    msg = new LobbyChatMessage { seat = seat, name = name, text = text };
                    break;
                case "lobbyChatStatus":
                    string reason = JsonString(json["reason"]);
                    if (reason != "invalid" && reason != "rateLimited") return null;
                    msg = new LobbyChatStatusMessage { reason = reason };
                    break;
                case "devBoard": msg = json.ToObject<DevBoardMessage>(Serializer); break;
                case "presence": msg = json.ToObject<PresenceMessage>(Serializer); break;
                case "error":
                    var error = json.ToObject<NoticeMessage>(Serializer);
                    // Never coerce a string, number, or differently cased field into a terminal marker.
                    error.lobbyClosed = json["lobbyClosed"]?.Type == JTokenType.Boolean && (bool)json["lobbyClosed"];
                    msg = error;
                    break;
                case "message":
                case "alertUser":
                case "flashIncorrectAction":
                case "afterGameEnd":
                case "finishGame":
                    msg = json.ToObject<NoticeMessage>(Serializer); break;
                default:
                    if (IsPrivateLobbyChatType(type)) return null;
                    msg = new UnknownMessage();
                    break;
            }
            msg.type = type;
            if (msg is not PrivateLobbyChatMessage) msg.Raw = json;
            return msg;
        }

        static bool IsLobbyChatVersion(JToken value) => value?.Type == JTokenType.Integer &&
            JToken.DeepEquals(value, new JValue(LobbyChatVersion));

        static string JsonString(JToken value) => value?.Type == JTokenType.String ? (string)value : null;

        /// <summary>Single logical line of printable Unicode. Reject escapes before TextMeshPro can expand them.</summary>
        public static bool TryLobbyChatText(string value, int limit, out string text)
        {
            text = null;
            if (string.IsNullOrEmpty(value) || value.Length > limit) return false;
            for (int i = 0; i < value.Length; i++)
            {
                char c = value[i];
                if (c == '\\' || char.IsLowSurrogate(c)) return false;
                int width = char.IsHighSurrogate(c) ? 2 : 1;
                if (width == 2 && (i + 1 == value.Length || !char.IsLowSurrogate(value[i + 1]))) return false;
                var category = CharUnicodeInfo.GetUnicodeCategory(value, i);
                if (category is UnicodeCategory.Control or UnicodeCategory.Format or
                    UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator) return false;
                i += width - 1;
            }
            string trimmed = value.Trim(' ');
            if (trimmed.Length == 0 || Encoding.UTF8.GetByteCount(trimmed) > LobbyChatUtf8Limit) return false;
            text = trimmed;
            return true;
        }

        // ------------------------------------------------------------------
        //  Client → server
        // ------------------------------------------------------------------

        public static string Action(string action, Action<JObject> extra = null)
        {
            var o = new JObject { ["type"] = "action", ["action"] = action };
            extra?.Invoke(o);
            return o.ToString(Formatting.None);
        }

        public static string Ok() => Action("ok");
        public static string Cancel() => Action("cancel");
        public static string SelectCard(int cardId) => Action("selectCard", o => o["cardId"] = cardId);
        public static string SelectPlayer(int playerId) => Action("selectPlayer", o => o["playerId"] = playerId);
        public static string SelectStackItem(int stackId) => Action("selectStackItem", o => o["stackId"] = stackId);
        public static string UseMana(string color) => Action("useMana", o => o["color"] = color);
        public static string AlphaStrike() => Action("alphaStrike");
        public static string Undo() => Action("undo");

        /// <summary>Lobby: the deck I'll play (its text, name and commander, for the others to see).</summary>
        public static string LobbyDeck(string deckText, string deckName, string commander, int bracket = 0) =>
            new JObject { ["type"] = "lobbyDeck", ["deckText"] = deckText, ["deckName"] = deckName, ["commander"] = commander, ["bracket"] = bracket }
                .ToString(Newtonsoft.Json.Formatting.None);

        public static string LobbyChatOptIn() =>
            new JObject { ["type"] = "lobbyChatOptIn", ["version"] = LobbyChatVersion }.ToString(Formatting.None);

        public static string LobbyChatSend(string text) =>
            new JObject { ["type"] = "lobbyChatSend", ["text"] = text }.ToString(Formatting.None);

        /// <summary>Lobby (host only): start with the players who are here.</summary>
        public static string LobbyStart() =>
            new JObject { ["type"] = "lobbyStart" }.ToString(Newtonsoft.Json.Formatting.None);

        /// <summary>Lobby: I'm ready (or not any more).</summary>
        public static string Ready(bool ready) =>
            new JObject { ["type"] = "ready", ["ready"] = ready }.ToString(Newtonsoft.Json.Formatting.None);
        public static string Concede() => Action("concede");

        /// <summary>Concede another player's seat while they're away (only the host, or anyone while the host is away).</summary>
        public static string ConcedeFor(int seat) =>
            new JObject { ["type"] = "concedeFor", ["seat"] = seat }.ToString(Formatting.None);

        public static string SetPhaseStops(IEnumerable<string> myTurn, IEnumerable<string> othersTurns) =>
            Action("setPhaseStops", o =>
            {
                o["myTurn"] = new JArray(myTurn);
                o["othersTurns"] = new JArray(othersTurns);
            });

        /// <summary>Reply to a request. <paramref name="body"/> holds the kind-specific fields (index, indices, value, ...).</summary>
        public static string Reply(int requestId, JObject body)
        {
            var o = body != null ? (JObject)body.DeepClone() : new JObject();
            o["type"] = "reply";
            o["requestId"] = requestId;
            return o.ToString(Formatting.None);
        }

        public static string ReplyIndex(int requestId, int index) => Reply(requestId, new JObject { ["index"] = index });
        public static string ReplyIndices(int requestId, IEnumerable<int> indices) => Reply(requestId, new JObject { ["indices"] = new JArray(indices) });
        public static string ReplyValue(int requestId, string value) => Reply(requestId, new JObject { ["value"] = value });
        /// <summary>An empty reply: the server uses Forge's default (used for damage assignment until its UI exists).</summary>
        public static string ReplyDefault(int requestId) => Reply(requestId, new JObject());
    }
}
