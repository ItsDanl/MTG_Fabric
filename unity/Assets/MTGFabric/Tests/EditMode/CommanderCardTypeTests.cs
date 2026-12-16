using System;
using System.Reflection;
using MTGFabric.UI;
using NUnit.Framework;

namespace MTGFabric.Tests
{
    public sealed class CommanderCardTypeTests
    {
        static readonly MethodInfo Band = typeof(CardWidget).GetMethod("CompactTypeBand",
            BindingFlags.Static | BindingFlags.NonPublic);

        [TestCase(false, false)]
        [TestCase(false, true)]
        [TestCase(true, false)]
        [TestCase(true, true)]
        public void CompactFaceBorrowsOnlyVacantRows(bool busyTop, bool rules)
        {
            // The smallest opponent card, minimum local, largest regular and upper plate boundary.
            foreach (float scale in new[] { .56f, .72f, 1f, 1.3965f, 1.5999f })
            {
                var (bottom, top, size) = ((float, float, float))Band.Invoke(null, new object[] { scale, busyTop, rules });
                float inner = (CardWidget.BaseHeight - 8) * scale;
                float plate = Math.Max(15, Math.Min(22, CardWidget.BaseHeight * scale * .13f));
                float typeStart = 4 * scale + inner * (1 - top);
                float smallType = Math.Max(9, 12 * scale) * .8f;
                Assert.That(typeStart, Is.GreaterThan(plate));
                if (busyTop)
                {
                    Assert.That(top, Is.LessThanOrEqualTo(.58f), "Mana row or token sash");
                    Assert.That(typeStart, Is.GreaterThan(plate + 4 + 18 * scale + 4), "Count badge");
                }
                else Assert.That(top, Is.GreaterThan(.58f));
                Assert.That(bottom, Is.EqualTo(rules ? .42f : .28f), "Rules row / lower P/T reservation");
                Assert.That(size, Is.GreaterThan(smallType));
                Assert.That(size, Is.LessThanOrEqualTo((top - bottom) * inner));
                Assert.That(size, Is.LessThanOrEqualTo(20f));
            }
        }

        [TestCase("Creature - Elf Druid", "Creature")]
        [TestCase("Legendary Artifact Creature - Golem", "Legendary Artifact Creature")]
        [TestCase("Snow Land - Forest", "Snow Land")]
        [TestCase("Creature // Land", "Creature // Land")]
        [TestCase(null, "")]
        public void FaceTextUsesTheCurrentForgeTypeWithoutGuessing(string visibleType, string expected)
        {
            var type = typeof(CardWidget).GetMethod("ShortType", BindingFlags.Static | BindingFlags.NonPublic);
            Assert.That(type.Invoke(null, new object[] { visibleType }), Is.EqualTo(expected));
        }
    }
}
