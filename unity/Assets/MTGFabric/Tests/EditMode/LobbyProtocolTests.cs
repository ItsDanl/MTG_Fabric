using System.Linq;
using MTGFabric.Protocol;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

namespace MTGFabric.Tests
{
    /// <summary>The lobby's messages, as the engine sends them (tools/lobby_test.py checks the engine's side).</summary>
    public class LobbyProtocolTests
    {
        [Test]
        public void ReadsSeatsOfEveryKind()
        {
            var lobby = (LobbyMessage)ProtocolParser.Parse(
                "{\"type\":\"lobby\",\"mode\":\"Commander\",\"you\":2,\"host\":1,\"canStart\":false,\"seats\":[" +
                "{\"seat\":1,\"state\":\"player\",\"connected\":true,\"name\":\"Dan\",\"ready\":true,\"deckState\":\"ok\"," +
                "\"profile\":{\"picture\":{\"card\":\"Omnath, Locus of Mana\",\"set\":\"WWK\",\"number\":\"109\"},\"border\":\"laurel\"}}," +
                "{\"seat\":2,\"state\":\"player\",\"connected\":true,\"name\":\"Waiting Room\",\"deckState\":\"problem\"}," +
                "{\"seat\":3,\"state\":\"ai\",\"ai\":true,\"name\":\"Computer 3\",\"deckState\":\"checking\"}," +
                "{\"seat\":4,\"state\":\"closed\",\"name\":\"Closed\"}]}");
            Assert.AreEqual(1, lobby.host);
            Assert.AreEqual("Omnath, Locus of Mana", lobby.seats[0].profile.picture.card);
            Assert.AreEqual("laurel", lobby.seats[0].profile.border);
            Assert.IsNull(lobby.seats[0].profile.banner);
            Assert.IsNull(lobby.seats[1].profile);
            CollectionAssert.AreEqual(new[] { "player", "player", "ai", "closed" }, lobby.seats.Select(s => s.state));
            CollectionAssert.AreEqual(new[] { "ok", "problem", "checking", null }, lobby.seats.Select(s => s.deckState));
        }

        [Test]
        public void ReadsChatNotesAndDeckChecks()
        {
            var chat = (LobbyChatMessage)ProtocolParser.Parse("{\"type\":\"lobbyChat\",\"seat\":2,\"name\":\"Ana\",\"text\":\"hi\"}");
            Assert.AreEqual((2, "Ana", "hi"), (chat.seat, chat.name, chat.text));
            var note = (LobbyNoteMessage)ProtocolParser.Parse("{\"type\":\"lobbyNote\",\"note\":\"joined\",\"name\":\"Ana\"}");
            Assert.AreEqual(("joined", "Ana"), (note.note, note.name));
            var deck = (LobbyDeckCheckMessage)ProtocolParser.Parse("{\"type\":\"lobbyDeckCheck\",\"seat\":2,\"ok\":false,\"problems\":[\"Too few cards\"]}");
            Assert.IsFalse(deck.ok);
            CollectionAssert.AreEqual(new[] { "Too few cards" }, deck.problems);
        }

        [Test]
        public void ProfileSendsOnlyWhatIsSet()
        {
            var sent = JObject.Parse(ProtocolParser.LobbyProfile(new PlayerProfile
            {
                banner = new PlayerProfile.CardArt { card = "Forest" }, picture = new PlayerProfile.CardArt(), title = "keeper",
            }));
            Assert.IsTrue(JToken.DeepEquals(sent,
                JObject.Parse("{\"type\":\"lobbyProfile\",\"profile\":{\"banner\":{\"card\":\"Forest\"},\"title\":\"keeper\"}}")), sent.ToString());
        }

        [Test]
        public void SeatChangesCarryADeckOnlyForTheComputer()
        {
            Assert.AreEqual("{\"type\":\"lobbySeat\",\"seat\":3,\"to\":\"closed\"}", ProtocolParser.LobbySeatTo(3, "closed"));
            var ai = JObject.Parse(ProtocolParser.LobbySeatComputer(3, "1 Forest", "Trees", "Omnath", 2));
            Assert.AreEqual("ai", (string)ai["to"]);
            Assert.AreEqual("1 Forest", (string)ai["deckText"]);
            Assert.AreEqual(2, (int)ai["bracket"]);
        }

        [TestCase("lobbyChat")]
        [TestCase("lobbyNote")]
        [TestCase("lobbyProfile")]
        [TestCase("lobbySeat")]
        [TestCase("lobbyDeckCheck")]
        public void LogsSayLobbyAndNeverWhatWasSaid(string type)
        {
            string logged = ProtocolLogSummary.Send("{\"type\":\"" + type + "\",\"text\":\"private words\"}");
            StringAssert.StartsWith("send lobby (", logged);
            StringAssert.DoesNotContain("private", logged);
        }
    }
}
