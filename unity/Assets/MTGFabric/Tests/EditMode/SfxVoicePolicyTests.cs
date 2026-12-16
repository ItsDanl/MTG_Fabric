using MTGFabric.UI;
using NUnit.Framework;

namespace MTGFabric.Tests
{
    public class SfxVoicePolicyTests
    {
        static string[] Crowd(string cue, int count)
        {
            var active = new string[SfxVoicePolicy.VoiceCount];
            for (int i = 0; i < count; i++) active[i] = cue;
            return active;
        }

        [Test]
        public void TheReserveStaysFreeOfRoutineActivity()
        {
            var active = Crowd("trigger", 8);
            Assert.AreEqual(-1, SfxVoicePolicy.Select("draw", active, out _));
            Assert.AreEqual(8, SfxVoicePolicy.Select("hit", active, out int others));
            Assert.AreEqual(8, others);
            active[8] = "hit";
            Assert.AreEqual(9, SfxVoicePolicy.Select("open", active, out others));
            Assert.AreEqual(9, others);
        }

        [Test]
        public void PreferAnIdleSlotToReplacingAnExistingCue()
        {
            var active = Crowd("hit", 5);
            Assert.AreEqual(5, SfxVoicePolicy.Select("win", active, out int others));
            Assert.AreEqual(5, others);
        }

        [Test]
        public void ADecisionReplacesRoutineAudioBeforeDisplacingACombatCue()
        {
            var active = Crowd("trigger", 10);
            active[0] = "hit";
            active[1] = "counter";
            Assert.AreEqual(2, SfxVoicePolicy.Select("open", active, out int others));
            Assert.AreEqual(9, others);
        }

        [Test]
        public void ADecisionCanDisplaceAnImpactButNotAnotherDecision()
        {
            var active = Crowd("counter", 10);
            active[3] = "hit";
            Assert.AreEqual(3, SfxVoicePolicy.Select("open", active, out _));
            active[3] = "error";
            Assert.AreEqual(-1, SfxVoicePolicy.Select("open", active, out _));
            Assert.AreEqual(-1, SfxVoicePolicy.Select("hit", active, out _));
        }

        [Test]
        public void AResultCanDisplaceADecisionButNotAnotherResult()
        {
            var active = Crowd("lose", 10);
            active[6] = "open";
            Assert.AreEqual(6, SfxVoicePolicy.Select("win", active, out _));
            active[6] = "lose";
            Assert.AreEqual(-1, SfxVoicePolicy.Select("win", active, out _));
        }

        [Test]
        public void TheSameCueStillCannotUseMoreThanTwoVoices()
        {
            var active = Crowd("trigger", 10);
            active[1] = active[8] = "open";
            Assert.AreEqual(-1, SfxVoicePolicy.Select("open", active, out _));
            active[6] = null;
            Assert.AreEqual(-1, SfxVoicePolicy.Select("open", active, out _));
            active[1] = null;
            Assert.AreEqual(1, SfxVoicePolicy.Select("open", active, out _));
        }

        [TestCase("hover", .14f)]
        [TestCase("trigger", .09f)]
        [TestCase("untap", .09f)]
        [TestCase("open", .045f)]
        [TestCase("win", .045f)]
        public void RepeatSuppressionRetainsTheExistingGaps(string cue, float gap) =>
            Assert.AreEqual(gap, SfxVoicePolicy.MinGap(cue));
    }
}
