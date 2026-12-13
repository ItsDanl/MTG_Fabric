using MTGFabric.Game;
using NUnit.Framework;

namespace MTGFabric.Tests
{
    /// <summary>The prompt banner: a short context over one instruction; the full text only in the tooltip.</summary>
    public class PromptTextTests
    {
        [Test]
        public void Sakashima_ContextAndInstruction()
        {
            var p = PromptText.Split("Sakashima the Impostor\n- You may have Sakashima the Impostor enter as a copy of a creature you control, except its name is Sakashima the Impostor.\nChoose a card");
            Assert.AreEqual("Sakashima the Impostor", p.Context);
            Assert.AreEqual("Choose a card", p.Instruction);
            StringAssert.Contains("enter as a copy", p.Details);
        }

        [Test]
        public void CardDashRules_ThenInstruction()
        {
            var p = PromptText.Split("Lightning Bolt - Lightning Bolt deals 3 damage to any target.\r\n\r\nSelect targets for Lightning Bolt");
            Assert.AreEqual("Lightning Bolt", p.Context);
            Assert.AreEqual("Select targets for Lightning Bolt", p.Instruction);
        }

        [Test]
        public void ShortSingleLine_Unchanged()
        {
            var p = PromptText.Split("Pay {2}{G}");
            Assert.AreEqual("", p.Context);
            Assert.AreEqual("Pay {2}{G}", p.Instruction);
            Assert.AreEqual("", p.Details);
        }

        [Test]
        public void LongInstruction_IsShortenedWithDetails()
        {
            string longText = "Choose " + new string('x', 20) + " " + string.Join(" ", System.Linq.Enumerable.Repeat("word", 30));
            var p = PromptText.Split(longText);
            Assert.LessOrEqual(p.Instruction.Length, PromptText.MaxInstruction);
            StringAssert.EndsWith("…", p.Instruction);
            Assert.AreEqual(longText, p.Details);
        }
    }
}
