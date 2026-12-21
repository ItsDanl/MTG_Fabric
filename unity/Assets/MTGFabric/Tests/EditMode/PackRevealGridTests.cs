using System.Reflection;
using MTGFabric.UI;
using NUnit.Framework;

namespace MTGFabric.Tests
{
    public sealed class PackRevealGridTests
    {
        static (int columns, float cardWidth, int inset) Fit(float width, int cards) =>
            ((int, float, int))typeof(FlipCard).Assembly.GetType("MTGFabric.UI.PackRevealGrid", true)
                .GetMethod("Fit", BindingFlags.Static | BindingFlags.NonPublic)
                .Invoke(null, new object[] { width, cards });

        [TestCase(1766.4f, 8)] // 1920-wide reference canvas
        [TestCase(1177.6f, 7)] // 1280x720 lower-bound unscaled viewport
        [TestCase(942.08f, 5)] // 1024x768 lower-bound unscaled viewport
        [TestCase(470f, 2)]
        [TestCase(134f, 1)]
        [TestCase(46f, 1)]
        public void ActualViewportDeterminesColumnsWithoutHorizontalClipping(float width, int expectedColumns)
        {
            var fit = Fit(width, 18);
            Assert.AreEqual(expectedColumns, fit.columns);
            Assert.That(fit.cardWidth, Is.GreaterThan(0).And.LessThanOrEqualTo(150));
            Assert.That(fit.columns * fit.cardWidth + (fit.columns - 1) * 12 + 2 * fit.inset,
                Is.LessThanOrEqualTo(width + .001f));
            if (width >= 112) Assert.That(fit.cardWidth, Is.GreaterThanOrEqualTo(112));
        }

        [Test]
        public void RowsReflowToExposeEveryCardWithoutWastingColumnsInSmallPacks()
        {
            Assert.AreEqual(3, Fit(1766.4f, 3).columns);
            Assert.AreEqual(1, Fit(1766.4f, 0).columns);
            Assert.AreEqual(3, (18 + Fit(1766.4f, 18).columns - 1) / Fit(1766.4f, 18).columns);
            Assert.AreEqual(4, (18 + Fit(942.08f, 18).columns - 1) / Fit(942.08f, 18).columns);
        }

        [Test]
        public void EveryPositiveWidthAcrossAResizeSweepFitsWithoutOneRowOverflow()
        {
            for (int width = 1; width <= 2000; width++)
            {
                var fit = Fit(width, 20);
                float used = fit.columns * fit.cardWidth + (fit.columns - 1) * 12 + 2 * fit.inset;
                Assert.LessOrEqual(used, width + .001f, "width " + width);
            }
        }
    }
}
