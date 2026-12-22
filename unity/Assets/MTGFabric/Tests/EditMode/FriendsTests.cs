using System;
using System.IO;
using System.Linq;
using System.Net;
using MTGFabric.Engine;
using MTGFabric.Game;
using MTGFabric.Protocol;
using NUnit.Framework;

namespace MTGFabric.Tests
{
    /// <summary>Invite links and the list of friends kept on this PC.</summary>
    public sealed class FriendsTests
    {
        static string Code() => InviteCode.Encode(new[] { IPAddress.Parse("192.168.1.20"), IPAddress.Parse("100.90.1.2") }, 7777, "ABC234");

        [Test]
        public void TheCodeIsFoundInALinkOrAWholeMessage()
        {
            string code = Code();
            foreach (string text in new[] { code, code.ToLowerInvariant(), InviteLink.For(code), "hop on! " + InviteLink.For(code) + " see you",
                "mtgfabric://join/" + code + "/", "  " + code.Replace("-", "") + "\n" })
            {
                var invite = InviteCode.Decode(InviteLink.Find(text), out string error);
                Assert.IsNotNull(invite, text + ": " + error);
                Assert.AreEqual("ABC234", invite.JoinCode);
            }
            Assert.IsNull(InviteCode.Decode(InviteLink.Find("hello there"), out _));
            Assert.IsNull(InviteCode.Decode(InviteLink.Find(null), out _));
        }

        [Test]
        public void OnlyAWholeInviteStartsTheGameOnOne()
        {
            Assert.AreEqual(Code(), InviteLink.FromArguments(new[] { "MTG Fabric.exe", "mtgfabric://join/" + Code() }));
            Assert.IsNull(InviteLink.FromArguments(new[] { "MTG Fabric.exe", Code() }));
            Assert.IsNull(InviteLink.FromArguments(new[] { "MTG Fabric.exe", "mtgfabric://join/FAB-AAAA-BBBB-CCCC-DDDD-EEEE" }));
        }

        [Test]
        public void EveryHostGetsItsOwnSecretAndAlwaysTheSame()
        {
            var me = new Friends { MyId = "me", Secret = "secret" };
            Assert.AreEqual(me.KeyFor("dan"), me.KeyFor("dan"));
            Assert.AreNotEqual(me.KeyFor("dan"), me.KeyFor("ana"));
            StringAssert.IsMatch("^[A-Za-z0-9]{20,64}$", me.KeyFor("dan")); // what the engine accepts
        }

        [Test]
        public void FriendsAndHostsAreStillThereNextTime()
        {
            string file = Path.Combine(Path.GetTempPath(), "fabric-friends-" + Guid.NewGuid().ToString("N") + ".json");
            try
            {
                var now = new DateTime(2026, 12, 22, 12, 0, 0, DateTimeKind.Utc);
                var book = Friends.Load(file);
                StringAssert.IsMatch("^[A-Za-z0-9]{20,64}$", book.MyId);
                book.Remember("ana", "Ana", new PlayerProfile { border = "jade" }, now);
                book.Remember("theo", "Theo", null, now.AddMinutes(1));
                book.Remember("ana", "Ana B", new PlayerProfile { border = "eclipse" }, now.AddMinutes(2));
                book.RememberHost("old", "Old", null, new[] { "10.0.0.1" }, 7777, now.AddDays(-200));
                book.RememberHost("dan", "Dan", null, new[] { "10.0.0.2", "100.90.1.2", "10.0.0.2" }, 7777, now);
                book.RememberHost(book.MyId, "Me", null, new[] { "10.0.0.3" }, 7777, now);

                var again = Friends.Load(file);
                Assert.AreEqual(book.MyId, again.MyId);
                Assert.AreEqual(book.KeyFor("dan"), again.KeyFor("dan"));
                Assert.AreEqual(new[] { "Ana B", "Theo" }, again.People.Select(p => p.Name).ToArray());
                Assert.AreEqual("eclipse", again.People[0].Profile.border);
                Assert.AreEqual(new[] { "dan" }, again.Hosts.Select(h => h.Id).ToArray());
                Assert.AreEqual(new[] { "10.0.0.2", "100.90.1.2" }, again.Hosts[0].Addresses);
                again.Forget("ana");
                Assert.AreEqual(1, Friends.Load(file).People.Count);

                File.WriteAllText(file, "{ damaged");
                Assert.AreEqual(0, Friends.Load(file).People.Count);
            }
            finally { File.Delete(file); }
        }

        [Test]
        public void TheHostsAnswerIsRead()
        {
            var table = TableInfo.Read("{\"type\":\"table\",\"name\":\"Dan\",\"open\":2,\"invited\":true,\"code\":\"ABC234\",\"profile\":{\"border\":\"laurel\"}}");
            Assert.AreEqual("Dan", table.name);
            Assert.AreEqual(2, table.open);
            Assert.AreEqual("laurel", table.profile.border);
            Assert.AreEqual("Wrong join code.", TableInfo.Read("{\"type\":\"error\",\"message\":\"Wrong join code.\"}").Refused);
            Assert.IsNull(TableInfo.Read("{\"type\":\"hello\"}"));
            Assert.IsNull(TableInfo.Read("not json"));
            Assert.IsNull(TableInfo.Read("{\"type\":\"table\",\"open\":\"many\"}"));
        }
    }
}
