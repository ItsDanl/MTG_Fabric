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
