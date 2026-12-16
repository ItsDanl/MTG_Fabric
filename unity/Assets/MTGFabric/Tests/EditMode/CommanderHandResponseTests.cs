using MTGFabric.Protocol;
using MTGFabric.UI;
using NUnit.Framework;

namespace MTGFabric.Tests
{
    public class CommanderHandResponseTests
    {
        readonly PlayerState me = new PlayerState { id = 4 };
        readonly StateMessage state = new StateMessage { priorityPlayerId = 4, activePlayerId = 7 };
        readonly PromptMessage prompt = new PromptMessage { playerId = 4, message = "Priority: Respond" };
        readonly SelectionMessage selection = new SelectionMessage();

        [SetUp]
        public void Ready()
        {
            me.lost = false;
            me.hand.Clear();
            me.hand.Add(new CardState { id = 6 });
            me.hand.Add(new CardState { id = 9 });
            me.hand.Add(new CardState { id = 11, faceDown = true });
            state.priorityPlayerId = me.id;
            state.gameOver = false;
            state.yield = null;
            state.stack.Clear();
            state.stack.Add(new StackItemState { id = 18 });
            prompt.playerId = me.id;
            prompt.message = "Priority: Respond";
            prompt.payingMana = prompt.question = false;
            selection.max = 0;
            selection.selectableCardIds.Clear();
            selection.selectablePlayerIds.Clear();
            selection.selectableStackIds.Clear();
            selection.chosenIds.Clear();
            selection.chosenPlayerIds.Clear();
            selection.chosenStackIds.Clear();
            selection.actionableCardIds.Clear();
            selection.actionableCardIds.Add(9);
        }

        int? Cue(bool commanderFocus = true, bool canPass = true) =>
            CommanderHandResponse.EligibleCard(commanderFocus, canPass, state, me, prompt, selection);

        [Test]
        public void HighlightsTheExactHandIdOnAnotherPlayersTurnWithOurPriority()
        {
            selection.actionableCardIds.Add(17); // a different zone is not an eligible hand card
            Assert.AreEqual(9, Cue());
            selection.actionableCardIds.Add(6);
            Assert.IsNull(Cue(), "multiple legal hand options keep the legacy paint");
        }

        [Test]
        public void DoesNotInferAffordabilityOrShowHiddenOrAutotapIds()
        {
            selection.actionableCardIds.Clear();
            Assert.IsNull(Cue(), "nothing Forge confirmed");
            selection.actionableCardIds.Add(11);
            Assert.IsNull(Cue(), "face-down ID must not get a new cue");
            selection.actionableCardIds.Add(9);
            selection.actionableCardIds.Add(9);
            Assert.IsNull(Cue(), "duplicate means AutoTap, not Playable");
        }

        [TestCase(false, false, false, true)]
        [TestCase(true, false, false, false)]
        [TestCase(false, true, false, false)]
        [TestCase(false, false, true, false)]
        public void PreventsPaintOverPrintingPickerOrEitherHandHold(
            bool printingPicker, bool pointerHeld, bool playHeld, bool expected)
        {
            Assert.AreEqual(expected, CommanderHandResponse.CanShowEdge(
                true, printingPicker, pointerHeld, playHeld, 2f, 0f));
        }

        [Test]
        public void HidesOnDialogCloseAndResumesOnlyAfterTheExistingClickGuard()
        {
            const float closedAt = 3f, blockedUntil = 3.45f;
            Assert.IsFalse(CommanderHandResponse.CanShowEdge(false, false, false, false, 2.8f, 0f));
            Assert.IsFalse(CommanderHandResponse.CanShowEdge(true, false, false, false, closedAt, blockedUntil));
            Assert.IsFalse(CommanderHandResponse.CanShowEdge(true, false, false, false, 3.449f, blockedUntil));
            Assert.IsTrue(CommanderHandResponse.CanShowEdge(true, false, false, false, blockedUntil, blockedUntil));
            Assert.IsTrue(CommanderHandResponse.CanShowEdge(true, false, false, false, 4f, blockedUntil));
        }

        [TestCase("nonCommanderFocus")]
        [TestCase("noEnabledPassOrOpenRequest")]
        [TestCase("opponentPriority")]
        [TestCase("unknownPriority")]
        [TestCase("opponentPrompt")]
        [TestCase("emptyStack")]
        [TestCase("resolving")]
        [TestCase("yielding")]
        [TestCase("lost")]
        [TestCase("gameOver")]
        [TestCase("nonPriorityPrompt")]
        [TestCase("paying")]
        [TestCase("question")]
        [TestCase("targetingCard")]
        [TestCase("targetingPlayer")]
        [TestCase("targetingStack")]
        [TestCase("choosing")]
        [TestCase("chosenCard")]
        [TestCase("chosenPlayer")]
        [TestCase("chosenStack")]
        public void AvoidsFalseResponseCues(string context)
        {
            switch (context)
            {
                case "opponentPriority": state.priorityPlayerId = 7; break;
                case "unknownPriority": state.priorityPlayerId = -1; break;
                case "opponentPrompt": prompt.playerId = 7; break;
                case "emptyStack": state.stack.Clear(); break;
                case "resolving": state.stack[0].resolving = true; break;
                case "yielding": state.yield = "stack"; break;
                case "lost": me.lost = true; break;
                case "gameOver": state.gameOver = true; break;
                case "nonPriorityPrompt": prompt.message = "Choose a card"; break;
                case "paying": prompt.payingMana = true; break;
                case "question": prompt.question = true; break;
                case "targetingCard": selection.selectableCardIds.Add(9); break;
                case "targetingPlayer": selection.selectablePlayerIds.Add(7); break;
                case "targetingStack": selection.selectableStackIds.Add(18); break;
                case "choosing": selection.max = 1; break;
                case "chosenCard": selection.chosenIds.Add(9); break;
                case "chosenPlayer": selection.chosenPlayerIds.Add(7); break;
                case "chosenStack": selection.chosenStackIds.Add(18); break;
            }
            Assert.IsNull(Cue(context != "nonCommanderFocus", context != "noEnabledPassOrOpenRequest"));
        }
    }
}
