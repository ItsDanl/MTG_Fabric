using System;
using MTGFabric.Protocol;

namespace MTGFabric.UI
{
    /// <summary>Chooses an optional paint cue from Forge's existing hand highlights, never card rules.</summary>
    public static class CommanderHandResponse
    {
        /// <summary>Paint only: the cue is not available behind a dialog, held card, or the table's click guard.</summary>
        public static bool CanShowEdge(bool available, bool printingPickerOpen, bool pointerHeld, bool playHeld,
            float now, float clicksBlockedUntil) =>
            available && !printingPickerOpen && !pointerHeld && !playHeld && now >= clicksBlockedUntil;

        public static int? EligibleCard(bool commanderFocus, bool canPass, StateMessage state,
            PlayerState me, PromptMessage prompt, SelectionMessage selection)
        {
            if (!commanderFocus || !canPass || state == null || state.gameOver || me == null || me.lost
                || state.priorityPlayerId != me.id || state.yield != null || state.stack.Count == 0 || state.stack[0]?.resolving != false
                || prompt?.message?.StartsWith("Priority:", StringComparison.Ordinal) != true
                || (prompt.playerId >= 0 && prompt.playerId != me.id) || prompt.payingMana || prompt.question
                || selection == null || selection.max > 0 || selection.selectableCardIds.Count != 0
                || selection.selectablePlayerIds.Count != 0 || selection.selectableStackIds.Count != 0
                || selection.chosenIds.Count != 0 || selection.chosenPlayerIds.Count != 0 || selection.chosenStackIds.Count != 0)
                return null;

            int? result = null;
            foreach (var card in me.hand)
            {
                if (card.faceDown) continue;
                int first = selection.actionableCardIds.IndexOf(card.id);
                // GameSession.HighlightFor treats duplicates as AutoTap, not Playable.
                if (first < 0 || first != selection.actionableCardIds.LastIndexOf(card.id)) continue;
                if (result.HasValue) return null;
                result = card.id;
            }
            return result;
        }
    }
}
