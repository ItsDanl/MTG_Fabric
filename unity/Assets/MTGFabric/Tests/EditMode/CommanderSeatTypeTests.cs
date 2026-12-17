using MTGFabric.Protocol;
using MTGFabric.UI;
using NUnit.Framework;

namespace MTGFabric.Tests
{
    public sealed class CommanderSeatTypeTests
    {
        [Test]
        public void AwayBannerUsesTheSamePresenceWhenTheCommanderBoardArrivesAndHidesItOnEitherEnd()
        {
            var presence = new PresenceMessage();
            var hello = new HelloMessage { gameType = "Commander" };
            var state = new StateMessage();
            for (int i = 1; i <= 3; ++i) state.players.Add(new PlayerState { id = i });
            Assert.AreEqual((presence, false), AwayBanner.VisiblePresence(presence, hello, null, false));
            Assert.AreEqual((presence, true), AwayBanner.VisiblePresence(presence, hello, state, false));
            Assert.AreEqual(((PresenceMessage)null, false), AwayBanner.VisiblePresence(presence, hello, state, true));
            state.gameOver = true;
            Assert.AreEqual(((PresenceMessage)null, false), AwayBanner.VisiblePresence(presence, hello, state, false));
        }

        [Test]
        public void SeatNamesEncodeEscapeLookingTextWithoutCreatingLayoutBreaks()
        {
            const string raw = @"<b>A\n\U0000000A\u000A\\T</b>" + "\r\n\u2028\u2029\t\0”";
            Assert.AreEqual(@"<b>A\\n\\U0000000A\\u000A\\\\T</b>      ”", CommanderSeatType.EncodeName(raw));
            Assert.AreEqual("Mira", CommanderSeatType.EncodeName("Mira"));
        }
    }
}
