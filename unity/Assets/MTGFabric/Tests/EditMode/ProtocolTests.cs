using System;
using System.Linq;
using MTGFabric.Engine;
using MTGFabric.Game;
using MTGFabric.Protocol;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

namespace MTGFabric.Tests
{
    /// <summary>
    /// Protocol parsing and session behaviour, using messages captured from a real Forge game
    /// (tools/scripted_human.py transcript, 2026-11-24, Windows).
    /// </summary>
    public class ProtocolTests
    {
        const string Hello = "{\"type\":\"hello\",\"protocolVersion\":2,\"gameType\":\"Commander\",\"seat\":1}";
        const string OpenView = "{\"type\":\"openView\",\"myPlayerIds\":[0]}";
        const string State =
            "{\"type\":\"state\",\"turn\":3,\"phase\":\"MAIN1\",\"activePlayerId\":0,\"gameOver\":false,\"players\":[" +
            "{\"id\":0,\"name\":\"Player 1 (green-omnath)\",\"life\":40,\"libraryCount\":91,\"commanderDamageTaken\":[],\"commanderIds\":[100],\"handCount\":2," +
            "\"hand\":[{\"id\":28,\"name\":\"Forest\",\"faceDown\":false,\"setCode\":\"MDD\",\"manaCost\":\"no cost\",\"typeLine\":\"Basic Land - Forest\",\"text\":\"({T}: Add {G}.)\",\"tapped\":false,\"summoningSick\":false,\"token\":false,\"commander\":false,\"damage\":0,\"controllerId\":0,\"ownerId\":0}," +
            "{\"id\":13,\"name\":\"Elvish Mystic\",\"faceDown\":false,\"setCode\":\"HOC\",\"manaCost\":\"{G}\",\"typeLine\":\"Creature - Elf Druid\",\"text\":\"{T}: Add {G}.\",\"power\":1,\"toughness\":1,\"tapped\":false,\"summoningSick\":false,\"token\":false,\"commander\":false,\"damage\":0,\"controllerId\":0,\"ownerId\":0}]," +
            "\"manaPool\":{\"G\":2},\"battlefield\":[{\"id\":5,\"name\":\"Forest\",\"faceDown\":false,\"setCode\":\"MDD\",\"manaCost\":\"no cost\",\"typeLine\":\"Basic Land - Forest\",\"text\":\"\",\"tapped\":true,\"summoningSick\":false,\"token\":false,\"commander\":false,\"damage\":0,\"controllerId\":0,\"ownerId\":0,\"counters\":{\"P1P1\":2}}]," +
            "\"graveyard\":[],\"exile\":[],\"command\":[]}," +
            "{\"id\":1,\"name\":\"AI 2 (eldrazi-kozilek)\",\"life\":33,\"libraryCount\":92,\"commanderDamageTaken\":[{\"commanderId\":100,\"damage\":7}],\"commanderIds\":[200],\"handCount\":6,\"hand\":[],\"manaPool\":{},\"battlefield\":[],\"graveyard\":[],\"exile\":[],\"command\":[]}]," +
            "\"stack\":[{\"id\":812,\"text\":\"Kozilek - cast trigger\",\"sourceCardId\":200,\"controllerId\":1}]}";
        const string Selection = "{\"type\":\"selection\",\"selectableCardIds\":[40],\"actionableCardIds\":[13,5,5],\"chosenIds\":[2],\"selectablePlayerIds\":[1],\"selectableStackIds\":[],\"min\":0,\"max\":0}";
        const string Choose = "{\"kind\":\"choose\",\"title\":\"AI can't play these cards well\",\"min\":-1,\"max\":-1,\"options\":[{\"kind\":\"text\",\"label\":\"=== Main Deck ===\",\"index\":0},{\"kind\":\"text\",\"label\":\"Blast Zone\",\"index\":1}],\"type\":\"request\",\"requestId\":1}";
        const string CombatDamage = "{\"kind\":\"assignCombatDamage\",\"attackerId\":7,\"blockerIds\":[201],\"damage\":6,\"defenderId\":1,\"type\":\"request\",\"requestId\":2}";
        const string Buttons = "{\"type\":\"buttons\",\"ok\":{\"label\":\"Play\",\"enabled\":true},\"cancel\":{\"label\":\"Draw\",\"enabled\":true},\"focusOk\":true}";

