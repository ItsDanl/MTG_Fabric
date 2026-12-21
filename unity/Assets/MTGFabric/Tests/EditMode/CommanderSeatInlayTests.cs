using System;
using MTGFabric.Protocol;
using MTGFabric.UI;
using NUnit.Framework;
using UnityEngine;
using Part = MTGFabric.UI.CommanderSeatInlay.Part;

namespace MTGFabric.Tests
{
    public sealed class CommanderSeatInlayTests
    {
        [TestCase("Commander", 2, false)]
        [TestCase("Commander", 3, true)]
        [TestCase("Commander", 4, true)]
        [TestCase("Commander", 6, true)]
        [TestCase("Standard", 4, false)]
        [TestCase("Campaign", 4, false)]
        [TestCase("Overlord", 4, false)]
        [TestCase(null, 4, false)]
        public void OnlyMultiplayerCommander(string mode, int n, bool applies)
        {
            var hello = new HelloMessage { gameType = mode };
            var state = new StateMessage();
            for (int i = 0; i < n; ++i) state.players.Add(new PlayerState { id = i, lost = i == 1 });
            Assert.AreEqual(applies, CommanderSeatInlay.Applies(hello, state));
            Assert.IsFalse(CommanderSeatInlay.Applies(null, state));
            Assert.IsFalse(CommanderSeatInlay.Applies(hello, null));
        }

        static double Contrast(Color32 a, Color32 b)
        {
            double Channel(byte value)
            {
                double v = value / 255.0;
                return v <= .04045 ? v / 12.92 : Math.Pow((v + .055) / 1.055, 2.4);
            }
            double L(Color32 c) => .2126 * Channel(c.r) + .7152 * Channel(c.g) + .0722 * Channel(c.b);
            double x = L(a), y = L(b);
            return (Math.Max(x, y) + .05) / (Math.Min(x, y) + .05);
        }

        [TestCase(Part.Name)]
        [TestCase(Part.Turn)]
        public void NoHighlightUnderTheText(Part part)
        {
            var pixels = CommanderSeatInlay.Raster(part, out int w, out int h);
            Assert.AreEqual(236 - 44, w);
            Assert.AreEqual(60, h);
            // PlayerInfo's complete name/count rectangle. Even the smaller red combat mark must read.
            double worst = 21;
            foreach (var ink in new[] { new Color32(174, 182, 196, 255), new Color32(234, 196, 110, 255),
                                         new Color32(240, 243, 248, 255), new Color32(248, 113, 113, 255) })
                for (int top = 4; top < 58; ++top)
                for (int x = 98 - 44; x < w; ++x)
                {
                    var bg = pixels[(h - 1 - top) * w + x];
                    if (bg.a != 255) Assert.Fail($"Transparent paint at {x}, {top}");
                    worst = Math.Min(worst, Contrast(ink, bg));
                }
            Assert.GreaterOrEqual(worst, 4.5);
            var notch = pixels[(h - 1 - 6) * w + 41];
            Assert.AreEqual(part == Part.Turn, notch.g > 200 && notch.r < 150); // ECLIPSE: the emerald turn cut
        }

        [TestCase(Part.Life)]
        [TestCase(Part.LowLife)]
        public void LifePlateKeepsWarningAndWhiteNumber(Part part)
        {
            var pixels = CommanderSeatInlay.Raster(part, out int w, out int h);
            Assert.AreEqual(92 - 2, w);
            Assert.AreEqual(44 - 2, h);
            var middle = pixels[(h / 2) * w + w / 2];
            Assert.AreEqual(part == Part.LowLife, middle.r > 3 * middle.g);
            double worst = 21;
            foreach (var p in pixels)
                if (p.a != 0) worst = Math.Min(worst, Contrast(new Color32(255, 255, 255, 255), p));
            Assert.GreaterOrEqual(worst, 4.5);
        }

        [Test]
        public void PriorityIsARingAndDoesNotWashOutTheName()
        {
            var pixels = CommanderSeatInlay.Raster(Part.Halo, out int w, out int h);
            Assert.AreEqual(88 + 2 * 22, w);
            Assert.AreEqual(w, h);
            Assert.AreEqual(0, pixels[h / 2 * w + w / 2].a);
            Assert.Greater(pixels[h / 2 * w + w / 2 + 47].a, 200);
            for (int y = 0; y < h; ++y)
            for (int x = w / 2 + (98 - 44) - 1; x < w; ++x)
                if (pixels[y * w + x].a != 0) Assert.Fail("Halo reaches name or its bilinear sample.");
        }
    }
}
