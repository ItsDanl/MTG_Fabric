using System.Reflection;
using MTGFabric.Game;
using MTGFabric.Protocol;
using MTGFabric.UI;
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
            Assert.AreEqual("Move to command zone", q.Yes);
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
            Assert.AreEqual("Move to command zone", q.Yes);
            Assert.AreEqual("Leave where it is", q.No);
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
            Assert.AreEqual("Top of library", q.Yes);
            Assert.AreEqual("Bottom of library", q.No);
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

        [TestCase("same", true)]
        [TestCase("new-request-same-id", false)]
        [TestCase("no-request", false)]
        [TestCase("reconnect-same-game", false)]
        [TestCase("same-hello-different-player", false)]
        [TestCase("same-hello-different-seat", false)]
        [TestCase("missing-seat-default-zero", false)]
        [TestCase("malformed-seat-zero", false)]
        [TestCase("malformed-seat-negative", false)]
        [TestCase("current-seat-zero", false)]
        [TestCase("no-opening-player", false)]
        [TestCase("no-current-player", false)]
        [TestCase("no-player-either-side", false)]
        [TestCase("invalid-player-either-side", false)]
        [TestCase("local-player-zero", true)]
        [TestCase("new-phase", false)]
        [TestCase("new-turn", false)]
        [TestCase("game-ended", false)]
        [TestCase("no-state", false)]
        public void ClippedChoiceDescriptionIsBoundToItsOwnLiveQuestion(string change, bool expected)
        {
            var built = new RequestMessage { requestId = 12, kind = "chooseAbility" };
            var current = built;
            int seat = 1;
            var opening = new HelloMessage { gameType = "Commander", gameId = "fixture", seat = seat };
            var live = opening;
            int? owner = 7, currentOwner = 7;
            var state = new StateMessage { turn = 5, phase = "MAIN1" };
            switch (change)
            {
                case "new-request-same-id": current = new RequestMessage { requestId = 12, kind = "chooseAbility" }; break;
                case "no-request": current = null; break;
                case "reconnect-same-game": live = new HelloMessage { gameType = "Commander", gameId = "fixture", seat = seat }; break;
                case "same-hello-different-player": currentOwner = 8; break;
                case "same-hello-different-seat": live.seat++; break;
                case "missing-seat-default-zero":
                    opening = live = new HelloMessage { gameType = "Commander", gameId = "fixture" };
                    seat = opening.seat;
                    break;
                case "malformed-seat-zero": seat = live.seat = 0; break;
                case "malformed-seat-negative": seat = live.seat = -1; break;
                case "current-seat-zero": live.seat = 0; break;
                case "no-opening-player": owner = null; break;
                case "no-current-player": currentOwner = null; break;
                case "no-player-either-side": owner = currentOwner = null; break;
                case "invalid-player-either-side": owner = currentOwner = -1; break;
                case "local-player-zero": owner = currentOwner = 0; break;
                case "new-phase": state.phase = "MAIN2"; break;
                case "new-turn": state.turn++; break;
                case "game-ended": state.gameOver = true; break;
                case "no-state": state = null; break;
            }
            var check = typeof(RequestDialog).GetMethod("SameChoiceDescription", BindingFlags.Static | BindingFlags.NonPublic);
            Assert.That(check.Invoke(null, new object[] { built, current, opening, live, seat, owner, currentOwner, 5, "MAIN1", state }),
                Is.EqualTo(expected));
        }

        [TestCase(true, true)]
        [TestCase(true, false)]
        [TestCase(false, true)]
        [TestCase(false, false)]
        public void OnlyCurrentClippedChoiceShowsItsExactDistinguishingText(bool clipped, bool current)
        {
            const string prefix = "Put a land from your hand onto the battlefield, then draw a card for each land you control. ";
            var check = typeof(Tooltip).GetMethod("ClippedText", BindingFlags.Static | BindingFlags.NonPublic);
            foreach (string text in new[] { prefix + "Pay {2}.", prefix + "Without paying its mana cost." })
                Assert.That(check.Invoke(null, new object[] { text, clipped, current }), Is.EqualTo(clipped && current ? text : null));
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
