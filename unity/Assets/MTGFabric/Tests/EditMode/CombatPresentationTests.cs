using System.Linq;
using MTGFabric.Protocol;
using MTGFabric.UI;
using NUnit.Framework;
using UnityEngine;

namespace MTGFabric.Tests
{
    public class CombatPresentationTests
    {
        [Test]
        public void StrikeIdentitySurvivesSnapshotAndCasualtyButAllowsAnotherCombat()
        {
            var strikes = new CombatStrikes();
            var a = new CombatEntry { attackerId = 1 };
            var b = new CombatEntry { attackerId = 2 };
            var fighter = new CardState();
            Assert.IsFalse(strikes.Start(a, true, _ => fighter));
            Assert.IsTrue(strikes.Start(a, false, _ => fighter));
            Assert.IsTrue(strikes.Start(b, false, _ => fighter));
            Assert.IsFalse(strikes.Start(new CombatEntry { attackerId = 2 }, false, _ => fighter));
            strikes.Clear();
            Assert.IsTrue(strikes.Start(b, false, _ => fighter));
        }

        [TestCase("First Strike", false)]
        [TestCase("Double Strike", true)]
        public void DistinctDamageStepsRemainDistinct(string keyword, bool again)
        {
            var strikes = new CombatStrikes();
            var attack = new CombatEntry { attackerId = 3 };
            var fighter = new CardState { keywords = new System.Collections.Generic.List<string> { keyword } };
            Assert.IsTrue(strikes.Start(attack, true, _ => fighter));
            Assert.IsFalse(strikes.Start(attack, true, _ => fighter));
            Assert.AreEqual(again, strikes.Start(attack, false, _ => fighter));
            Assert.IsFalse(strikes.Start(attack, false, _ => fighter));
        }

        [Test]
        public void QuietRerouteChangesTheEndpointWithoutReplayingEntry()
        {
            var root = Ui.Rect(null, "Arrow reroute fixture");
            try
            {
                var arrows = new Arrows(root);
                var stack = Ui.Rect(root, "Stack source");
                var card = Endpoint("Visible card", 400);
                var nextPage = Endpoint("Next page", 550);
                var other = Endpoint("Another target", 700);

                float start = Anim.Now;
                arrows.Draw(stack, card, Color.blue, delay: 10f);
                var original = VisibleRibbons();
                Assert.That(original.Length, Is.EqualTo(2));
                Assert.That(original[0].Born, Is.GreaterThanOrEqualTo(start + 9f));
                float birth = original[0].Born;

                arrows.Clear();
                arrows.Draw(stack, card, Color.blue, animateEntry: false);
                CollectionAssert.AreEqual(original, VisibleRibbons(), "an ongoing cue is not interrupted");
                Assert.That(original.All(arrow => arrow.Born == birth));

                arrows.Clear();
                arrows.Draw(stack, nextPage, Color.blue, delay: 10f, animateEntry: false);
                var rerouted = VisibleRibbons();
                Assert.That(rerouted.Length, Is.EqualTo(2));
                Assert.That(rerouted.All(arrow => arrow.Born == -1f), "the new UI endpoint shows immediately");
                Assert.That(original.All(arrow => !arrow.enabled), "the old endpoint is no longer shown");

                arrows.Clear();
                start = Anim.Now;
                arrows.Draw(stack, other, Color.blue, delay: 10f);
                var fresh = VisibleRibbons();
                Assert.That(fresh.Length, Is.EqualTo(2));
                Assert.That(fresh.All(arrow => arrow.Born >= start + 9f), "normal draws still animate");

                RectTransform Endpoint(string name, int x)
                {
                    var t = Ui.Rect(root, name);
                    t.anchoredPosition = new Vector2(x, 0);
                    return t;
                }

                ArrowGraphic[] VisibleRibbons() => root.GetComponentsInChildren<ArrowGraphic>()
                    .Where(arrow => arrow.enabled).ToArray();
            }
            finally { Object.DestroyImmediate(root.gameObject); }
        }

        [Test]
        public void RepeatedBlockArrowKeepsBothRibbons()
        {
            var root = Ui.Rect(null, "Test");
            try
            {
                var arrows = new Arrows(root);
                var source = Ui.Rect(root, "Blocker");
                var target = Ui.Rect(root, "Attacker");
                target.anchoredPosition = Vector2.up * 300;
                arrows.Draw(source, target, Color.blue, flow: true, id: "blk1>2");
                var before = root.GetComponentsInChildren<ArrowGraphic>();
                Assert.AreEqual(2, before.Length);
                arrows.Clear();
                arrows.Draw(source, target, Color.blue, flow: true, id: "blk1>2");
                CollectionAssert.AreEqual(before, root.GetComponentsInChildren<ArrowGraphic>());
            }
            finally { Object.DestroyImmediate(root.gameObject); }
        }
    }
}
