using System.Collections.Generic;
using MTGFabric.Protocol;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

namespace MTGFabric.Tests
{
    public sealed class PublicSeatCosmeticsTests
    {
        [TestCase("stone", "plain", "compass")]
        [TestCase("astral", "owl", "tideweave")]
        [TestCase("stone", "owl", "moonveil")]
        [TestCase("astral", "plain", "emberglass")]
        public void AllowedIdsRoundTripOnTheirRealPublicRow(string mat, string icon, string sleeve)
        {
            var value = new PublicSeatCosmetics(mat, icon, sleeve);
            var msg = JObject.Parse(ProtocolParser.LobbyDeck("1 Plains", "Test", null, 0, value));
            var style = (JObject)msg["cosmetics"];
            Assert.AreEqual(3, style.Count);
            var row = new JObject { ["seat"] = 4, ["connected"] = true, ["cosmetics"] = style.DeepClone() };
            var lobby = (LobbyMessage)ProtocolParser.Parse(new JObject { ["type"] = "lobby", ["seats"] = new JArray(row) }.ToString());
            Assert.AreEqual(mat, lobby.seats[0].cosmetics.mat);
            Assert.AreEqual(icon, lobby.seats[0].cosmetics.icon);
            Assert.AreEqual(sleeve, lobby.seats[0].cosmetics.sleeve);
            var state = (StateMessage)ProtocolParser.Parse(new JObject { ["type"] = "state", ["players"] =
                new JArray(new JObject { ["id"] = 23, ["cosmetics"] = style }) }.ToString());
            Assert.AreEqual(sleeve, state.players[0].cosmetics.sleeve);
            Assert.AreEqual(23, state.players[0].id);
        }

        [TestCase("[]")]
        [TestCase("true")]
        [TestCase("27")]
        [TestCase("null")]
        [TestCase("\"untrusted\"")]
        public void BadOptionalShapeDoesNotInvalidateBoard(string literal)
        {
            var board = (StateMessage)ProtocolParser.Parse("{\"type\":\"state\",\"players\":[{\"id\":6,\"cosmetics\":" + literal + "}]}");
            Assert.IsNull(board.players[0].cosmetics);
            Assert.AreEqual(6, board.players[0].id);
        }

        [Test] public void KeepOnlyThreeKnownFieldsAndNeverTreatInjectedOwnerAsIdentity()
        {
            var state = (StateMessage)ProtocolParser.Parse("{\"type\":\"state\",\"players\":[{\"id\":9,\"cosmetics\":{\"seat\":4,\"mat\":{},\"icon\":\"custom-file\",\"sleeve\":55,\"deck\":\"not-a-preset\"}}]}");
            var row = state.players[0];
            Assert.AreEqual(9, row.id);
            var payload = row.cosmetics.ToWire();
            Assert.AreEqual(3, payload.Count);
            Assert.AreEqual("stone", (string)payload["mat"]); Assert.AreEqual("plain", (string)payload["icon"]);
            Assert.AreEqual("compass", (string)payload["sleeve"]);
        }

        [Test] public void LegacyMessageDoesNotAddOrRequireCosmeticMetadata()
        {
            Assert.IsNull(JObject.Parse(ProtocolParser.LobbyDeck("one","two",null))["cosmetics"]);
            Assert.IsFalse(((HelloMessage)ProtocolParser.Parse("{\"type\":\"hello\"}")).seatCosmeticsV1);
            Assert.IsNull(((LobbyMessage)ProtocolParser.Parse("{\"type\":\"lobby\",\"seats\":[{}]}")).seats[0].cosmetics);
        }

        [TestCase("Commander", true, true, true, "moonveil")]
        [TestCase("Commander", true, true, false, "moonveil")]
        [TestCase("Commander", true, false, true, "tideweave")]
        [TestCase("Campaign", true, true, true, "tideweave")]
        [TestCase("Commander", false, true, true, null)]
        [TestCase("Commander", true, false, false, null)]
        public void FirstJoinUsesOnlyVerifiedCommanderStyleOrProfile(string mode, bool newer, bool held, bool defaults, string sleeve)
        {
            var join = new JObject { ["type"]="join", ["name"]="same", ["code"]="lobby", ["deckText"]="existing", ["claim"]="seat" };
            string original = join.ToString();
            int checkedDeck = 0, checkedDefaults = 0;
            PublicSeatCosmetics.AddJoinAppearance(join,
                new HelloMessage {gameType=mode, protocolVersion=ProtocolParser.SupportedProtocolVersion, seatCosmeticsV1=newer},
                () => { checkedDeck++; return held ? new PublicSeatCosmetics("astral","owl","moonveil") : null; },
                () => { checkedDefaults++; return defaults ? new PublicSeatCosmetics("stone","plain","tideweave") : null; });
            Assert.AreEqual(sleeve, (string)join["cosmetics"]?["sleeve"]);
            Assert.AreEqual(newer && mode=="Commander" ? 1 : 0, checkedDeck);
            Assert.AreEqual(newer && !(held && mode=="Commander") ? 1 : 0, checkedDefaults);
            join.Remove("cosmetics");
            Assert.AreEqual(original, join.ToString());
        }

        [TestCase("old", "old", "board", "board", true)]
        [TestCase("old", "replaced", "board", "board", false)]
        [TestCase("old", "old", "board", "changed", false)]
        [TestCase(null, null, "board", "board", false)]
        [TestCase("old", "old", null, null, false)]
        public void EqualBoardReplayOnlyRestoresStyleForSameKnownGame(string previous, string current, string old, string replay, bool show)
        {
            Assert.AreEqual(show, PublicSeatCosmetics.CanReuseVerifiedBoard(previous,
                new HelloMessage { gameId=current, seatCosmeticsV1=true, protocolVersion=ProtocolParser.SupportedProtocolVersion }, old, replay));
        }

        [TestCase("live",true)] [TestCase("stale",false)] [TestCase("ended",false)] [TestCase("lost",false)]
        [TestCase("absent",false)] [TestCase("duplicate",false)] [TestCase("other-copy",false)]
        [TestCase("multiseat",false)] [TestCase("own",false)] [TestCase("no-local-owner",false)]
        public void OnlyActualUniqueRemoteSeatOfFreshOwnedBoardCanPaint(string scenario, bool visible)
        {
            var mine = new PlayerState {id=41};
            var remote = new PlayerState {id=72, cosmetics=new PublicSeatCosmetics("astral","owl","tideweave")};
            var query = remote;
            var board = new StateMessage { players=new List<PlayerState>{mine,remote},gameOver=scenario=="ended" };
            var owner = new HashSet<int>{41};
            if(scenario=="absent") board.players.Remove(remote);
            if(scenario=="duplicate") board.players.Add(new PlayerState{id=72});
            if(scenario=="other-copy") query=new PlayerState{id=72,cosmetics=remote.cosmetics};
            if(scenario=="lost") remote.lost=true;
            if(scenario=="multiseat") owner.Add(73);
            if(scenario=="own") {owner.Clear();owner.Add(72);}
            if(scenario=="no-local-owner") board.players.Remove(mine);
            Assert.AreEqual(visible, PublicSeatCosmetics.ForOtherSeat(board,owner,query,scenario!="stale") != null);
        }
    }
}
