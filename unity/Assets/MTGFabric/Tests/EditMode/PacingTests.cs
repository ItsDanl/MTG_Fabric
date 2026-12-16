using MTGFabric.Engine;
using MTGFabric.Game;
using MTGFabric.Protocol;
using NUnit.Framework;

namespace MTGFabric.Tests
{
    /// <summary>
    /// The table's pacing (GameSession.Pump): holds delay the next board change, never a question for the player,
    /// and the same board sent twice costs nothing.
    /// </summary>
    public class PacingTests
    {
        /// <summary>Holds every state for a long time after it is applied (like a turn banner).</summary>
        sealed class LongHold : IPacing
        {
            public float Before(StateMessage current, StateMessage next) => 0;
            public float After(StateMessage before, StateMessage now) => 1000f;
            public bool Quiet(StateMessage current, StateMessage next) => false;
        }

        /// <summary>Holds like LongHold, but states whose line starts with "quiet" move nothing on the board.</summary>
        sealed class QuietAware : IPacing
        {
            public float Before(StateMessage current, StateMessage next) => 0;
            public float After(StateMessage before, StateMessage now) => now.Line.StartsWith("quiet") ? 0 : 1000f;
            public bool Quiet(StateMessage current, StateMessage next) => next.Line.StartsWith("quiet");
        }

        static StateMessage State(string line) => new StateMessage { Line = line };

        [Test]
        public void AStateThatMovesNothingIsNotHeldAndDoesNotEndTheHold()
        {
            var connection = new ForgeConnection();
            var session = new GameSession(connection) { Pace = new QuietAware() };
            var drawn = State("{\"draw\":1}");
            var main = State("quiet {\"phase\":\"MAIN1\"}");
            var cast = State("{\"stack\":1}");
            connection.Incoming.Enqueue(drawn);
            connection.Incoming.Enqueue(main);
            connection.Incoming.Enqueue(cast);
            session.Pump();
            Assert.AreSame(drawn, session.State);
            session.Pump();
            Assert.AreSame(main, session.State, "only the phase changed: shown during the hold");
            session.Pump();
            Assert.AreSame(main, session.State, "a real board change still waits for the hold");
            connection.Dispose();
        }

        [Test]
        public void QuestionsAreShownDuringAHoldButTheNextStateWaits()
        {
            var connection = new ForgeConnection();
            var session = new GameSession(connection) { Pace = new LongHold() };
            var first = State("{\"turn\":1}");
            var prompt = new PromptMessage { message = "Your turn" };
            var second = State("{\"turn\":2}");
            connection.Incoming.Enqueue(first);
            connection.Incoming.Enqueue(prompt);
            connection.Incoming.Enqueue(second);
            session.Pump();
            Assert.AreSame(first, session.State);
            Assert.AreSame(prompt, session.Prompt, "the question for the board on screen is not held back");
            session.Pump();
            Assert.AreSame(first, session.State, "the next board change still waits for the hold");
            connection.Dispose();
        }

        [Test]
        public void TheSameBoardTwiceIsSkippedWithoutUsingAFrame()
        {
            var connection = new ForgeConnection();
            var session = new GameSession(connection);
            var first = State("{\"turn\":1}");
            connection.Incoming.Enqueue(first);
            session.Pump();
            connection.Incoming.Enqueue(State("{\"turn\":1}"));
            var prompt = new PromptMessage { message = "Main phase" };
            connection.Incoming.Enqueue(prompt);
            var changed = State("{\"turn\":1,\"x\":1}");
            connection.Incoming.Enqueue(changed);
            session.Pump();
            // The duplicate drew nothing, so this frame's one board change is the next real one.
            Assert.AreSame(changed, session.State, "the duplicate is dropped without spending the frame");
            Assert.AreSame(prompt, session.Prompt);
            connection.Dispose();
        }
    }
}
