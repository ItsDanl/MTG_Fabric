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

        [TestCase(false, "Player (Deck)", 10, "Player won", "Turns: 10")]
        [TestCase(true, "Misleading name", 7, "", "Turns: 7")]
        [TestCase(false, null, 5, "", "Turns: 5")]
        [TestCase(false, " ", 0, "", "")]
        [TestCase(false, "Player", -1, "Player won", "")]
        [TestCase(false, "<b>Ada</b>", int.MaxValue, "<b>Ada</b> won", "Turns: 2147483647")]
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
            Assert.That(result.winner.Length, Is.LessThanOrEqualTo(101));
            Assert.That(result.winner, Does.EndWith("… won").And.Not.Contain("\n"));
            Assert.That(result.turns, Is.EqualTo("Turns: 71"));
            Assert.That(Captions(null), Is.EqualTo(("", "")));
        }
    }
}
