using System.Collections.Generic;
using MTGFabric.Game;
using NUnit.Framework;

namespace MTGFabric.Tests
{
    /// <summary>Floating mana is spent for you only when that takes no choice away.</summary>
    public class FloatingManaTests
    {
        static Dictionary<string, int> Pool(params (string k, int n)[] mana)
        {
            var d = new Dictionary<string, int>();
            foreach (var (k, n) in mana) d[k] = n;
            return d;
        }

        [Test]
        public void ColourTheCostNames_IsSpent() =>
            Assert.AreEqual("G", FloatingMana.Pick("Pay Mana Cost: {1}{G}", Pool(("C", 1), ("G", 1))));

        [Test]
        public void GenericWithOneKind_IsSpent() =>
            Assert.AreEqual("C", FloatingMana.Pick("Pay Mana Cost: {1}", Pool(("C", 1))));

        [Test]
        public void GenericWithSeveralKinds_IsThePlayersChoice() =>
            Assert.IsNull(FloatingMana.Pick("Pay Mana Cost: {1}", Pool(("R", 1), ("G", 1))));

        [Test]
        public void GenericWithColourlessAndGreen_IsThePlayersChoice() =>
            Assert.IsNull(FloatingMana.Pick("Pay Mana Cost: {1}", Pool(("C", 1), ("G", 1))));

        [Test]
        public void ColourNotInTheCost_IsNotSpentOnIt() =>
            Assert.IsNull(FloatingMana.Pick("Pay Mana Cost: {U}", Pool(("G", 1))));

        [Test]
        public void HybridPaidByOneKind_IsSpent() =>
            Assert.AreEqual("G", FloatingMana.Pick("Pay Mana Cost: {R/G}", Pool(("G", 1), ("U", 1))));

        [Test]
        public void HybridPaidByTwoKinds_IsThePlayersChoice() =>
            Assert.IsNull(FloatingMana.Pick("Pay Mana Cost: {R/G}", Pool(("G", 1), ("R", 1))));

        [Test]
        public void Phyrexian_IsThePlayersChoice() =>
            Assert.IsNull(FloatingMana.Pick("Pay Mana Cost: {G/P}", Pool(("G", 1), ("R", 1))));

        [Test]
        public void EmptyPoolOrNoCost_SpendsNothing()
        {
            Assert.IsNull(FloatingMana.Pick("Pay Mana Cost: {1}", Pool()));
            Assert.IsNull(FloatingMana.Pick("Pay Mana Cost: {1}", Pool(("G", 0))));
            Assert.IsNull(FloatingMana.Pick("", Pool(("G", 1))));
        }
    }
}
