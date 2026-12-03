using System.Linq;
using System.Net;
using MTGFabric.Engine;
using NUnit.Framework;

namespace MTGFabric.Tests
{
    public class InviteCodeTests
    {
        static readonly IPAddress Home = IPAddress.Parse("192.168.1.20"), Vpn = IPAddress.Parse("100.101.7.3"), Public = IPAddress.Parse("74.12.200.9");

        [Test]
        public void RoundTrip()
        {
            string code = InviteCode.Encode(new[] { Home, Vpn, Public }, 7777, "K7QMXP");
            StringAssert.StartsWith("FAB-", code);
            var invite = InviteCode.Decode(code, out string error);
            Assert.IsNull(error);
            CollectionAssert.AreEqual(new[] { Home, Vpn, Public }, invite.Addresses);
            Assert.AreEqual(7777, invite.Port);
            Assert.AreEqual("K7QMXP", invite.JoinCode);
            // Case, spaces and dashes don't matter.
            Assert.IsNotNull(InviteCode.Decode(code.ToLowerInvariant().Replace("-", " "), out _));
        }

        [Test]
        public void TyposAreCaught()
        {
            string code = InviteCode.Encode(new[] { Home }, 7777, "ABCDEF");
            char[] chars = code.ToCharArray();
            int middle = 10; // a letter in the middle (the last one partly holds padding bits)
            if (chars[middle] == '-') middle++;
            chars[middle] = chars[middle] == 'A' ? 'B' : 'A'; // change one letter
            Assert.IsNull(InviteCode.Decode(new string(chars), out string error));
            Assert.IsNotNull(error);
            Assert.IsNull(InviteCode.Decode("hello", out error));
            Assert.IsNull(InviteCode.Decode(code.Substring(0, 10), out error));
            Assert.IsNull(InviteCode.Decode(code.Replace('A', '0'), out error));
        }

        [Test]
        public void HomeNetworkFirstInternetLast()
        {
            var ordered = new[] { Public, Vpn, Home }.OrderBy(InviteCode.Rank).ToArray();
            CollectionAssert.AreEqual(new[] { Home, Vpn, Public }, ordered);
            Assert.AreEqual(0, InviteCode.Rank(IPAddress.Parse("10.0.0.5")));
            Assert.AreEqual(0, InviteCode.Rank(IPAddress.Parse("172.20.1.1")));
        }
    }
}
