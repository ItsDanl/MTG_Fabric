using MTGFabric.UI;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UI;

namespace MTGFabric.Tests
{
    public class OrreryTracerTests
    {
        static UIVertex At(VertexHelper mesh, int index)
        {
            var vertex = new UIVertex();
            mesh.PopulateUIVertex(ref vertex, index);
            return vertex;
        }

        [TestCase(1.5f, 0f, 0f)] // just starting to grow
        [TestCase(0f, -30f, -0.16f)]
        [TestCase(-72f, 0f, 0.16f)]
        [TestCase(540f, 320f, 0.16f)]
        [TestCase(-1500f, 680f, -0.16f)]
        public void FeatherAndCoreShareTheSameCentrelineAndOnePoint(float dx, float dy, float bend)
        {
            var from = new Vector2(18, 27);
            var d = new Vector2(dx, dy);
            var to = from + d;
            using (var core = new VertexHelper())
            using (var halo = new VertexHelper())
            {
                OrreryTracer.Append(core, from, to, bend, Color.red, false, true, 0.35f);
                OrreryTracer.Append(halo, from, to, bend, new Color(1, 0, 0, 0.22f), true, false, 0);
                int end = core.currentVertCount - 1;
                Assert.That(end, Is.InRange(6, 99));
                Assert.AreEqual(core.currentVertCount, halo.currentVertCount);
                Assert.AreEqual(core.currentIndexCount, halo.currentIndexCount);
                Assert.AreEqual((Vector3)from, At(core, 1).position);
                Assert.AreEqual((Vector3)to, At(core, end).position);
                Assert.AreEqual((Vector3)to, At(halo, end).position);
                Assert.AreEqual(0, At(halo, end - 1).color.a);
                Assert.AreEqual(0, At(halo, end - 2).color.a);
                Assert.That((At(core, end - 1).position - At(core, end - 2).position).magnitude, Is.LessThanOrEqualTo(40.01f));
                for (int i = 1; i < end - 2; i += 3)
                {
                    var mid = At(core, i);
                    Assert.AreEqual(At(halo, i).position, mid.position);
                    Assert.AreEqual(0, At(halo, i - 1).color.a);
                    Assert.AreEqual(0, At(halo, i + 1).color.a);
                    Assert.AreEqual(0, mid.color.g); // no ivory on the shaft
                    Assert.Greater(mid.color.a, 0);
                    // The last segment must not fold over as its cross-section turns toward the tip.
                    if (i > 1)
                        foreach (int edge in new[] { i - 1, i + 1 })
                        {
                            Vector2 advance = At(halo, edge).position - At(halo, edge - 3).position;
                            Vector2 centreAdvance = mid.position - At(halo, i - 3).position;
                            Assert.Greater(Vector2.Dot(advance, centreAdvance), 0);
                        }
                    Vector2 point = (Vector2)mid.position - from;
                    float t = Vector2.Dot(point, d) / d.sqrMagnitude;
                    Vector2 expected = d * t + new Vector2(-dy, dx) * (2 * bend * t * (1 - t));
                    Assert.That((point - expected).magnitude, Is.LessThan(0.002f));
                }
            }
        }

        [Test]
        public void CoincidentEndpointsProduceNoGeometry()
        {
            using (var mesh = new VertexHelper())
            {
                OrreryTracer.Append(mesh, Vector2.one, Vector2.one, 0.16f, Color.cyan, false, true, 0);
                Assert.AreEqual(0, mesh.currentVertCount);
                Assert.AreEqual(0, mesh.currentIndexCount);
            }
        }

        [Test]
        public void FlowOnlyModulatesOpacityAndKeepsDragTintAndEndpoint()
        {
            var tint = new Color(1, 0.85f, 0.3f, 0.95f);
            using (var a = new VertexHelper())
            using (var b = new VertexHelper())
            {
                OrreryTracer.Append(a, Vector2.zero, Vector2.right * 200, 0, tint, false, true, 0);
                OrreryTracer.Append(b, Vector2.zero, Vector2.right * 200, 0, tint, false, true, 0.25f);
                Assert.AreEqual(a.currentVertCount, b.currentVertCount);
                Assert.AreEqual((Vector3)(Vector2.right * 200), At(a, a.currentVertCount - 1).position);
                Assert.AreEqual(((Color32)tint).a, At(a, a.currentVertCount - 1).color.a);
                Assert.AreNotEqual(At(a, 1).color.a, At(b, 1).color.a);
                for (int i = 0; i < a.currentVertCount; i++)
                    Assert.AreEqual(At(a, i).position, At(b, i).position);
            }
        }
    }

