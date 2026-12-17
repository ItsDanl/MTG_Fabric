using System.Reflection;
using MTGFabric.Protocol;
using MTGFabric.UI;
using NUnit.Framework;

namespace MTGFabric.Tests
{
    public sealed class CommanderResultCaptionTests
    {
        static (string winner, string turns) Captions(GameOverMessage result)
        {
            var helper = typeof(TableScreen).GetMethod("CommanderResultCaptions", BindingFlags.Static | BindingFlags.NonPublic);
            return ((string, string))helper.Invoke(null, new object[] { result });
        }

        [TestCase("Commander", false, false, 4, true)] // final packet only, no live board
        [TestCase("Commander", false, false, 3, true)] // last board might show only two survivors
        [TestCase("Commander", false, true, 0, true)]  // older empty seats use known board scope
        [TestCase("Commander", false, true, -1, true)] // older null seats
        [TestCase("Commander", false, false, 0, false)]
        [TestCase("Commander", false, false, 2, false)]
        [TestCase("Commander", false, true, 2, false)] // explicit final duel is authoritative
        [TestCase("Commander", true, true, 4, false)]
        [TestCase("Campaign", false, true, 4, false)]
        [TestCase("Standard", false, false, 4, false)]
        [TestCase(null, false, true, 4, false)]
        public void FinalRegisteredSeatsTakePriorityOverTheBoard(string mode, bool continuation, bool commanderBoard,
            int count, bool expected)
        {
            var over = new GameOverMessage();
            if (count < 0) over.seats = null;
            else for (int i = 0; i < count; i++) over.seats.Add(new SeatResult());
            var gate = typeof(TableScreen).GetMethod("UseCommanderResultCaptions", BindingFlags.Static | BindingFlags.NonPublic);
            Assert.That(gate.Invoke(null, new object[] { mode, continuation, commanderBoard, over }), Is.EqualTo(expected));
            Assert.That(gate.Invoke(null, new object[] { mode, continuation, commanderBoard, null }), Is.False);
        }

        [TestCase(false, "Player (Deck)", 10, "Winner: Player", "Turns: 10")]
        [TestCase(true, "Misleading name", 7, "", "Turns: 7")]
        [TestCase(false, null, 5, "", "Turns: 5")]
        [TestCase(false, " ", 0, "", "")]
        [TestCase(false, "Player", -1, "Winner: Player", "")]
        [TestCase(false, "<b>Ada</b>", int.MaxValue, "Winner: <b>Ada</b>", "Turns: 2147483647")]
        public void SeparatesPublicNameAndValidTurnCount(bool draw, string name, int turns, string expectedName,
            string expectedTurns)
        {
            Assert.That(Captions(new GameOverMessage { draw = draw, winner = name, turns = turns }),
                Is.EqualTo((expectedName, expectedTurns)));
        }

        [Test]
        public void TrimsLongLiteralNameIndependentlyOfTheTurnCount()
        {
            var result = Captions(new GameOverMessage { winner = new string('A', 200) + "\nB", turns = 71 });
            Assert.That(result.winner.Length, Is.LessThanOrEqualTo(105));
            Assert.That(result.winner, Does.StartWith("Winner: ").And.EndWith("…").And.Not.Contain("\n"));
            Assert.That(result.turns, Is.EqualTo("Turns: 71"));
            Assert.That(Captions(null), Is.EqualTo(("", "")));
        }
    }
}
