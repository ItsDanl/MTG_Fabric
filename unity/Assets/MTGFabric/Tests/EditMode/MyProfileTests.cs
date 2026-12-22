using System.Collections.Generic;
using System.Linq;
using MTGFabric.Cards;
using MTGFabric.Game;
using MTGFabric.Protocol;
using MTGFabric.UI;
using NUnit.Framework;

namespace MTGFabric.Tests
{
    public sealed class MyProfileTests
    {
        [Test]
        public void WhatIsSavedComesBackTheSame()
        {
            var mine = new PlayerProfile { picture = new PlayerProfile.CardArt { card = "Krenko, Mob Boss", set = "FDN", number = "204" }, border = "laurel", title = "wings" };
            var back = MyProfile.Read(mine.ToWire().ToString());
            Assert.AreEqual("Krenko, Mob Boss", back.picture.card);
            Assert.AreEqual("204", back.picture.number);
            Assert.IsNull(back.banner);
            Assert.AreEqual(mine.ToWire().ToString(), back.ToWire().ToString());
        }

        [TestCase("")]
        [TestCase(null)]
        [TestCase("{ not json")]
        [TestCase("{\"picture\":7}")]
        public void NothingSavedOrDamagedIsAPlainProfile(string saved) =>
            Assert.AreEqual(0, MyProfile.Read(saved).ToWire().Count);

        [Test]
        public void SearchPutsNamesThatStartWithTheWordsFirstThenShortOnes()
        {
            var cards = new List<IndexCard>
            {
                new IndexCard { Name = "Grand Krenko" }, new IndexCard { Name = "Krenko's Command" },
                new IndexCard { Name = "Krenko, Mob Boss" }, new IndexCard { Name = "Krenko's Buzzcrusher" }, new IndexCard { Name = "Forest" },
            };
            Assert.AreEqual(new[] { "Krenko's Command", "Krenko, Mob Boss", "Krenko's Buzzcrusher", "Grand Krenko" }, PersonalizeScreen.Find(cards, "krenko"));
        }

        [Test]
        public void EveryBorderAndTitleHasAnIdTheEngineAccepts()
        {
            foreach (var (id, label) in ProfileLook.Borders) { StringAssert.IsMatch("^[a-z0-9-]{1,32}$", id); Assert.IsNotEmpty(label); }
            foreach (var (id, label) in ProfileLook.Titles) { StringAssert.IsMatch("^[a-z0-9-]{1,32}$", id); Assert.AreEqual(label, ProfileLook.Title(id)); }
            Assert.AreEqual("", ProfileLook.Title("from-a-newer-version"));
            Assert.AreEqual("", ProfileLook.Title(null));
        }

        [Test]
        public void EveryBorderHasItsThreePictures()
        {
            foreach (string id in ProfileLook.Borders.Select(b => b.id).Append(ProfileLook.Steel))
            {
                Assert.IsNotNull(ProfileLook.Border(id), id);
                Assert.IsNotNull(ProfileLook.EdgeStrip(id), id);
                Assert.IsNotNull(ProfileLook.Rule(id), id);
            }
        }

        [TestCase(223f, 1f)]
        [TestCase(155f, 0.74f)] // four seats on a 1920 wide screen
        public void TheBannersEdgeIsOneSmoothLineFromSideToSide(float half, float scale)
        {
            var line = Scoop.Line(half, scale);
            Assert.AreEqual(-half, line[0].x, 0.01f);
            Assert.AreEqual(half, line[line.Count - 1].x, 0.01f);
            Assert.AreEqual(Scoop.Radius * scale, line.Max(p => p.y), 0.01f);
            for (int i = 1; i < line.Count; i++) Assert.Greater(line[i].x, line[i - 1].x);
            for (int i = 2; i < line.Count; i++)
                Assert.Less(UnityEngine.Vector2.Angle(line[i] - line[i - 1], line[i - 1] - line[i - 2]), 12, "a corner at " + i);
        }
    }
}
