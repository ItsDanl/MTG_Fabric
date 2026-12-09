using MTGFabric.Campaign;
using Newtonsoft.Json;
using NUnit.Framework;

namespace MTGFabric.Tests
{
    /// <summary>Campaign difficulty: heroes' starting health (Easy 30, Medium 20, Hard 10).</summary>
    public class CampaignDifficultyTests
    {
        [Test]
        public void StartingHealthByDifficulty()
        {
            Assert.AreEqual(30, CampaignRules.StartingHp("Easy"));
            Assert.AreEqual(20, CampaignRules.StartingHp("Medium"));
            Assert.AreEqual(10, CampaignRules.StartingHp("Hard"));
            Assert.AreEqual(10, CampaignRules.StartingHp("hard"));  // case doesn't matter
            Assert.AreEqual(20, CampaignRules.StartingHp("?"));     // unknown = Medium
        }

        [Test]
        public void OldSavesKeepTheirTenHealth()
        {
            // A run saved before difficulty existed has no "difficulty" field: its heroes started at 10, and a friend
            // joining it later must not get twice as much.
            var run = JsonConvert.DeserializeObject<RunState>("{\"version\":2,\"heroes\":[]}");
            Assert.IsNull(run.difficulty);
            Assert.AreEqual(10, CampaignRules.StartingHp(run.difficulty));
        }
    }
}
