using MTGFabric.UI;
using NUnit.Framework;
using UnityEngine;

namespace MTGFabric.Tests
{
    public sealed class CommanderTableSurfaceTests
    {
        [Test]
        public void SharedPaintLeavesTheInteriorTransparentButAllFourCueEdgesOpaque()
        {
            const int n = CommanderTableSurface.FrameSize;
            var local = CommanderTableSurface.PaintFrame(0, true);
            var opponent = CommanderTableSurface.PaintFrame(3, true);
            Assert.That(local[n * (n / 2) + n / 2].a, Is.Zero);
            for (int i = 20; i < n - 20; i++)
            {
                Assert.That(local[2 * n + i].a, Is.EqualTo(255));
                Assert.That(local[(n - 3) * n + i].a, Is.EqualTo(255));
                Assert.That(local[i * n + 2].a, Is.EqualTo(255));
                Assert.That(local[i * n + n - 3].a, Is.EqualTo(255));
            }
            Assert.That(local[(n - 4) * n + 22], Is.Not.EqualTo(opponent[(n - 4) * n + 22]));
        }

        [Test]
        public void IdleSeatsLeaveOnlyOneShortOwnershipCatch()
        {
            const int n = CommanderTableSurface.FrameSize;
            var idle = CommanderTableSurface.PaintFrame(0, false);
            int shown = 0;
            for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                if (idle[y * n + x].a == 0) continue;
                Assert.That(y, Is.GreaterThan(n - 7));
                Assert.That(x, Is.InRange(14, 27));
                shown++;
            }
            Assert.That(shown, Is.InRange(1, 84));
        }

        [TestCase(false, false, false, false)]
        [TestCase(false, true, false, true)]
        [TestCase(false, false, true, true)]
        [TestCase(false, true, true, true)]
        [TestCase(true, true, true, false)]
        [TestCase(true, false, false, false)]
        public void PerimeterBelongsOnlyToLiveSeatCues(bool lost, bool outlined, bool selected, bool shown) =>
            Assert.That(CommanderTableSurface.NeedsCuePerimeter(lost, outlined, selected), Is.EqualTo(shown));

        [Test]
        public void OnlyCompatibleStockArtIsRecognized()
        {
            var stock = new[] { 0x04151C,0x041B23,0x03161C,0x01141A,0x09262C,0x02151B,0x04171D,0x0D2A30,0x051920 };
            Color32 Sample(int i) => new Color32((byte)(stock[i] >> 16), (byte)(stock[i] >> 8), (byte)stock[i], 255);
            Assert.That(CommanderTableSurface.MatchesStockSamples(0, 1280, 720, Sample), Is.True);
            Assert.That(CommanderTableSurface.MatchesStockSamples(0, 1024, 512, Sample), Is.True);
            Assert.That(CommanderTableSurface.MatchesStockSamples(0, 720, 720, Sample), Is.False);
            Assert.That(CommanderTableSurface.MatchesStockSamples(0, 1280, 720, _ => new Color32(60, 26, 17, 255)), Is.False);
        }
    }
}
