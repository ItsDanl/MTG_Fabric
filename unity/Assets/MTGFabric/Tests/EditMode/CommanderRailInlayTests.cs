using System.Reflection;
using MTGFabric.UI;
using NUnit.Framework;
using UnityEngine;

namespace MTGFabric.Tests
{
    public sealed class CommanderRailInlayTests
    {
        static Color32[] Raster()
        {
            var type = typeof(TableScreen).Assembly.GetType("MTGFabric.UI.CommanderRailInlay", true);
            return (Color32[])type.GetMethod("Paint", BindingFlags.Static | BindingFlags.NonPublic).Invoke(null, null);
        }

        [Test]
        public void CutIsStableAndLeavesTheStoneExposed()
        {
            var px = Raster();
            Assert.That(px.Length, Is.EqualTo(180 * 468));
            var repeat = Raster();
            int painted = 0, gleam = 0, shadow = 0, min = 255, max = 0;
            for (int i = 0; i < px.Length; i++)
            {
                var p = px[i];
                if (p.r != repeat[i].r || p.g != repeat[i].g || p.b != repeat[i].b || p.a != repeat[i].a)
                    Assert.Fail("Non-repeatable paint at " + i);
                if (p.a == 0) continue;
                painted++;
                if (p.r > 150)
                {
                    gleam++;
                    min = System.Math.Min(min, p.a);
                    max = System.Math.Max(max, p.a);
                }
                if (p.r < 8) shadow++;
            }
            Assert.That(painted, Is.InRange(4000, 5400)); // less than 7% of the sprite
            Assert.That(shadow, Is.GreaterThan(gleam));
            Assert.That(gleam, Is.InRange(900, 1300));
            Assert.That(max - min, Is.GreaterThan(20));
            Assert.That(max, Is.LessThan(81)); // low-contrast shoulder, not a live target
        }

        [Test]
        public void NoSideWallOrUnderpaintBehindTheControls()
        {
            var px = Raster();
            for (int x = 0; x < 180; x++)
            {
                Assert.AreEqual(0, px[467 * 180 + x].a);
                if (x < 168 || x >= 177) Assert.AreEqual(0, px[x].a);
            }
            for (int y = 0; y < 468; y++)
            {
                Assert.AreEqual(0, px[y * 180 + 179].a);
                if (y < 456 || y >= 465) Assert.AreEqual(0, px[y * 180].a);
            }
            Assert.That(px[172].a, Is.GreaterThan(0)); // centred above the keys
            Assert.That(px[460 * 180].a, Is.GreaterThan(0)); // tangent at the seam
        }
    }
}
