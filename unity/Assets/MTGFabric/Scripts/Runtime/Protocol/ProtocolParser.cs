using System;
using System.Collections.Generic;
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
                json = JObject.Parse(line);
            }
            catch (JsonException e)
            {
                throw new FormatException("Not valid JSON: " + Shorten(line), e);
            }

            string type = (string)json["type"];
            if (string.IsNullOrEmpty(type)) throw new FormatException("Message without \"type\": " + Shorten(line));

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
                case "lobby": msg = json.ToObject<LobbyMessage>(Serializer); break;
                case "lobbyChat": msg = json.ToObject<LobbyChatMessage>(Serializer); break;
                case "lobbyNote": msg = json.ToObject<LobbyNoteMessage>(Serializer); break;
                case "lobbyFriend": msg = json.ToObject<LobbyFriendMessage>(Serializer); break;
                case "lobbyFriendSeen": msg = json.ToObject<LobbyFriendSeenMessage>(Serializer); break;
                case "lobbyDeckCheck": msg = json.ToObject<LobbyDeckCheckMessage>(Serializer); break;
                case "devBoard": msg = json.ToObject<DevBoardMessage>(Serializer); break;
                case "presence": msg = json.ToObject<PresenceMessage>(Serializer); break;
                case "message":
                case "error":
                case "alertUser":
                case "flashIncorrectAction":
                case "afterGameEnd":
                case "finishGame":
                    msg = json.ToObject<NoticeMessage>(Serializer); break;
                default: msg = new UnknownMessage(); break;
            }
            msg.type = type;
            msg.Raw = json;
            return msg;
        }

        static string Shorten(string s) => s == null ? "<null>" : (s.Length > 200 ? s.Substring(0, 200) + "..." : s);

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
        public static string LobbyDeck(string deckText, string deckName, string commander, int bracket = 0, PublicSeatCosmetics cosmetics = null)
        {
            var o = new JObject { ["type"] = "lobbyDeck", ["deckText"] = deckText, ["deckName"] = deckName,
                ["commander"] = commander, ["bracket"] = bracket };
            if (cosmetics != null) o["cosmetics"] = cosmetics.ToWire();
            return o.ToString(Newtonsoft.Json.Formatting.None);
        }

        /// <summary>Lobby: how I look to the others, and my name (null or empty keeps the one I joined with).</summary>
        public static string LobbyProfile(PlayerProfile profile, string name = null)
        {
            var o = new JObject { ["type"] = "lobbyProfile", ["profile"] = profile.ToWire() };
            if (!string.IsNullOrEmpty(name)) o["name"] = name;
            return o.ToString(Newtonsoft.Json.Formatting.None);
        }

        public static string LobbyChat(string text) =>
            new JObject { ["type"] = "lobbyChat", ["text"] = text }.ToString(Newtonsoft.Json.Formatting.None);

        /// <summary>Lobby (host only): make a seat "open" or "closed". A player sitting there is removed.</summary>
        public static string LobbySeatTo(int seat, string to) =>
            new JObject { ["type"] = "lobbySeat", ["seat"] = seat, ["to"] = to }.ToString(Newtonsoft.Json.Formatting.None);

        /// <summary>Lobby (host only): the computer plays this deck in that seat.</summary>
        public static string LobbySeatComputer(int seat, string deckText, string deckName, string commander, int bracket = 0) =>
            new JObject { ["type"] = "lobbySeat", ["seat"] = seat, ["to"] = "ai", ["deckText"] = deckText, ["deckName"] = deckName,
                ["commander"] = commander, ["bracket"] = bracket }.ToString(Newtonsoft.Json.Formatting.None);

        /// <summary>Lobby: the host may invite me by name from now on.</summary>
        public static string LobbyFriend(string key) =>
            new JObject { ["type"] = "lobbyFriend", ["key"] = key }.ToString(Newtonsoft.Json.Formatting.None);

        /// <summary>Lobby (host only): the friends who may see this table from their menu, and the ones invited to it.</summary>
        public static string LobbyFriends(System.Collections.Generic.IEnumerable<string> known, System.Collections.Generic.IEnumerable<string> invited) =>
            new JObject { ["type"] = "lobbyFriends", ["known"] = new JArray(known), ["invited"] = new JArray(invited) }.ToString(Newtonsoft.Json.Formatting.None);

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