    public class CommanderArrowRimTests
    {
        // The production portrait ring is 88 x 88 design units. Scale cases exercise the same
        // aspect in both axes as well as non-square transforms; landing is computed in local axes.
        [TestCase(0f, -300f, 0f)]
        [TestCase(-300f, 0f, 0f)]
        [TestCase(210f, -330f, -100f)]
        [TestCase(-700f, 400f, 100f)]
        [TestCase(1100f, 900f, 34f)]
        [TestCase(0f, -45f, 0f)]
        public void PortraitHeadsMeetTheNearRim(float x, float y, float spread)
        {
            var src = new Vector2(x, y);
            var side = new Vector2(-src.y, src.x).normalized;
            var hit = OrreryTracer.Landing(src, Vector2.one * 44f, side * spread, true);
            Assert.That(hit.magnitude, Is.InRange(42f, 44f));
            Assert.Greater(Vector2.Dot(hit, src), 0);
        }

        [TestCase(-400f, 30f, 0f)]
        [TestCase(400f, -20f, 0f)]
        [TestCase(0f, 500f, 0f)]
        [TestCase(0f, -500f, 0f)]
        [TestCase(500f, -400f, 20f)]
        public void CardHeadsMeetRectangleNotInscribedCircle(float x, float y, float spread)
        {
            var p = OrreryTracer.Landing(new Vector2(x, y), new Vector2(50f, 70f), new Vector2(spread, 0), false);
            Assert.That(Mathf.Max(Mathf.Abs(p.x)/50f, Mathf.Abs(p.y)/70f), Is.InRange(0.96f, 1f));
            Assert.Greater(Vector2.Dot(p, new Vector2(x,y)), 0f);
        }

        [TestCase(true)]
        [TestCase(false)]
        public void OverlapsAndPointerDoNotInventAnotherSide(bool portrait)
        {
            Assert.AreEqual(Vector2.zero, OrreryTracer.Landing(Vector2.zero, Vector2.one * 80f, Vector2.one, portrait));
            Assert.AreEqual(Vector2.zero, OrreryTracer.Landing(Vector2.one * 80, Vector2.zero, Vector2.one, portrait));
        }

        [Test]
        public void ManyAttackersStayOrderedAndDistinctOnOnePortraitRim()
        {
            float prev = -1000f;
            for (int i = 0; i < 12; i++)
            {
                var tip = OrreryTracer.Landing(new Vector2(0, -560), Vector2.one * 44f, new Vector2(-100f + 200f*i/11f, 0f), true);
                Assert.Greater(tip.x, prev);
                Assert.That(tip.y, Is.LessThan(-22f));
                prev = tip.x;
            }
        }

        [TestCase(1280, 220f, 140f)]
        [TestCase(1280, 1260f, -610f)]
        [TestCase(1920, 220f, -140f)]
        [TestCase(1920, -1260f, 610f)]
        public void ActualMeshIsFineButReadableOnShortAndCrossTablePaths(int width, float dx, float dy)
        {
            using (var mesh = new VertexHelper())
            {
                OrreryTracer.Append(mesh, Vector2.zero, new Vector2(dx,dy), -0.26f, new Color(.8f,.2f,.15f,1), false,true,.5f);
                int n = mesh.currentVertCount;
                var a = new UIVertex(); var b = new UIVertex();
                mesh.PopulateUIVertex(ref a, n-3); mesh.PopulateUIVertex(ref b, n-2);
                float scale = width/1920f;
                Assert.That((a.position - b.position).magnitude * scale, Is.InRange(11.5f,18f));
                mesh.PopulateUIVertex(ref a, 0); mesh.PopulateUIVertex(ref b, 2);
                Assert.That((a.position - b.position).magnitude * scale, Is.LessThan(0.85f)); // taper
                mesh.PopulateUIVertex(ref a, 9); mesh.PopulateUIVertex(ref b, 11);
                Assert.That((a.position - b.position).magnitude * scale, Is.InRange(2.9f,5.1f));
                Assert.GreaterOrEqual(a.color.a, 155); // visible near the beginning of a moving attack
            }
        }
    }

    public class CommanderArrowMinimumMarkTests
    {
        static UIVertex At(VertexHelper mesh, int index)
        {
            var v = new UIVertex();
            mesh.PopulateUIVertex(ref v, index);
            return v;
        }

