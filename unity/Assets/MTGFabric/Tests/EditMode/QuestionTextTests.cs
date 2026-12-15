using MTGFabric.Game;
using NUnit.Framework;

namespace MTGFabric.Tests
{
    /// <summary>
    /// Wording of Forge's yes/no questions (InputConfirm). Messages follow Forge's en-US.properties and
    /// PlayerControllerHuman at the pinned commit; the dredge one was seen in a real game (2026-12-12).
    /// </summary>
    public class QuestionTextTests
    {
        [Test]
        public void Dredge_IsDrawOrDredge()
        {
            var q = QuestionText.Describe("Apply replacement effect of Golgari Thug (57)?\r\nGolgari Thug (57) - Dredge 4");
            Assert.AreEqual("Draw or dredge?", q.Title);
            StringAssert.Contains("mill 4", q.Detail);
            StringAssert.Contains("Golgari Thug", q.Detail);
            Assert.AreEqual("Dredge Golgari Thug", q.Yes);
            Assert.AreEqual("Draw a card", q.No);
        }

        [Test]
        public void CommanderReplacement_NamesTheCommander()
        {
            var q = QuestionText.Describe("Apply replacement effect of Atraxa (12) to Atraxa (12)?\r\nIf a commander would be put into its owner's graveyard or exile from anywhere, that player may put it into the command zone instead.");
            Assert.AreEqual("Send Atraxa to the command zone?", q.Title);
            Assert.AreEqual("Command zone", q.Yes);
            Assert.IsEmpty(q.Detail);
            Assert.AreEqual("Send Helga, Skittish Seer to the command zone?",
                QuestionText.Describe("Helga, Skittish Seer: If a commander is in a graveyard or in exile ...").Title);
        }

        [Test]
        public void CommanderAlreadyMoved_IsShort()
        {
            var q = QuestionText.Describe("Helga, Skittish Seer: If a commander is in a graveyard or in exile and that card was put into that zone since the last time state-based actions were checked, its owner may put it into the command zone.");
            Assert.AreEqual("Send Helga, Skittish Seer to the command zone?", q.Title);
            Assert.AreEqual("", q.Detail);
            Assert.AreEqual("Command zone", q.Yes);
            Assert.AreEqual("Leave it", q.No);
        }

        [Test]
        public void OtherReplacement_UsesTheEffectText()
        {
            var q = QuestionText.Describe("Apply replacement effect of Mox Diamond?\r\nMox Diamond - If Mox Diamond would enter, you may discard a land card instead.");
            Assert.AreEqual("Use Mox Diamond's effect?", q.Title);
            Assert.AreEqual("If Mox Diamond would enter, you may discard a land card instead.", q.Detail);
            Assert.AreEqual("Use it", q.Yes);
        }

        [Test]
        public void MayTrigger_ShowsWhatItDoes()
        {
            var q = QuestionText.Describe("Use triggered ability of Solemn Simulacrum (551)?\n(When Solemn Simulacrum dies, you may draw a card.)");
            Assert.AreEqual("Use Solemn Simulacrum's ability?", q.Title);
            Assert.AreEqual("When Solemn Simulacrum dies, you may draw a card.", q.Detail);
            Assert.AreEqual("Use it", q.Yes);
            Assert.AreEqual("Skip it", q.No);
        }

        [Test]
        public void MayTrigger_KeepsTriggeredByLine()
        {
            var q = QuestionText.Describe("Use triggered ability of Soul Warden?\n(Whenever another creature enters, you gain 1 life.)\nTriggered by: Llanowar Elves (9)");
            StringAssert.Contains("Triggered by: Llanowar Elves", q.Detail);
            StringAssert.StartsWith("Whenever another creature enters", q.Detail);
        }

        [Test]
        public void Miracle_And_Madness_GetKeywordWording()
        {
            var miracle = QuestionText.Describe("Use triggered ability of Terminus?\n(Miracle {W} (You may cast this card for its miracle cost when you draw it if it's the first card you drew this turn.))");
            Assert.AreEqual("Use Terminus's miracle?", miracle.Title);
            Assert.AreEqual("Reveal and cast", miracle.Yes);
            var madness = QuestionText.Describe("Use triggered ability of Fiery Temper?\n(When this card is exiled this way, you may cast it by paying its madness cost.)");
            Assert.AreEqual("Cast Fiery Temper with madness?", madness.Title);
            Assert.AreEqual("Put in graveyard", madness.No);
        }

        [Test]
        public void FreeCast_AndPlay()
        {
            var cascade = QuestionText.Describe("Do you want to cast Bloodbraid Elf without paying its mana cost?");
            Assert.AreEqual("Cast Bloodbraid Elf for free?", cascade.Title);
            Assert.AreEqual("Cast it", cascade.Yes);
            var play = QuestionText.Describe("Do you want to play Forest?");
            Assert.AreEqual("Play Forest?", play.Title);
            Assert.AreEqual("Don't play it", play.No);
        }

        [Test]
        public void Payments()
        {
            var life = QuestionText.Describe("Do you want to pay 2 life?");
            Assert.AreEqual("Pay 2 life?", life.Title);
            Assert.AreEqual("Pay 2 life", life.Yes);
            Assert.AreEqual("Don't pay", life.No);
            var echo = QuestionText.Describe("Do you want to pay Echo {2}{R}?");
            Assert.AreEqual("Pay echo {2}{R}?", echo.Title);
            StringAssert.Contains("sacrifice", echo.Detail);
        }

        [Test]
        public void ForgeNamedButtons_AreKept()
        {
            var q = QuestionText.Describe("Put Brainstorm (4) on the top or bottom of your library?", "Top", "Bottom");
            Assert.AreEqual("Top or bottom?", q.Title);
            Assert.AreEqual("Top", q.Yes);
            Assert.AreEqual("Bottom", q.No);
            var discover = QuestionText.Describe("Do you want to cast Opt without paying its mana cost or put it into your hand?", "Cast", "Put into hand");
            Assert.AreEqual("Cast", discover.Yes);
            Assert.AreEqual("Put into hand", discover.No);
        }

        [Test]
        public void OtherDoYouWant_BecomesAShortQuestion()
        {
            var q = QuestionText.Describe("Do you want to sacrifice Ball Lightning (3)?");
            Assert.AreEqual("Sacrifice Ball Lightning?", q.Title);
            Assert.AreEqual("Yes", q.Yes);
        }

        [Test]
        public void Unknown_IsCleanedNotLost()
        {
            var q = QuestionText.Describe("Some new Forge question about Card (7)?\r\nwith a second line [debug: x]");
            Assert.AreEqual("Some new Forge question about Card?", q.Title);
            Assert.AreEqual("with a second line", q.Detail);
        }
    }
}
