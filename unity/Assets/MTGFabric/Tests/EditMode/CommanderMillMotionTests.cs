using System.Reflection;
using MTGFabric.UI;
using NUnit.Framework;

namespace MTGFabric.Tests
{
    public sealed class CommanderMillMotionTests
    {
        [TestCase(true, true, true)]
        [TestCase(true, false, false)]
        [TestCase(false, true, false)]
        [TestCase(false, false, false)]
        public void SuppressesDecorativeFlightOnlyWithBothCommanderAndReducedMotion(bool commander, bool reduced,
            bool expected)
        {
            var policy = typeof(MillFlight).GetMethod("Suppressed", BindingFlags.Static | BindingFlags.NonPublic);
            Assert.That(policy.Invoke(null, new object[] { commander, reduced }), Is.EqualTo(expected));
        }
    }
}
