using System.Reflection;
using MTGFabric.UI;
using NUnit.Framework;

namespace MTGFabric.Tests
{
    public sealed class CommanderMillMotionTests
    {
        static bool Call(string method, params object[] args) =>
            (bool)typeof(MillFlight).GetMethod(method, BindingFlags.Static | BindingFlags.NonPublic).Invoke(null, args);

        [TestCase(true, true, true)]
        [TestCase(true, false, false)]
        [TestCase(false, true, false)]
        [TestCase(false, false, false)]
        public void VisualPolicyAtSpawn(bool commander, bool reduced, bool expected) =>
            Assert.That(Call("SkipVisual", false, commander, reduced), Is.EqualTo(expected));

        [TestCase(true, false)]
        [TestCase(false, false)]
        [TestCase(false, true)]
        public void ReducedAtSpawnDuringDelayOrAfterCueDoesNotRepeatOrDropLiveCue(bool reducedAtSpawn, bool reduceAfterCue)
        {
            bool skipped = Call("SkipVisual", false, true, reducedAtSpawn);
            if (!reduceAfterCue) skipped = Call("SkipVisual", skipped, true, true);
            Assert.That(Call("CueDue", true, false), Is.True);
            if (reduceAfterCue) skipped = Call("SkipVisual", skipped, true, true);
            Assert.That(Call("SkipVisual", skipped, true, false), Is.True, "do not restart a suppressed flight");
            Assert.That(Call("CueDue", true, true), Is.False, "do not repeat an emitted draw cue");
            Assert.That(Call("CueDue", false, false), Is.False, "no cue after the table or game ends");
        }
    }
}