        [Test]
        public void ParsesHello()
        {
            var m = (HelloMessage)ProtocolParser.Parse(Hello);
            Assert.AreEqual(2, m.protocolVersion);
            Assert.AreEqual(1, m.seat);
        }

        [Test]
        public void ParsesFullState()
        {
            var s = (StateMessage)ProtocolParser.Parse(State);
            Assert.AreEqual(3, s.turn);
            Assert.AreEqual("MAIN1", s.phase);
            Assert.AreEqual(2, s.players.Count);
            var me = s.players[0];
            Assert.AreEqual(2, me.hand.Count);
            Assert.AreEqual(2, me.manaPool["G"]);
            var mystic = me.hand[1];
            Assert.IsTrue(mystic.IsCreature);
            Assert.AreEqual(1, mystic.power);
            Assert.IsFalse(me.hand[0].IsCreature, "lands have no power/toughness");
            Assert.IsTrue(me.hand[0].IsLand);
            Assert.IsTrue(me.battlefield[0].tapped);
            Assert.AreEqual(2, me.battlefield[0].counters["P1P1"]);
            Assert.AreEqual(7, s.players[1].commanderDamageTaken[0].damage);
            Assert.AreEqual(812, s.stack[0].id);
        }

        [Test]
        public void ParsesRequestWithNegativeLimits()
        {
            var r = (RequestMessage)ProtocolParser.Parse(Choose);
            Assert.AreEqual("choose", r.kind);
            Assert.AreEqual(1, r.requestId);
            Assert.AreEqual(-1, r.min);
            Assert.AreEqual(2, r.options.Count);
            Assert.AreEqual("Blast Zone", r.options[1].label);
        }

        [Test]
        public void ParsesCombatDamageRequest()
        {
            var r = (RequestMessage)ProtocolParser.Parse(CombatDamage);
            Assert.AreEqual(7, r.attackerId);
            CollectionAssert.AreEqual(new[] { 201 }, r.blockerIds);
            Assert.AreEqual(6, r.damage);
        }

        [Test]
        public void UnknownTypesAndExtraFieldsDoNotBreakParsing()
        {
            Assert.IsInstanceOf<UnknownMessage>(ProtocolParser.Parse("{\"type\":\"somethingNew\",\"x\":1}"));
            var b = (ButtonsMessage)ProtocolParser.Parse(Buttons.Replace("\"focusOk\":true", "\"focusOk\":true,\"newField\":[1,2]"));
            Assert.AreEqual("Play", b.ok.label);
        }

        [Test]
        public void RejectsInvalidJson()
        {
            Assert.Throws<FormatException>(() => ProtocolParser.Parse("not json"));
            Assert.Throws<FormatException>(() => ProtocolParser.Parse("{\"noType\":1}"));
        }

        [Test]
        public void BuildsActionsAndReplies()
        {
            var a = JObject.Parse(ProtocolParser.SelectCard(57));
            Assert.AreEqual("action", (string)a["type"]);
            Assert.AreEqual("selectCard", (string)a["action"]);
            Assert.AreEqual(57, (int)a["cardId"]);

            var r = JObject.Parse(ProtocolParser.ReplyIndices(4, new[] { 2, 0 }));
            Assert.AreEqual("reply", (string)r["type"]);
            Assert.AreEqual(4, (int)r["requestId"]);
            CollectionAssert.AreEqual(new[] { 2, 0 }, r["indices"].Select(t => (int)t).ToArray());

            var stops = JObject.Parse(ProtocolParser.SetPhaseStops(new[] { "MAIN1" }, new string[0]));
            Assert.AreEqual("MAIN1", (string)stops["myTurn"][0]);
        }

