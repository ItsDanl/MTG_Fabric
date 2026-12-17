using System;
using System.Linq;
using System.Reflection;
using MTGFabric.UI;
using NUnit.Framework;
using UnityEngine;

namespace MTGFabric.Tests
{
    public sealed class CommanderMatchLogMaterialTests
    {
        [Test]
        public void SharedLogGrainOnlyDarkensAndHasABoundedEffectiveOpacity()
        {
            const BindingFlags StaticHidden = BindingFlags.Static | BindingFlags.NonPublic;
            var tintMethod = typeof(CommanderUiMaterial).GetMethod("MatchLogTint", StaticHidden);
            var grainMethod = typeof(CommanderUiMaterial).GetMethod("BrushedPixels", StaticHidden);
            var tint = (Color)tintMethod.Invoke(null, new object[] { .98f });
            var grain = (Color32[])grainMethod.Invoke(null, null);
            Assert.AreEqual(0f, tint.r);
            Assert.AreEqual(0f, tint.g);
            Assert.AreEqual(0f, tint.b);
            Assert.AreEqual(4096, grain.Length);

            var alphas = grain.Select(pixel => tint.a * pixel.a / 255.0).ToArray();
            Assert.That(alphas.Min(), Is.EqualTo(.00369).Within(.00001));
            Assert.That(alphas.Average(), Is.EqualTo(.03018).Within(.00001));
            Assert.That(alphas.Max(), Is.EqualTo(.08071).Within(.00001));
            Assert.AreEqual(0f, ((Color)tintMethod.Invoke(null, new object[] { 0f })).a);

            // Nominal sRGB model over a fully white underlay. Black-only blending can't make
            // any background channel lighter, so this quiet log ink's contrast never decreases.
            var background = new[] { .035 * .98 + .02, .065 * .98 + .02, .1 * .98 + .02 };
            var ink = new[] { 138 / 255.0, 147 / 255.0, 166 / 255.0 };
            double Linear(double s) => s <= .04045 ? s / 12.92 : Math.Pow((s + .055) / 1.055, 2.4);
            double Luminance(double[] rgb) => .2126 * Linear(rgb[0]) + .7152 * Linear(rgb[1]) + .0722 * Linear(rgb[2]);
            double Contrast(double[] rgb) => (Luminance(ink) + .05) / (Luminance(rgb) + .05);
            double baseline = Contrast(background);
            Assert.That(baseline, Is.GreaterThan(5.9));
            foreach (double alpha in new[] { alphas.Min(), alphas.Max() })
                Assert.That(Contrast(background.Select(channel => channel * (1 - alpha)).ToArray()), Is.GreaterThanOrEqualTo(baseline));
        }
    }
}
