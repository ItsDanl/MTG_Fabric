using MTGFabric.UI;
using NUnit.Framework;

namespace MTGFabric.Tests
{
    public sealed class CommanderSeatTypeTests
    {
        [Test]
        public void SeatNamesEncodeEscapeLookingTextWithoutCreatingLayoutBreaks()
        {
            const string raw = @"<b>A\n\U0000000A\u000A\\T</b>" + "\r\n\u2028\u2029\t\0”";
            Assert.AreEqual(@"<b>A\\n\\U0000000A\\u000A\\\\T</b>      ”", CommanderSeatType.EncodeName(raw));
            Assert.AreEqual("Mira", CommanderSeatType.EncodeName("Mira"));
        }
    }
}
