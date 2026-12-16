using MTGFabric.Cards;
using NUnit.Framework;
using Source = MTGFabric.Cards.CardImagesFetchPolicy.Source;

namespace MTGFabric.Tests
{
    public class CardImagesFetchPolicyTests
    {
        [TestCase(true, null, true)]
        [TestCase(true, "", true)]
        [TestCase(true, "0", true)]
        [TestCase(true, "true", true)]
        [TestCase(true, "1 ", true)]
        [TestCase(true, "1", false)]
        [TestCase(false, null, true)]
        [TestCase(false, "1", true)]
        public void OnlyTheExactEditorOptInDisablesRemoteRequests(bool isEditor, string flag, bool remoteAllowed)
        {
            Assert.AreEqual(remoteAllowed, new CardImagesFetchPolicy(isEditor, flag).AllowsRemote);
        }

        [Test]
        public void DefaultPolicyStillDownloadsMissingAndDamagedArt()
        {
            var policy = default(CardImagesFetchPolicy);
            Assert.AreEqual(Source.DiskCache, policy.OnCacheLookup(true));
            Assert.AreEqual(Source.Remote, policy.OnCacheLookup(false));
            Assert.AreEqual(Source.Remote, policy.OnCacheDecodeFailure());
        }

        [Test]
        public void CacheOnlyKeepsDiskLookupsButNeverDownloadsAnAbsentOrDamagedPicture()
        {
            var policy = new CardImagesFetchPolicy(true, "1");
            Assert.AreEqual(Source.DiskCache, policy.OnCacheLookup(true));
            Assert.AreEqual(Source.TextOnly, policy.OnCacheLookup(false));
            Assert.AreEqual(Source.TextOnly, policy.OnCacheDecodeFailure());
            Assert.IsFalse(policy.AllowsRemote);
        }
    }
}
