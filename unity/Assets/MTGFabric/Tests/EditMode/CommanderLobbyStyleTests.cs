using System.Collections.Generic;
using MTGFabric.Protocol;
using MTGFabric.UI;
using NUnit.Framework;
using static MTGFabric.UI.CommanderLobbyStyle;

namespace MTGFabric.Tests
{
    public sealed class CommanderLobbyStyleTests
    {
        [TestCase("Commander", true)]
        [TestCase("Overlord", false)]
        [TestCase("Standard", false)]
        [TestCase("Campaign", false)]
        [TestCase("commander", false)]
        [TestCase(" Commander", false)]
        [TestCase("", false)]
        [TestCase(null, false)]
        public void PaintUsesOnlyTheExactAuthoritativeCommanderMode(string mode, bool expected) =>
            Assert.AreEqual(expected, AppliesTo(mode));

        [TestCase("Waiting for a player", false, false, false, null, null, 0, true)]
        [TestCase("WaitingGame", false, false, false, null, null, 0, false)]
        [TestCase("waiting for a player", false, false, false, null, null, 0, false)]
        [TestCase("Waiting for a player", false, false, true, null, null, 0, false)]
        [TestCase("Waiting for a player", false, false, false, "Saved deck", null, 0, false)]
        [TestCase("Waiting for a player", false, false, false, null, "Commander", 0, false)]
        [TestCase("Waiting for a player", false, false, false, null, null, 2, false)]
        [TestCase("Waiting for a player", false, true, false, null, null, 0, false)]
        [TestCase("Waiting for a player", true, false, false, null, null, 0, false)]
        public void OnlyTheExactUnoccupiedServerPlaceholderIsVacant(string name, bool ai, bool connected,
            bool ready, string deck, string commander, int bracket, bool expected)
        {
            var seat = new MTGFabric.Protocol.LobbySeat { name = name, ai = ai, connected = connected,
                ready = ready, deckName = deck, commander = commander, bracket = bracket };
            Assert.AreEqual(expected, IsVacant(seat));
        }

        [Test]
        public void DisplayLabelsStayOneLiteralLineAndEllipsizeWithoutSplittingUnicode()
        {
            Assert.AreEqual("<b>Ada</b> /u000A Blue", DisplayLabel("<b>Ada</b> \\u000A\u2028Blue"));
            Assert.AreEqual("A B C D", DisplayLabel("A\nB\u202eC\tD"));
            Assert.AreEqual("Player 1", DisplayLabel("\r\u2029\ufeff", "Player 1"));
            Assert.AreEqual("Caf\u00e9 \U0001F31F", DisplayLabel("Caf\u00e9 \U0001F31F"));
            Assert.AreEqual(new string('A', 95) + "…", DisplayLabel(new string('A', 95) + "\U0001F31F tail"));
        }

        [Test]
        public void ABannerOnlySaysWhatItDoesNotShow()
        {
            Assert.AreEqual("", SeatNews(Player(1, "Ana")));
            Assert.AreEqual("Ready", SeatNews(Player(1, "Ana", ready: true)));
            Assert.AreEqual("Choosing a deck", SeatNews(Player(1, "Ana", deck: null)));
        }

        static LobbySeat Player(int seat, string name, bool ready = false, string deck = "Deck", string deckState = "ok") =>
            new LobbySeat { seat = seat, state = "player", connected = true, name = name, ready = ready, deckName = deck, deckState = deckState };
        static LobbySeat Open(int seat) => new LobbySeat { seat = seat, state = "open", name = "Waiting for a player" };
        static LobbySeat Computer(int seat, string deckState = "ok") =>
            new LobbySeat { seat = seat, state = "ai", ai = true, name = "Computer " + seat, deckName = "Deck", deckState = deckState };
        static string Line(bool canStart, bool host, params LobbySeat[] seats) =>
            StatusLine(new LobbyMessage { you = 1, host = host ? 1 : 2, canStart = canStart, seats = new List<LobbySeat>(seats) }, host, true, null);

