using MTGFabric.Game;
using NUnit.Framework;

namespace MTGFabric.Tests
{
    /// <summary>The prompt banner: the instruction is the prompt; the card's name is its source, shown above it.</summary>
    public class PromptTextTests
    {
        [Test]
        public void LoneDashAndOptionalPlural_LeaveOnlyTheInstruction()
        {
            var b = PromptText.Banner("Plaguecrafter\n-\nSelect 1 creature or planeswalker(s) to sacrifice.", null);
            Assert.AreEqual("Select 1 creature or planeswalker to sacrifice.", b.Text);
            Assert.AreEqual("Plaguecrafter", b.Source);
            Assert.AreEqual("Select 2 lands", PromptText.Banner("Select 2 land(s)", null).Text);
        }

        [Test]
        public void TargetsSoFar_AreNotRepeatedInTheInstruction()
        {
            const string Ask = "Select any target to distribute damage to";
            Assert.AreEqual(Ask, PromptText.Banner(Ask + "\n(2 more can be targeted)", null).Text);
            Assert.AreEqual(Ask, PromptText.Banner(Ask + "\nTargeted:\nGrizzly Bears (329)\n(1 more can be targeted)", null).Text);
        }

        [Test]
        public void Sakashima_SplitSourceLine_BecomesChooseACardToCopy()
        {
            var b = PromptText.Banner("Sakashima the Impostor\n- You may have Sakashima the Impostor enter as a copy of a creature you control, except its name is Sakashima the Impostor.\nChoose a card", null);
            Assert.AreEqual("<b>Choose a card to copy</b>  ·  Sakashima the Impostor", b.Text);
        }

        [Test]
        public void CardDashRules_ThenInstruction_KeepsTheInstructionAndNamesTheSource()
        {
            var b = PromptText.Banner("Lightning Bolt - Lightning Bolt deals 3 damage to any target.\r\n\r\nSelect targets for Lightning Bolt", null);
            Assert.AreEqual("Select targets for Lightning Bolt", b.Text);
            Assert.AreEqual("Lightning Bolt", b.Source);
        }

        [Test]
        public void CardIdInPrefix_IsDroppedFromTheSourceAndText()
        {
            var b = PromptText.Banner("Llanowar Elves (12) - Add {G}.\n\nChoose a mana ability (12)", null);
            Assert.AreEqual("Choose a mana ability", b.Text);
            Assert.AreEqual("Llanowar Elves", b.Source);
        }

        [Test]
        public void KnownSource_WinsOverThePrefix()
        {
            var b = PromptText.Banner("Lightning Bolt - deals 3 damage.\n\nSelect targets", "Fork");
            Assert.AreEqual("Fork", b.Source);
        }

        [Test]
        public void PayingWithChosenTargets_NamesWhatYouPayFor()
        {
            var b = PromptText.Banner("Swords to Plowshares (305) - Exile Serra Angel (338). Test opponent gains life equal to its power.\n\nPay Mana Cost: {W}", null);
            Assert.AreEqual("<b>Pay {W}</b>  ·  Exile Serra Angel", b.Text);
            Assert.AreEqual("Swords to Plowshares", b.Source);
        }

        [Test]
        public void PayingWithoutTargets_IsJustTheCost()
        {
            var b = PromptText.Banner("Mightform Harmonizer - Creature 4 / 4 (Warped)\n\nPay Mana Cost: {2}{G}", null);
            Assert.AreEqual("<b>Pay {2}{G}</b>", b.Text);
            b = PromptText.Banner("Lightning Greaves\nPay Mana Cost: {2}", null);
            Assert.AreEqual("<b>Pay {2}</b>", b.Text);
            Assert.AreEqual("Lightning Greaves", b.Source);
        }

        [Test]
        public void ShortSingleLine_Unchanged()
        {
            var b = PromptText.Banner("Pay {2}{G}", null);
            Assert.AreEqual("Pay {2}{G}", b.Text);
            Assert.IsNull(b.Source);
        }
    }
}
