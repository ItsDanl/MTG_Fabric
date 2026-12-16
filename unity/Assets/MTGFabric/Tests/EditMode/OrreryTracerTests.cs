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
