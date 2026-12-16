using System.Reflection;
using MTGFabric.UI;
using NUnit.Framework;

namespace MTGFabric.Tests
{
    public sealed class CommanderTurnBannerTests
    {
        static readonly MethodInfo StillOpacity = typeof(TurnBannerMotion).GetMethod(
            "StillOpacity", BindingFlags.Static | BindingFlags.NonPublic);

        static float Opacity(float age)
        {
            Assert.That(StillOpacity, Is.Not.Null);
            return (float)StillOpacity.Invoke(null, new object[] { age });
        }

        [TestCase(-0.1f, 0f)] // waiting for the previous turn's last card
        [TestCase(0f, 0f)]
        [TestCase(0.045f, 0.15625f)]
        [TestCase(0.09f, 0.5f)]
        [TestCase(0.18f, 1f)]
        [TestCase(0.4f, 1f)]
        [TestCase(0.62f, 1f)]
        [TestCase(0.72f, 0.5f)]
        [TestCase(0.77f, 0.15625f)]
        [TestCase(0.82f, 0f)]
        [TestCase(1f, 0f)]
        public void KeepsTheNormalHoldAndEndsOnTime(float age, float expected)
        {
            Assert.That(Opacity(age), Is.EqualTo(expected).Within(0.00001f));
        }

        [Test]
        public void FadesOnceWithoutPulsingOrFlashing()
        {
            float previous = 0f;
            for (int ms = 0; ms <= 830; ++ms)
            {
                float alpha = Opacity(ms / 1000f);
                Assert.That(alpha, Is.InRange(0f, 1f));
                if (ms <= 180) Assert.That(alpha, Is.GreaterThanOrEqualTo(previous));
                else if (ms <= 620) Assert.That(alpha, Is.EqualTo(1f).Within(0.00001f));
                else Assert.That(alpha, Is.LessThanOrEqualTo(previous));
                previous = alpha;
            }
        }
    }
}