        [TestCase(true, 43f, 0f)]
        [TestCase(true, 45f, 0f)]
        [TestCase(true, 43f, 65f)]
        [TestCase(true, 45f, 65f)]
        [TestCase(false, 43f, -65f)]
        [TestCase(false, 45f, -65f)]
        public void CloseOrSlightlyOverlappedAnchorsKeepTheirTrueNearRimAndReadableMesh(bool portrait, float distance, float fan)
        {
            var source = new Vector2(0f, -distance);
            var half = new Vector2(50, 44);
            var tip = OrreryTracer.Landing(source, half, new Vector2(fan,0), portrait, out var inner);
            var start = OrreryTracer.MarkerStart(source, tip, inner);
            Assert.That(tip.y, Is.LessThan(-36));
            Assert.That((start - tip).magnitude, Is.EqualTo(24).Within(.001f));
            Assert.Greater(Vector2.Dot(start - tip, tip - inner), 0);
            using (var mesh = new VertexHelper())
            {
                OrreryTracer.Append(mesh, start, tip, .22f, new Color(.8f, .2f, .15f, 1), false, true, .3f);
                float head720 = Vector3.Distance(At(mesh, mesh.currentVertCount-3).position, At(mesh, mesh.currentVertCount-2).position) * (2f/3f);
                float shaft720 = Vector3.Distance(At(mesh, 6).position, At(mesh, 8).position) * (2f/3f);
                Assert.That(head720, Is.InRange(4.7f, 6.5f));
                Assert.That(shaft720, Is.InRange(2f, 4f));
                Assert.AreEqual((Vector3)tip, At(mesh, mesh.currentVertCount - 1).position);
            }
        }

        [TestCase(true)]
        [TestCase(false)]
        public void CrossingTheRimIsContinuousIncludingWhenFanned(bool portrait)
        {
            var half = new Vector2(44f, 44f);
            var fan = new Vector2(78f, 0f);
            var a = OrreryTracer.Landing(new Vector2(0,43), half, fan, portrait, out var ia);
            var b = OrreryTracer.Landing(new Vector2(0,45), half, fan, portrait, out var ib);
            Assert.That((a-b).magnitude, Is.LessThan(2f));
            Assert.That((OrreryTracer.MarkerStart(new Vector2(0,43),a,ia) - OrreryTracer.MarkerStart(new Vector2(0,45),b,ib)).magnitude, Is.LessThan(3f));
        }

        [Test]
        public void BrokenTargetShaftHasRealGapsButExactSharedHead()
        {
            using (var solid = new VertexHelper())
            using (var dash = new VertexHelper())
            {
                var tip = Vector2.one * 500;
                OrreryTracer.Append(solid, Vector2.zero, tip, .16f, Color.red, false, false, 0);
                OrreryTracer.Append(dash, Vector2.zero, tip, .16f, Color.red, false, false, 0, true);
                float gap = Vector3.Distance(At(dash, 7).position, At(dash, 10).position);
                int continuousIndexCount = (dash.currentVertCount - 3) * 4;
                Assert.That(gap, Is.InRange(7f,17f));
                Assert.That(dash.currentIndexCount, Is.LessThan(continuousIndexCount));
                Assert.AreEqual(At(solid, solid.currentVertCount-1).position, At(dash, dash.currentVertCount-1).position);
            }
        }
    }

    public class OrreryTracerBindingTests
    {
        [Test]
        public void SwitchingPaintReusesExistingPassesWithoutRestartingCombat()
        {
            var root = Ui.Rect(null, "Test");
            try
            {
                var arrows = new Arrows(root);
                Assert.IsFalse(arrows.UseOrreryTracers);
                var from = Ui.Rect(root, "Attacker");
                var to = Ui.Rect(root, "Defender");
                to.anchoredPosition = Vector2.up * 300;
                arrows.Draw(from, to, Color.red, flow: true, delay: 0.3f, id: "atk1>p2");
                var pair = root.GetComponentsInChildren<ArrowGraphic>();
                Assert.AreEqual(2, pair.Length);
                float start = pair[1].Born;
                int dirty = 0;
                foreach (var pass in pair) pass.RegisterDirtyVerticesCallback(() => dirty++);
                arrows.UseOrreryTracers = true;
                Assert.AreEqual(2, dirty);
                arrows.UseOrreryTracers = true;
                Assert.AreEqual(2, dirty);
                arrows.UseOrreryTracers = false;
                Assert.AreEqual(4, dirty);
                CollectionAssert.AreEqual(pair, root.GetComponentsInChildren<ArrowGraphic>());
                Assert.IsFalse(pair[0].Flow);
                Assert.IsTrue(pair[1].Flow);
                foreach (var pass in pair)
                {
                    Assert.AreEqual(start, pass.Born);
                    Assert.IsFalse(pass.raycastTarget);
                }
            }
            finally { Object.DestroyImmediate(root.gameObject); }
        }
    }
}
