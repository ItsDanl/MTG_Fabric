using MTGFabric.UI;
using NUnit.Framework;

namespace MTGFabric.Tests
{
    public sealed class PlayMenuSelectionTests
    {
        [Test]
        public void FreshAudienceSelectionStartsOnSinglePlayerWithoutEnteringAMode()
        {
            var page = new PlayMenuSelection();
            Assert.AreEqual(PlayAudience.SinglePlayer, page.Audience);
            Assert.AreEqual(PlayKind.Commander, page.Mode);
            Assert.False(page.WithFriends);
        }

        [TestCase(PlayKind.Commander)]
        [TestCase(PlayKind.Overlord)]
        [TestCase(PlayKind.Campaign)]
        public void CoreModesAreAvailableInBothAudiences(PlayKind key)
        {
            var page = new PlayMenuSelection();
            Assert.True(page.Choose(key, false, false));
            Assert.False(page.WithFriends);
            Assert.AreEqual(key, page.Mode);
            page.ChooseAudience(PlayAudience.Multiplayer);
            Assert.True(page.Choose(key, false, false));
            Assert.True(page.WithFriends);
            Assert.AreEqual(key, page.Mode);
            Assert.AreEqual(key != PlayKind.Campaign, page.IsTable);
        }

        [TestCase(PlayAudience.SinglePlayer, PlayKind.Standard, false, false, false)]
        [TestCase(PlayAudience.SinglePlayer, PlayKind.Standard, false, true, false)]
        [TestCase(PlayAudience.SinglePlayer, PlayKind.Standard, true, false, true)]
        [TestCase(PlayAudience.SinglePlayer, PlayKind.Test, false, false, false)]
        [TestCase(PlayAudience.SinglePlayer, PlayKind.Test, true, false, false)]
        [TestCase(PlayAudience.SinglePlayer, PlayKind.Test, false, true, true)]
        [TestCase(PlayAudience.Multiplayer, PlayKind.Standard, true, true, false)]
        [TestCase(PlayAudience.Multiplayer, PlayKind.Test, true, true, false)]
        [TestCase(PlayAudience.Multiplayer, (PlayKind)98, true, true, false)]
        public void ModeVisibilityAndEntryAgree(PlayAudience audience, PlayKind kind, bool standard, bool developer, bool offered)
        {
            var page = new PlayMenuSelection();
            page.ChooseAudience(audience);
            Assert.AreEqual(offered, PlayMenuSelection.Offered(audience, kind, standard, developer));
            Assert.AreEqual(offered, page.Choose(kind, standard, developer));
            Assert.AreEqual(offered ? kind : PlayKind.Commander, page.Mode);
        }

        [Test]
        public void ModeFocusIsRememberedSeparatelyInEachAudience()
        {
            var page = new PlayMenuSelection();
            page.Choose(PlayKind.Overlord, false, false);
            page.ChooseAudience(PlayAudience.Multiplayer);
            Assert.AreEqual(PlayKind.Commander, page.Mode, "a new Multiplayer visit defaults to Commander");
            page.Choose(PlayKind.Campaign, false, false);
            page.ChooseAudience(PlayAudience.SinglePlayer);
            Assert.AreEqual(PlayKind.Overlord, page.Mode);
            page.ChooseAudience(PlayAudience.Multiplayer);
            Assert.AreEqual(PlayKind.Campaign, page.Mode);
        }

        [Test]
        public void VisitingOverlordNeverClampsFourSeatCommanderLobby()
        {
            var page = new PlayMenuSelection();
            page.ChooseAudience(PlayAudience.Multiplayer);
            Assert.AreEqual(3, page.OnlineFriendSeats);
            page.Choose(PlayKind.Overlord, false, false);
            Assert.AreEqual(2, page.OnlineFriendSeats);
            page.Choose(PlayKind.Commander, false, false);
            Assert.AreEqual(3, page.OnlineFriendSeats);
        }

        [Test]
        public void OnlineSeatsClampWithinModeWithoutChangingOtherMode()
        {
            var page = new PlayMenuSelection();
            page.ChooseAudience(PlayAudience.Multiplayer);
            page.SetOnlineFriendSeats(1);
            page.SetOnlineAiSeats(8);
            Assert.AreEqual(2, page.OnlineAiSeats);
            page.Choose(PlayKind.Overlord, false, false);
            page.SetOnlineFriendSeats(-1);
            page.SetOnlineAiSeats(8);
            Assert.AreEqual(1, page.OnlineFriendSeats);
            Assert.AreEqual(1, page.OnlineAiSeats);
            page.SetOnlineFriendSeats(8);
            Assert.AreEqual(2, page.OnlineFriendSeats);
            Assert.AreEqual(0, page.OnlineAiSeats);
            page.Choose(PlayKind.Commander, false, false);
            Assert.AreEqual(1, page.OnlineFriendSeats);
            Assert.AreEqual(2, page.OnlineAiSeats);
        }

        [Test]
        public void SoloAndCampaignControlsCannotMutateCommanderHosting()
        {
            var page = new PlayMenuSelection();
            page.SetOnlineFriendSeats(1);
            page.SetOnlineAiSeats(2);
            page.ChooseAudience(PlayAudience.Multiplayer);
            page.Choose(PlayKind.Campaign, false, false);
            page.SetOnlineFriendSeats(1);
            page.SetOnlineAiSeats(2);
            page.Choose(PlayKind.Commander, false, false);
            Assert.AreEqual(3, page.OnlineFriendSeats);
            Assert.AreEqual(0, page.OnlineAiSeats);
        }

        [Test]
        public void StaleLockedButtonPreservesLastValidModeAndAudience()
        {
            var page = new PlayMenuSelection();
            page.ChooseAudience(PlayAudience.Multiplayer);
            page.Choose(PlayKind.Overlord, true, true);
            Assert.False(page.Choose(PlayKind.Test, true, true));
            Assert.False(page.Choose(PlayKind.Standard, true, true));
            Assert.AreEqual(PlayKind.Overlord, page.Mode);
            Assert.True(page.WithFriends);
        }
    }
}
