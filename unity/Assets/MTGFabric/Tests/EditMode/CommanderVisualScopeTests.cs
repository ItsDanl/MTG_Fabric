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

        [TestCase(true, TextAnchor.LowerRight)]
        [TestCase(false, TextAnchor.LowerLeft)]
        public void LocalSupportGrowsOutwardFromTheBottomRow(bool lands, TextAnchor expected)
        {
            var align = typeof(TableScreen).GetMethod("LocalSupportAlignment", BindingFlags.Static | BindingFlags.NonPublic);
            Assert.That(align, Is.Not.Null);
            Assert.That(align.Invoke(null, new object[] { lands }), Is.EqualTo(expected));
        }

        [TestCase(1, 0)]
        [TestCase(0, 1)]
        [TestCase(2, 1)]
        [TestCase(1, 2)]
        [TestCase(2, 2)]
        [TestCase(3, 2)]
        [TestCase(2, 3)]
        [TestCase(4, 4)]
        [TestCase(7, 1)]
        public void LocalSupportHoldsFullBoardAxisWhenOriginalCellsFit(int lands, int other)
        {
            // At 720p the full stock console still uses 1080 logical height.
            // An empty half stays reserved, and a walker must not redefine the center.
            Assert.That(Split(lands, other, 1593.2f, 0.84f, 174.93f, 362), Is.EqualTo(0.5f));
            Assert.That(Split(lands, other, 1593.2f, 1, 174.93f, 362), Is.EqualTo(0.5f));
        }

        [TestCase(7, 1, 0.6273f)]
        [TestCase(1, 7, 0.2127f)]
        [TestCase(4, 4, 0.4692f)]
        public void LocalSupportClampsOnlyAsFarAsAFullSingleRowNeeds(int lands, int other, float expected)
        {
            Assert.That(Split(lands, other, 1593.2f, 0.84f, 134.2f, 134.2f), Is.EqualTo(expected).Within(.0002f));
            Assert.That(Split(1, 7, 1593.2f, 0.84f, 174.93f, 362), Is.EqualTo(.3669f).Within(.0002f));
        }

        [Test]
        public void LocalSupportRejectsInfeasibleRowsInsteadOfShrinkingOrPaging()
        {
            Assert.That(Split(0, 0, 1593.2f, 1, 174.93f, 362), Is.EqualTo(-1));
            Assert.That(Split(8, 8, 778.63f, 0.84f, 174.93f, 362), Is.EqualTo(-1));
            Assert.That(Split(5, 5, 1593.2f, 0.84f, 134.2f, 134.2f), Is.EqualTo(-1));
            Assert.That(Split(2, 1, 0, 1, 174.93f, 362), Is.EqualTo(-1));
        }

        static float Split(int lands, int other, float width, float right, float cell, float height)
        {
            var split = typeof(TableScreen).GetMethod("LocalSupportSplit", BindingFlags.Static | BindingFlags.NonPublic);
            Assert.That(split, Is.Not.Null);
            return (float)split.Invoke(null, new object[] { lands, other, width, right, cell, cell, height });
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
