using MTGFabric.UI;
using NUnit.Framework;

namespace MTGFabric.Tests
{
    /// <summary>Forge writes generic costs above 20 one digit per symbol ("{3}{0}{0}"); the table shows one number.</summary>
    public class ManaDigitsTests
    {
        [Test]
        public void DigitRun_IsOneNumber() =>
            Assert.AreEqual("Pay Mana Cost: {300}{G}{G}{G}", Icons.JoinDigits("Pay Mana Cost: {3}{0}{0}{G}{G}{G}"));

        [Test]
        public void SingleGeneric_Unchanged() =>
            Assert.AreEqual("{3}{U}", Icons.JoinDigits("{3}{U}"));

        [Test]
        public void BigGeneric_RendersAsNumber() =>
            Assert.AreEqual("<b>300</b>", Icons.Render("300"));
    }
}
