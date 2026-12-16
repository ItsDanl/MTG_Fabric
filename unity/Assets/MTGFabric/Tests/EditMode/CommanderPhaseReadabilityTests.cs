using System.Reflection;
using MTGFabric.Protocol;
using MTGFabric.UI;
using NUnit.Framework;
using UnityEngine;

namespace MTGFabric.Tests
{
    public sealed class CommanderPhaseReadabilityTests
    {
        const BindingFlags PrivateStatic = BindingFlags.NonPublic | BindingFlags.Static;

        [TestCase(true, true, 0, null, "Ada", "<b>YOUR TURN</b> \u00b7 14")]
        [TestCase(true, true, 0, "day", null, "DAY   <b>YOUR TURN</b> \u00b7 14")]
        [TestCase(true, true, 0, "night", "Ada", "NIGHT   <b>YOUR TURN</b> \u00b7 14")]
        [TestCase(true, true, 4, null, "Ada", "<b>YOUR TURN</b>   ROUND 4")]
        [TestCase(true, false, 0, null, "AI 2 (deck)", "<b>AI 2</b>   TURN 14")]
        [TestCase(true, false, 4, "night", "Juniper Vale", "NIGHT   <b>Juniper Vale</b>   ROUND 4")]
        [TestCase(true, false, 0, null, null, "TURN 14")]
        [TestCase(false, true, 0, null, "Ada", "<b>YOUR TURN</b>   TURN 14")]
        [TestCase(false, true, 4, "day", "Ada", "DAY   <b>YOUR TURN</b>   ROUND 4")]
        [TestCase(false, false, 0, "day", "Juniper Vale", "DAY   <b>Juniper Vale</b>   TURN 14")]
        public void OnlyTheLocalFocusFallbackShortens(bool focus, bool mine, int round, string sky, string actor, string expected)
        {
            var state = new StateMessage { round = round, turn = 14, dayTime = sky };
            var caption = typeof(TableScreen).GetMethod("TurnCaption", PrivateStatic);
            Assert.That(caption, Is.Not.Null);
            Assert.That(caption.Invoke(null, new object[] { state, mine, focus, actor }), Is.EqualTo(expected));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void FocusDotStaysInItsHitHalfAndClearOfThePhaseName(bool top)
        {
            var offset = typeof(TableScreen).GetMethod("StopMarkerOffset", PrivateStatic);
            Assert.That(offset, Is.Not.Null);
            Vector2 At(bool focus) => (Vector2)offset.Invoke(null, new object[] { focus, top });
            var p = At(true);
            // Measured from the chip centre. The label starts 12 units below strip centre.
            const float radius = 3.5f, half = 15, chipY = 8;
            float y = (top ? half : -half) + p.y;
            Assert.That(p.x - radius, Is.GreaterThanOrEqualTo(8));
            Assert.That(p.x + radius, Is.LessThanOrEqualTo(half));
            Assert.That(top ? y : -y, Is.InRange(radius, half - radius));
            Assert.That(chipY + y - radius, Is.GreaterThanOrEqualTo(-12 + 5));
            Assert.That(chipY + y + radius, Is.LessThanOrEqualTo(31 - 5));
            Assert.That(At(false), Is.EqualTo(new Vector2(0, top ? 5 : -5)));
            Assert.That(At(true), Is.EqualTo(p));
        }
    }
}
