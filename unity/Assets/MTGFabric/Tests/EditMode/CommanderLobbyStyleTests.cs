using System;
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

        [TestCase(false, false, false, false, SeatState.ChoosingDeck, "Choosing a deck")]
        [TestCase(false, false, false, true, SeatState.NotReady, "Not ready")]
        [TestCase(false, false, true, true, SeatState.Ready, "Ready")]
        [TestCase(false, true, true, true, SeatState.Waiting, "Waiting to join")]
        [TestCase(true, false, true, true, SeatState.Computer, "Computer")]
        public void SeatStatusRemainsDistinctWithoutColour(bool ai, bool vacant, bool ready, bool deck, SeatState state, string label)
        {
            Assert.AreEqual(state, SeatStatus(ai, vacant, ready, deck));
            Assert.AreEqual(label, StatusLabel(state));
        }

        [Test]
        public void DisconnectedSeatDoesNotInheritStaleReadiness()
        {
            Assert.AreEqual(SeatState.Disconnected, SeatStatus(false, false, true, true, false));
            Assert.AreEqual("Disconnected", StatusLabel(SeatState.Disconnected));
            Assert.AreEqual(SeatState.Waiting, SeatStatus(false, true, false, false, false));
            Assert.AreEqual(SeatState.Computer, SeatStatus(true, false, true, true, false));
        }

        [TestCase(false, true, 0, 0, true, "disconnected")]
        [TestCase(false, true, 0, 0, false, "Waiting for the lobby to confirm readiness.")]
        [TestCase(false, true, 1, 0, false, "Waiting for players to join. Send them the invite code.")]
        [TestCase(false, false, 1, 0, false, "Waiting for players to join.")]
        [TestCase(false, true, 0, 1, false, "1 to go")]
        [TestCase(true, true, 0, 0, false, "Starting")]
        [TestCase(true, true, 1, 0, false, "START now")]
        [TestCase(true, false, 1, 0, false, "waiting for the host")]
        public void ProgressDoesNotImplyStartWithoutForgeReadiness(bool canStart, bool host, int empty,
            int notReady, bool disconnected, string fragment) =>
                        Assert.That(ProgressLabel(canStart, host, empty, notReady, disconnected), !canStart && notReady == 0 && !disconnected
                ? Is.EqualTo(fragment) : Does.Contain(fragment));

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
            if (!expected && !ai && !connected) Assert.AreEqual(SeatState.Disconnected,
                SeatStatus(ai, IsVacant(seat), ready, !string.IsNullOrEmpty(deck), connected));
        }

        [TestCase(false, true, false, false, PrimaryAction.Ready)]
        [TestCase(false, true, true, true, PrimaryAction.Ready)]
        [TestCase(true, true, true, true, PrimaryAction.Start)]
        [TestCase(true, true, false, true, PrimaryAction.None)]
        [TestCase(true, true, true, false, PrimaryAction.None)]
        [TestCase(false, false, false, true, PrimaryAction.None)]
        public void OnlyAnAlreadyAvailableProgressionActionGetsEmphasis(bool ready, bool readyEnabled, bool startVisible,
            bool startEnabled, PrimaryAction expected) =>
            Assert.AreEqual(expected, Primary(ready, readyEnabled, startVisible, startEnabled));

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
        public void SeatStatusInksExceedTextContrastOnTheirRealFills()
        {
            Assert.GreaterOrEqual(Contrast(ReadyInk, ReadyInlay), 4.5);
            Assert.GreaterOrEqual(Contrast(QuietInk, QuietInlay), 4.5);
        }

        static double Contrast(string a, string b)
        {
            double Luminance(string hex)
            {
                double Ch(int at)
                {
                    double n = Convert.ToInt32(hex.Substring(at, 2), 16) / 255.0;
                    return n <= 0.04045 ? n / 12.92 : Math.Pow((n + 0.055) / 1.055, 2.4);
                }
                return 0.2126 * Ch(1) + 0.7152 * Ch(3) + 0.0722 * Ch(5);
            }
            double aa = Luminance(a), bb = Luminance(b);
            return (Math.Max(aa, bb) + .05) / (Math.Min(aa, bb) + .05);
        }
    }
}
