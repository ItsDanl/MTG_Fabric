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

        [TestCase(true, true, false, 56f, true, false)]      // dense opponents
        [TestCase(true, true, false, 72f, true, false)]      // dense local
        [TestCase(true, true, false, 139.65f, true, false)]  // largest local
        [TestCase(true, true, false, 159.99f, true, false)]
        [TestCase(true, true, false, 160f, false, true)]
        [TestCase(true, true, true, 72f, false, true)]       // existing hidden placeholder, not the name
        [TestCase(true, false, false, 72f, false, true)]     // hand/stack/popup
        [TestCase(false, true, false, 72f, true, true)]      // legacy presentation
        [TestCase(false, false, false, 72f, false, true)]
        public void OnlyPlatedMultiplayerCommanderCardsOmitTheFallbackTitle(bool commanderSeats, bool battlefield,
            bool faceDown, float width, bool plate, bool inner)
        {
            MethodInfo layers = typeof(CardWidget).GetMethod("TitleLayers", BindingFlags.Static | BindingFlags.NonPublic);
            Assert.That(layers, Is.Not.Null);
            Assert.That(layers.Invoke(null, new object[] { battlefield, faceDown, width, commanderSeats }),
                Is.EqualTo((plate, inner)));
        }

        [TestCase(true, ">", 10, 0, false, ">\n+10", false)]
        [TestCase(true, "<", 5, 0, false, "<\n+5", false)]
        [TestCase(true, "<", 0, 0, false, "<", true)]
        [TestCase(true, ">", 0, 0, false, ">", true)]
        [TestCase(true, ">", 1, 0, true, ">\n+1\n!", false)]
        [TestCase(true, "<", 103, 12, true, "<\n+103\n!12", false)]
        [TestCase(true, ">", 10000, 10000, false, ">\n+10000\n!10000", false)]
        [TestCase(false, ">", 10, 2, true, ">\n10\n!2", false)]
        [TestCase(false, "<", 5, 0, true, "<\n5\n!", false)]
        [TestCase(false, ">", 0, 0, false, ">", false)]
        public void OnlyFocusCommanderAddsTheHiddenCardPrefixAndDimsEmptyEdges(
            bool focus, string arrow, int count, int legal, bool marked, string expected, bool dim)
        {
            var label = typeof(TableScreen).GetMethod("BoardPageLabel", BindingFlags.Static | BindingFlags.NonPublic);
            Assert.That(label, Is.Not.Null);
            Assert.That(label.Invoke(null, new object[] { focus, arrow, count, legal, marked }),
                Is.EqualTo((expected, focus ? 2 : 6, dim)));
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

        [TestCase(1)]
        [TestCase(2)]
        [TestCase(3)]
        [TestCase(4)]
        [TestCase(5)]
        [TestCase(7)]
        [TestCase(8)]
        [TestCase(10)]
        [TestCase(24)]
        [TestCase(100)]
        public void RestingFanKeepsWholeFacesBetweenScreenAndBoard(int count)
        {
            const BindingFlags flags = BindingFlags.Static | BindingFlags.NonPublic;
            MethodInfo pose = typeof(HandCard).GetMethod("RestPose", flags);
            (float angle, float y) At(int i, bool playable, bool fit) =>
                ((float, float))pose.Invoke(null, new object[] { i, count, playable, fit });
            float Table(string field) => (float)typeof(TableScreen).GetField(field, flags).GetRawConstantValue();

            // AspectScaler gives 720p and ultrawide at least 1080 logical units vertically.
            // Hand and My Board are both inset by 2. Use even the unmasked square corners.
            float halfH = Table("HandCell") / 2, halfW = CardWidget.BaseWidth * Table("HandScale") / 2;
            float centre = 2 + halfH - Table("HandCell") * Table("HandHidden");
            float board = 2 + 1080 * Table("HandTop");
            for (int i = 0; i < count; i++)
            {
                var rest = At(i, false, true);
                var ready = At(i, true, true);
                var opposite = At(count - 1 - i, false, true);
                Assert.That((opposite.angle, opposite.y), Is.EqualTo((-rest.angle, rest.y)));
                Assert.That(ready.angle, Is.EqualTo(rest.angle));
                Assert.That(ready.y - rest.y, Is.GreaterThanOrEqualTo(8f));
                if (count > 1 && i == 0) Assert.That(rest.angle, Is.GreaterThan(0));
                double radians = System.Math.Abs(rest.angle) * System.Math.PI / 180;
                double extent = halfW * System.Math.Sin(radians) + halfH * System.Math.Cos(radians);
                Assert.That(centre + rest.y - extent, Is.GreaterThanOrEqualTo(1), "bottom, card " + i);
                Assert.That(centre + ready.y + extent, Is.LessThanOrEqualTo(board - 1), "top, card " + i);

                // Reused widgets outside this mode must recover the original step, drop and lift.
                float k = i - (count - 1) / 2f, max = Mathf.Max(1, (count - 1) / 2f);
                float step = Mathf.Min(4f, 28f / count);
                float drop = (k / max) * (k / max) * Mathf.Min(12f, max * max * step * .8f);
                Assert.That(At(i, false, false), Is.EqualTo((-k * step, -drop)));
                Assert.That(At(i, true, false), Is.EqualTo((-k * step, 16f - drop)));
            }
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
