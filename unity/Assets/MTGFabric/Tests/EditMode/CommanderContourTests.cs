using System;
using System.Reflection;
using MTGFabric.Game;
using MTGFabric.UI;
using NUnit.Framework;
using UnityEngine;

namespace MTGFabric.Tests
{
    public sealed class CommanderContourTests
    {
        static readonly Type Dock = typeof(CardWidget).Assembly.GetType("MTGFabric.UI.CommanderDockContour", true);
        static object Call(string name, params object[] args) =>
            Dock.GetMethod(name, BindingFlags.Static | BindingFlags.NonPublic).Invoke(null, args);

        [TestCase(CardHighlight.None, true)]
        [TestCase(CardHighlight.Playable, true)]
        [TestCase(CardHighlight.AutoTap, true)]
        [TestCase(CardHighlight.Selectable, false)]
        [TestCase(CardHighlight.Chosen, false)]
        public void ExistingTargetRingIsNotDrawnTwice(CardHighlight state, bool needsDockPaint) =>
            Assert.AreEqual(needsDockPaint, Call("NeedsRim", state));

        [TestCase(122.5f)]
        [TestCase(104.125f)]
        public void BorderTracksPrintedCardRadiusAtBothDockScales(float width)
        {
            float unit = (float)Call("Unit", width);
            Assert.That(6 * unit, Is.EqualTo(width * .045f).Within(1e-5f));
            Assert.That(4 * unit * (720f / 1080f), Is.InRange(2f, 3f));
        }

        [Test]
        public void CardRimHasFourEqualEdgesAndTransparentInteriorAndCorners()
        {
            var pixels = (Color32[])Call("Pixels");
            int n = (int)Math.Sqrt(pixels.Length), mid = n / 2;
            Assert.AreEqual(40, n);
            byte At(int x, int y) => pixels[y*n+x].a;
            Assert.AreEqual(0, At(mid, mid));
            Assert.AreEqual(0, At(0, 0));
            Assert.AreEqual(0, At(2, 2));
            for (int i = 0; i < n; ++i)
            for (int j = 0; j < n; ++j)
            {
                byte a = At(i, j);
                if (a != At(j,i) || a != At(n-1-i,j) || a != At(i,n-1-j))
                    Assert.Fail($"Asymmetric edge at {i},{j}");
            }
            for (int y=1; y<=4; y++) Assert.Greater(At(mid,y), At(mid,y-1));
            Assert.Greater(At(mid,4), 200);
            for (int i=13; i<n-13; ++i)
                for (int j=13; j<n-13; ++j) Assert.Zero(At(i,j));
        }

        [Test]
        public void AtlasCapsCannotPaintCornersOfRoundTurnOrPriorityIcon()
        {
            var p=CommanderSeatInlay.Raster(CommanderSeatInlay.Part.Halo,out int w,out int h);
            for(int y=0;y<h;y++)
            for(int x=0;x<w;x++)
            {
                double dx=x+.5-w*.5,dy=y+.5-h*.5,d=Math.Sqrt(dx*dx+dy*dy);
                if ((d<=41 || d>=53) && p[y*w+x].a!=0) Assert.Fail("Not hollow and circular");
            }
            Assert.AreEqual(p[(h/2)*w+w/2+47].a,p[(h/2+47)*w+w/2].a);
        }
    }
}