        [Test]
        public void SeatWordsSayHowFarSomeoneIs()
        {
            Assert.AreEqual("Ready", SeatLabel(Player(1, "Dan", true)));
            Assert.AreEqual("Not ready", SeatLabel(Player(1, "Dan")));
            Assert.AreEqual("Choosing a deck", SeatLabel(Player(1, "Dan", deck: null, deckState: "none")));
            Assert.AreEqual("Checking deck", SeatLabel(Player(1, "Dan", true, deckState: "checking")));
            Assert.AreEqual("Deck can't be played", SeatLabel(Player(1, "Dan", deckState: "problem")));
            Assert.AreEqual("Computer player", SeatLabel(Computer(2)));
            Assert.AreEqual("Open", SeatLabel(Open(3)));
            Assert.AreEqual("Closed", SeatLabel(new LobbySeat { state = "closed" }));
        }

        [Test]
        public void OnlyAPresentPlayerWithAPassedDeckLooksReady()
        {
            Assert.IsTrue(IsReady(Player(1, "Dan", true)));
            Assert.IsTrue(IsReady(new LobbySeat { connected = true, ready = true, deckName = "Deck" }), "an older engine");
            Assert.IsFalse(IsReady(Player(1, "Dan", true, deckState: "checking")));
            Assert.IsFalse(IsReady(Computer(2)));
            Assert.IsFalse(IsReady(new LobbySeat { state = "player", ready = true, deckState = "ok" }));
        }

        [Test]
        public void TheStatusLineNamesWhoTheTableWaitsFor()
        {
            Assert.AreEqual("Waiting for you", Line(false, true, Player(1, "Dan"), Player(2, "Ana", true)));
            Assert.AreEqual("Waiting for you, Ana and Theo", Line(false, true, Player(1, "Dan"), Player(2, "Ana"), Player(3, "Theo")));
            Assert.AreEqual("Waiting for Ana", Line(false, true, Player(1, "Dan", true), Player(2, "Ana"), Open(3)));
            Assert.AreEqual("Checking your deck", Line(false, true, Player(1, "Dan", true, deckState: "checking"), Player(2, "Ana", true)));
            Assert.AreEqual("Send a friend the invite, or add a computer player", Line(false, true, Player(1, "Dan", true), Open(2)));
            Assert.AreEqual("Checking the computer's deck", Line(false, true, Player(1, "Dan", true), Computer(2, "checking")));
            Assert.AreEqual("The host is picking a deck for the computer",
                Line(false, false, Player(1, "Ana", true), Player(2, "Dan", true), Computer(3, "problem")));
        }

        [Test]
        public void StartingIsOnlyPromisedWhenTheEngineSaysSo()
        {
            var ready = new[] { Player(1, "Dan", true), Player(2, "Ana", true) };
            Assert.AreEqual("Everyone is ready. Starting", Line(true, true, ready));
            Assert.AreEqual("Everyone is ready. Start now, or wait for more friends.", Line(true, true, ready[0], ready[1], Open(3)));
            Assert.AreEqual("Everyone is ready. Waiting for the host to start.", Line(true, false, ready[0], ready[1], Open(3)));
            Assert.That(Line(false, true, ready), Does.Not.Contain("Everyone"));
        }

        [Test]
        public void ADeckProblemComesFirstAndReadsAsASentence()
        {
            var lobby = new LobbyMessage { you = 1, seats = new List<LobbySeat> { Player(1, "Dan", deckState: "problem"), Player(2, "Ana") } };
            Assert.AreEqual("Your deck contains one or more bad cards", StatusLine(lobby, true, true, "contains one or more bad cards"));
            Assert.AreEqual("Your deck can't be played. Unknown card: X", StatusLine(lobby, true, true, "Unknown card: X"));
            Assert.That(StatusLine(lobby, true, true, null), Does.StartWith("Your deck can't be played. Pick another one"));
            Assert.That(StatusLine(lobby, true, false, null), Does.StartWith("You have no Commander deck yet"));
        }
    }
}
