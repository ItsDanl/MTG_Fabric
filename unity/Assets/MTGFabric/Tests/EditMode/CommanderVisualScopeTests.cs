using System.Reflection;
using MTGFabric.UI;
using NUnit.Framework;
using UnityEngine;

namespace MTGFabric.Tests
{
    public sealed class CommanderVisualScopeTests
    {
        [TestCase(BoardView.Focus, "Commander", 3, true)]
        [TestCase(BoardView.Focus, "Commander", 4, true)]
        [TestCase(BoardView.Focus, "Commander", 2, false)]
        [TestCase(BoardView.Focus, "Commander", 0, false)]
        [TestCase(BoardView.Table, "Commander", 4, false)]
        [TestCase(BoardView.Windows, "Commander", 4, false)]
        [TestCase(BoardView.Focus, "Standard", 4, false)]
        [TestCase(BoardView.Focus, "Campaign", 4, false)]
        [TestCase(BoardView.Focus, "Overlord", 4, false)]
        [TestCase(BoardView.Focus, "commander", 4, false)]
        [TestCase(BoardView.Focus, null, 4, false)]
        public void OnlyLargeFocusCommanderTablesUseTheOrrery(BoardView view, string mode, int seats, bool expected)
        {
            MethodInfo scope = typeof(TableScreen).GetMethod("UsesOrreryStyle", BindingFlags.Static | BindingFlags.NonPublic);
            Assert.That(scope, Is.Not.Null);
            Assert.That(scope.Invoke(null, new object[] { view, mode, seats }), Is.EqualTo(expected));
        }

        [TestCase(0, 2)]
        [TestCase(1, 171)]
        [TestCase(7, 171)]
        [TestCase(8, 168)]
        [TestCase(9, 63)]
        [TestCase(10, 2)]
        [TestCase(24, 2)]
        public void HandAlignmentSpendsOnlySpareSpaceAndResets(int count, int expectedRight)
        {
            MethodInfo padding = typeof(TableScreen).GetMethod("HandRightPadding", BindingFlags.Static | BindingFlags.NonPublic);
            Assert.That(padding, Is.Not.Null);
            int Right(bool align, float width) => (int)padding.Invoke(null, new object[] { align, count, width });

            // 720p and 1080p both use a 1920-wide logical canvas. Simulate an ultrawide
            // shrinking to the smallest logical width and leaving/re-entering Focus.
            const float handWidth = 1090.42f, minimum = handWidth - 10.8f;
            int wide = Right(true, handWidth + 640);
            Assert.That(wide, Is.EqualTo(expectedRight));
            Assert.That(Right(true, minimum), Is.EqualTo(wide));
            Assert.That(Right(false, handWidth), Is.EqualTo(2));
            Assert.That(Right(true, handWidth), Is.EqualTo(wide));
            Assert.That(Right(true, 0), Is.EqualTo(2));
            if (wide > 2)
                Assert.That(2 + wide + 171.5f + (count - 1) * 105.35f, Is.LessThanOrEqualTo(minimum));
        }

        [TestCase(false, true, TextAnchor.LowerCenter)]
        [TestCase(false, false, TextAnchor.LowerCenter)]
        [TestCase(true, true, TextAnchor.LowerRight)]
        [TestCase(true, false, TextAnchor.LowerLeft)]
        public void LocalSupportFacesInwardWithoutLeavingTheBottomRow(bool split, bool lands, TextAnchor expected)
        {
            var align = typeof(TableScreen).GetMethod("LocalSupportAlignment", BindingFlags.Static | BindingFlags.NonPublic);
            Assert.That(align, Is.Not.Null);
            Assert.That(align.Invoke(null, new object[] { split, lands }), Is.EqualTo(expected));
        }

        [TestCase(0, 0, false)]
        [TestCase(0, 1, true)]
        [TestCase(1, 0, true)]
        [TestCase(1, 1, true)]
        [TestCase(2, 1, true)] // two identical Forests can separate without moving the opposite lane
        [TestCase(1, 3, true)]
        [TestCase(3, 1, true)]
        [TestCase(2, 2, true)]
        [TestCase(4, 0, true)]
        [TestCase(0, 4, true)]
        [TestCase(4, 1, false)]
        [TestCase(1, 4, false)]
        [TestCase(8, 0, false)]
        [TestCase(0, 8, false)]
        public void LocalSupportKeepsTheWalkerColumnAndCountsCardsNotPiles(int lands, int other, bool expected)
        {
            Assert.That(Gather(lands, other, 1604, 1, 0.84f), Is.EqualTo(expected));
            Assert.That(Gather(lands, other, 1604, 1, 1), Is.EqualTo(expected));
        }

        [Test]
        public void LocalSupportFallsBackBeforeItCouldChangePagingOrCardSize()
        {
            // Two half lanes, each with two 6-unit margins and a 2-unit gap between cells.
            const float two = (2 * 174.93f + 2 + 12) * 2;
            Assert.That(Gather(2, 1, two - 0.1f, 1, 1), Is.False);
            Assert.That(Gather(2, 1, two + 0.1f, 1, 1), Is.True);
            Assert.That(Gather(2, 1, 0, 1, 1), Is.False);

            // Two allies flank the player. The wide board could fit the row now,
            // but a resize before the next Forge snapshot must also leave room.
            const float share = 0.49f, wide = (2580 - 312) * share - 4;
            Assert.That(Gather(2, 1, wide, share, 0.84f), Is.False);
            Assert.That(Gather(3, 1, wide, share, 1), Is.False);
            Assert.That(Gather(1, 1, wide, share, 0.84f), Is.True);
            Assert.That(Gather(2, 1, wide, share, 1), Is.True);
        }

        static bool Gather(int lands, int other, float width, float share, float right)
        {
            var fit = typeof(TableScreen).GetMethod("CanGatherSupport", BindingFlags.Static | BindingFlags.NonPublic);
            Assert.That(fit, Is.Not.Null);
            return (bool)fit.Invoke(null, new object[] { lands, other, width, share, right, 2.1f * 0.7f * 0.85f });
        }

        [TestCase(0, false, true, null)]
        [TestCase(1, false, true, TextAnchor.UpperCenter)]
        [TestCase(1, false, false, TextAnchor.UpperCenter)]
        [TestCase(2, false, true, TextAnchor.UpperCenter)]
        [TestCase(2, true, true, TextAnchor.UpperRight)]
        [TestCase(2, true, false, TextAnchor.UpperLeft)]
        [TestCase(3, false, true, null)]
        [TestCase(8, true, false, null)]
        public void SparseSupportKeepsActualCardCountAndCentersWithinExistingBands(int count, bool split, bool lands, TextAnchor? expected)
        {
            MethodInfo align = typeof(TableScreen).GetMethod("SparseSupportAlignment", BindingFlags.Static | BindingFlags.NonPublic);
            Assert.That(align, Is.Not.Null);
            Assert.That(align.Invoke(null, new object[] { count, split, lands }), Is.EqualTo(expected));
        }
    }
}
