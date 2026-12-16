using MTGFabric.UI;
using NUnit.Framework;

namespace MTGFabric.Tests
{
    public class FrameStatisticsTests
    {
        [Test]
        public void CompactReadoutUsesOnlyTheLastHalfSecond()
        {
            var stats = new FrameStatistics();
            Assert.IsFalse(stats.Sample(0.25f));
            Assert.IsFalse(stats.Sample(0.125f));
            Assert.IsTrue(stats.Sample(0.125f));
            Assert.AreEqual(6, stats.Fps);
            Assert.AreEqual(250, stats.WorstMs);
            for (int i = 0; i < 4; i++) Assert.AreEqual(i == 3, stats.Sample(0.125f));
            Assert.AreEqual(8, stats.Fps);
            Assert.AreEqual(125, stats.WorstMs);
            Assert.AreEqual(0, stats.Count, "compact mode must not collect detailed samples");
        }

        [Test]
        public void PercentilesUseNearestRankInMillisecondsNotTheWorstFrame()
        {
            var stats = new FrameStatistics();
            stats.Reset(true);
            for (int i = 99; i >= 1; i--) Assert.IsFalse(stats.Sample(i / 10000f));
            Assert.IsTrue(stats.Sample(0.5f));
            Assert.AreEqual(100, stats.Count);
            Assert.AreEqual(9.5f, stats.P95Ms, 0.001f);
            Assert.AreEqual(9.9f, stats.P99Ms, 0.001f);
            Assert.AreEqual(500, stats.WorstMs);
        }

        [Test]
        public void RollingWindowEvictsOldestFramesEvenAfterSorting()
        {
            var stats = new FrameStatistics();
            stats.Reset(true);
            // The two oldest frames are slow. At 120 samples p99 is the second-largest value.
            stats.Sample(1f);
            stats.Sample(0.75f);
            for (int i = 2; i < FrameStatistics.Capacity; i++) stats.Sample(0.5f);
            Assert.AreEqual(750, stats.P99Ms);
            Assert.AreEqual(500, stats.P95Ms);
            Assert.IsTrue(stats.Sample(0.5f));
            Assert.AreEqual(FrameStatistics.Capacity, stats.Count);
            Assert.AreEqual(500, stats.P99Ms, "sorting must not reorder the eviction queue");
        }

        [Test]
        public void RollingPercentilesMatchASortedReferenceAcrossSeveralWraps()
        {
            var stats = new FrameStatistics();
            stats.Reset(true);
            var random = new System.Random(6401);
            var recent = new System.Collections.Generic.Queue<float>();
            for (int i = 0; i < FrameStatistics.Capacity * 4; i++)
            {
                float dt = random.Next(4, 80) / 1024f;
                recent.Enqueue(dt);
                if (recent.Count > FrameStatistics.Capacity) recent.Dequeue();
                if (!stats.Sample(dt)) continue;
                var expected = recent.ToArray();
                System.Array.Sort(expected);
                Assert.AreEqual(expected[(int)System.Math.Ceiling(expected.Length * 0.95) - 1] * 1000, stats.P95Ms);
                Assert.AreEqual(expected[(int)System.Math.Ceiling(expected.Length * 0.99) - 1] * 1000, stats.P99Ms);
            }
        }

        [Test]
        public void ResetDropsOldSamplesAndThePartialRefreshInterval()
        {
            var stats = new FrameStatistics();
            stats.Reset(true);
            stats.Sample(2);
            stats.Sample(0.25f);
            stats.Reset(false);
            Assert.IsFalse(stats.Detailed);
            Assert.AreEqual(0, stats.Count);
            Assert.AreEqual(0, stats.P99Ms);
            Assert.IsFalse(stats.Sample(0.25f));
            stats.Reset(true);
            Assert.IsFalse(stats.Sample(0.25f));
            Assert.IsTrue(stats.Sample(0.25f));
            Assert.AreEqual(2, stats.Count);
            Assert.AreEqual(250, stats.P95Ms);
            Assert.AreEqual(250, stats.P99Ms);
        }

        [Test]
        public void InvalidDurationsCannotPoisonTheNextReading()
        {
            var stats = new FrameStatistics();
            stats.Reset(true);
            foreach (float dt in new[] { 0f, -1f, float.NaN, float.PositiveInfinity, float.NegativeInfinity })
                Assert.IsFalse(stats.Sample(dt));
            Assert.IsTrue(stats.Sample(0.5f));
            Assert.AreEqual(1, stats.Count);
            Assert.AreEqual(2, stats.Fps);
            Assert.AreEqual(500, stats.P95Ms);
            Assert.AreEqual(500, stats.P99Ms);
        }
    }
}
