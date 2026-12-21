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
        public void LocalIdleSeatKeepsOnlyItsShortOwnershipCatch()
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

        [TestCase(1)]
        [TestCase(2)]
        [TestCase(3)]
        [TestCase(4)]
        [TestCase(5)]
        public void RemoteIdleCutJoinsTheHeaderAndStopsBesideThePiles(int seat)
        {
            const int n = CommanderTableSurface.FrameSize;
            var idle = CommanderTableSurface.PaintFrame(seat, false);
            var cue = CommanderTableSurface.PaintFrame(seat, true);
            var tint = cue[(n - 4) * n + 22];
            for (int x = 18; x < n - 18; x++)
            {
                var c = idle[(n - 4) * n + x];
                Assert.That(c.a, Is.GreaterThan(0), "Interrupted header at " + x);
                Assert.That((c.r, c.g, c.b), Is.EqualTo((tint.r, tint.g, tint.b)));
                if (x > 27) Assert.That(c.a, Is.InRange(90, 127));
            }
            // Returns flank the pile row, never a closed panel or an interior wash.
            for (int top = 18; top < 40; top++)
            {
                int row = (n - 1 - top) * n;
                Assert.That(idle[row + 3].a, Is.InRange(90, 127));
                Assert.That(idle[row + n - 4].a, Is.InRange(90, 127));
            }
            for (int i = 0; i < idle.Length; i++)
            {
                if (idle[i].a == 0) continue;
                Assert.That(i / n, Is.GreaterThanOrEqualTo(n - 40));
                Assert.That(cue[i].a, Is.EqualTo(255), "Paint crossed the existing rim");
            }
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
        public void PaintKeepsInheritedAndExplicitMixedSeatPreferences()
        {
            var painted = new CommanderTableSurface.LayoutPin(-1, -1, 240, 102);
            var generated = new CommanderTableSurface.LayoutPin(-1, -1, 92, 92);
            var explicitCustom = new CommanderTableSurface.LayoutPin(215, 95, 240, 92);
            Assert.That(new[] { painted.Width, generated.Width, explicitCustom.Width }, Is.EqualTo(new[] { 240f, 92f, 215f }));
            Assert.That(new[] { painted.Height, generated.Height, explicitCustom.Height }, Is.EqualTo(new[] { 102f, 92f, 95f }));
            Assert.That(painted.OriginalWidth, Is.EqualTo(-1));
            Assert.That(painted.OriginalHeight, Is.EqualTo(-1));
            Assert.That(explicitCustom.OriginalWidth, Is.EqualTo(215));
            Assert.That(explicitCustom.OriginalHeight, Is.EqualTo(95));
        }

        [Test]
        public void BorderOnlyOverridesAndUnrecognizedBackdropsStayDistinctFromStock()
        {
            int[] stock = {
                0x03151B,0x000D13,0x07161A,0x071619,0x07171B,0x010D13,0x01191E,0x011017,0x041217,0x02171D,0x061517,0x04151A,0x040E12,0x010F14,0x213C3C,0x02141A,0x05161B,0x455449,0x05151A,0x01151B,0x011319,0x02151B,0x031217,0x01131A,0x061315,0x051A22,0x031115,0x051215
            };
            Color32 Decode(int rgb) => new Color32((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb, 255);
            Assert.That(CommanderTableSurface.MatchesStockBorder(0, i => Decode(stock[i])), Is.True);
            Assert.That(CommanderTableSurface.MatchesStockBorder(0, i => Decode(i < 7 ? 0x623811 : stock[i])), Is.False);
            Assert.That(CommanderTableSurface.HasBuiltInBackdropIdentity("Default", 2048, 1024, false), Is.True);
            Assert.That(CommanderTableSurface.HasBuiltInBackdropIdentity("Default", 1920, 1080, false), Is.True);
            Assert.That(CommanderTableSurface.HasBuiltInBackdropIdentity("Custom", 2048, 1024, false), Is.False);
            Assert.That(CommanderTableSurface.HasBuiltInBackdropIdentity("Default", 1280, 720, false), Is.False);
            Assert.That(CommanderTableSurface.HasBuiltInBackdropIdentity("Default", 2048, 1024, true), Is.False);
        }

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

        // ---- ECLIPSE: every player keeps a visible mat ----

        [Test]
        public void EclipseMatIsADarkSolidMatWithAnInsetLineAndASoftShadow()
        {
            const int n = CommanderTableSurface.EclipseMatSize;
            var px = CommanderTableSurface.PaintEclipseMat();
            Color middle = px[n / 2 * n + n / 2];
            Assert.That(middle.a, Is.GreaterThan(0.9f), "the middle is not a see-through zone");
            Assert.That(0.2126f * middle.r + 0.7152f * middle.g + 0.0722f * middle.b, Is.LessThan(0.2f), "dark against the pale stone");
            Assert.That(middle.g, Is.GreaterThan(middle.r), "jade, not navy");
            Assert.That(middle.g, Is.GreaterThan(middle.b));
            Assert.That(px[n / 2 * n + 6].a, Is.InRange(1, 120), "a short shadow just outside the nine-pixel inset");
            Assert.That(px[n / 2 * n + 2].a, Is.Zero, "no broad halo on the stone");
            Assert.That(px[0].a, Is.LessThan(30));
            // The inset line, brighter than the face beside it, along the middle of every side.
            Color line = px[n / 2 * n + 9 + 9], beside = px[n / 2 * n + 9 + 20];
            Assert.That(line.g, Is.GreaterThan(beside.g + 0.05f));
        }

        static readonly System.Reflection.BindingFlags Any = System.Reflection.BindingFlags.Instance |
            System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic;

        sealed class SeatProbe : System.IDisposable
        {
            public readonly UnityEngine.UI.Image Paint, Light;
            readonly object seat;
            readonly GameObject go;

            public SeatProbe(Sprite mat, int number)
            {
                go = new GameObject("seat probe", typeof(RectTransform));
                Paint = new GameObject("Mat", typeof(RectTransform)).AddComponent<UnityEngine.UI.Image>();
                Paint.transform.SetParent(go.transform, false);
                Paint.sprite = mat;
                Light = new GameObject("Light", typeof(RectTransform)).AddComponent<UnityEngine.UI.Image>();
                Light.transform.SetParent(Paint.transform, false);
                var type = typeof(CommanderTableSurface).GetNestedType("Seat", Any);
                seat = System.Activator.CreateInstance(type, Any, null, new object[] { Paint, Light, number }, null);
            }

            public void Call(string method, bool on) => seat.GetType().GetMethod(method, Any).Invoke(seat, new object[] { on });
            public static Sprite Eclipse => (Sprite)typeof(CommanderTableSurface).GetProperty("EclipseMat", Any).GetValue(null);
            public void Dispose() => Object.DestroyImmediate(go);
        }

        [Test]
        public void StockSeatShowsTheEclipseMatAndGetsItsOwnMatBack()
        {
            var stock = TableArt.Mat(5); // no picture for seat 5: our generated stock mat
            using (var seat = new SeatProbe(stock, 5))
            {
                seat.Call("UseEclipse", true);
                Assert.AreSame(SeatProbe.Eclipse, seat.Paint.sprite);
                Assert.IsFalse(seat.Light.enabled, "the old mat light over the Eclipse mat");
                seat.Call("ShowCuePerimeter", true); // a target or turn cue keeps the mat
                Assert.AreSame(SeatProbe.Eclipse, seat.Paint.sprite);
                seat.Call("UseEclipse", false);
                Assert.AreSame(stock, seat.Paint.sprite);
                Assert.IsTrue(seat.Light.enabled);
            }
        }

        [Test]
        public void SharedStoneFrameComesBackAfterEclipse()
        {
            var stock = TableArt.Mat(5);
            using (var seat = new SeatProbe(stock, 5))
            {
                seat.Call("UseSharedStone", true);
                var frame = seat.Paint.sprite;
                Assert.AreNotSame(stock, frame);
                seat.Call("UseEclipse", true);
                Assert.AreSame(SeatProbe.Eclipse, seat.Paint.sprite);
                seat.Call("UseEclipse", false);
                Assert.AreSame(frame, seat.Paint.sprite);
            }
        }

        [Test]
        public void CustomMatArtStaysVisibleUnderEclipse()
        {
            var texture = new Texture2D(64, 64);
            var custom = Sprite.Create(texture, new Rect(0, 0, 64, 64), Vector2.one * .5f);
            using (var seat = new SeatProbe(custom, 2))
            {
                seat.Call("UseSharedStone", true);
                seat.Call("UseEclipse", true);
                Assert.AreSame(custom, seat.Paint.sprite, "a player's own mat replaced");
                seat.Call("UseEclipse", false);
                Assert.AreSame(custom, seat.Paint.sprite);
            }
            Object.DestroyImmediate(texture);
        }
    }
}