        [Test]
        public void SessionAppliesMessagesAndHighlights()
        {
            var conn = new ForgeConnection();
            var session = new GameSession(conn);
            foreach (var line in new[] { Hello, OpenView, State, Selection, Buttons })
                conn.Incoming.Enqueue(ProtocolParser.Parse(line));
            int changed = 0;
            session.Changed += () => changed++;
            session.Pump();

            Assert.AreEqual(1, changed, "one Changed event per pumped batch");
            Assert.IsNull(session.FatalError);
            Assert.AreEqual(0, session.Me.id);
            Assert.AreEqual(1, session.Opponents.Single().id);
            Assert.AreEqual(CardHighlight.Playable, session.HighlightFor(13));
            Assert.AreEqual(CardHighlight.AutoTap, session.HighlightFor(5), "listed twice = Auto would tap it");
            Assert.AreEqual(CardHighlight.Selectable, session.HighlightFor(40));
            Assert.AreEqual(CardHighlight.Chosen, session.HighlightFor(2));
            Assert.AreEqual(CardHighlight.None, session.HighlightFor(28));
            Assert.AreEqual("Elvish Mystic", session.FindCard(13).name);
        }

        [Test]
        public void SessionDescribesCombat()
        {
            var conn = new ForgeConnection();
            var session = new GameSession(conn);
            // Mystic (13) attacks player 1 and is blocked by the Forest id 5 (ids only matter for lookup here).
            string withCombat = State.Replace("\"stack\":[", "\"combat\":[{\"attackerId\":13,\"defenderId\":1,\"defenderIsPlayer\":true,\"blockerIds\":[5]}],\"stack\":[");
            foreach (var line in new[] { Hello, OpenView, withCombat })
                conn.Incoming.Enqueue(ProtocolParser.Parse(line));
            session.Pump();

            Assert.AreEqual("BLOCKED", session.CombatNote(13));
            Assert.AreEqual("BLOCKING", session.CombatNote(5));
            Assert.IsNull(session.CombatNote(28));
            Assert.AreEqual("Attacking AI 2 (eldrazi-kozilek). Blocked by Forest.", session.CombatDescription(13));
            Assert.AreEqual("Blocking Elvish Mystic.", session.CombatDescription(5));
        }

        [Test]
        public void SessionRejectsWrongProtocolVersion()
        {
            var conn = new ForgeConnection();
            var session = new GameSession(conn);
            conn.Incoming.Enqueue(ProtocolParser.Parse(Hello.Replace("\"protocolVersion\":2", "\"protocolVersion\":99")));
            session.Pump();
            StringAssert.Contains("99", session.FatalError);
        }

        [Test]
        public void SessionTracksPendingRequestAndRefusesToSendWhenNotConnected()
        {
            var conn = new ForgeConnection();
            var session = new GameSession(conn);
            conn.Incoming.Enqueue(ProtocolParser.Parse(Choose));
            session.Pump();
            Assert.AreEqual(1, session.PendingRequest.requestId);
            // Not connected: the reply cannot be sent, and we must not pretend it was.
            Assert.IsFalse(session.Reply(ProtocolParser.ReplyIndices(1, new int[0])));
            Assert.IsNull(session.PendingRequest);
        }

        [Test]
        public void SettingsValidationReportsMissingFiles()
        {
            var s = new ForgeServerSettings
            {
                RootDirectory = "Z:/nope", BridgeJar = "Z:/nope/x.jar", ForgeGuiDirectory = "Z:/nope/forge-gui",
                DeckFiles = { "Z:/nope/a.txt", "Z:/nope/b.txt" },
            };
            var problems = s.Validate();
            Assert.IsTrue(problems.Any(p => p.Contains("Bridge jar")));
            Assert.IsTrue(problems.Any(p => p.Contains("Forge data")));
            Assert.IsTrue(problems.Any(p => p.Contains("Deck file")));
        }
    }
}
