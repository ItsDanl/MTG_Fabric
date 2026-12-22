using MTGFabric.UI;
using NUnit.Framework;

namespace MTGFabric.Tests
{
    public class BattleLineTests
    {
        static BattleLine.Place At(float x, bool holds = false) => new BattleLine.Place { Want = x, Half = 50, Holds = holds };

        [Test]
        public void ABlockerTakesItsPlaceAndTheOthersMakeRoom()
        {
            var line = BattleLine.Solve(new[] { At(-100), At(0), At(100), At(10, true) }, -500, 500);
            Assert.AreEqual(10, line[3], 3);
            Assert.GreaterOrEqual(line[2] - line[3], 99.9f);
            Assert.GreaterOrEqual(line[3] - line[1], 99.9f);
            Assert.GreaterOrEqual(line[1] - line[0], 99.9f);
        }

        [Test]
        public void NobodyMovesWithoutACollision() =>
            CollectionAssert.AreEqual(new[] { -200f, 0f, 200f }, BattleLine.Solve(new[] { At(-200), At(0), At(200) }, -500, 500));

        [Test]
        public void TheLineStaysOnTheMat()
        {
            var line = BattleLine.Solve(new[] { At(0), At(900, true) }, -200, 200);
            Assert.AreEqual(150, line[1], 0.01f);
            Assert.IsNull(BattleLine.Solve(new[] { At(0), At(1), At(2) }, -100, 100));
        }

        [Test]
        public void BystandersStepOutFromBetweenBlockers()
        {
            // Two blockers 150 apart: one bystander at most fits none (100 wide each), so all go outside.
            var line = BattleLine.Solve(new[] { At(0, true), At(40), At(80), At(150, true) }, -500, 500);
            Assert.AreEqual(0f, line[0], 2f);
            Assert.AreEqual(150f, line[3], 2f);
            Assert.IsTrue(line[1] < 0 || line[1] > 150);
            Assert.IsTrue(line[2] < 0 || line[2] > 150);
        }
    }
}
