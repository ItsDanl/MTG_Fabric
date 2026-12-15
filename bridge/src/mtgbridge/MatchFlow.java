package mtgbridge;

import com.google.gson.JsonObject;
import forge.game.Game;
import forge.game.ability.AbilityKey;
import forge.game.player.Player;
import forge.game.spellability.SpellAbility;
import forge.game.spellability.StackItemView;
import java.util.HashSet;
import java.util.WeakHashMap;

/** Presentation only. A rotation covers each remaining seat once, including skipped turns. */
public final class MatchFlow {
    private static final WeakHashMap<Game, RoundClock> clocks = new WeakHashMap<>();

    static class RoundClock {
        // Keep IDs only so the clock cannot retain its weak Game key through a Player.
        final HashSet<Integer> remaining = new HashSet<>();
        int turn, round, previous = -1;

        int observe(Game game, int number, Player active) {
            if (number <= 0) return 0;
            if (number <= turn) return Math.max(round, 1);
            turn = number;
            if (active.isExtraTurn()) return Math.max(round, 1);

            for (Player lost : game.getLostPlayers()) remaining.remove(lost.getId());
            // Forge omits skipped turns. Walk the gap in Forge order, even if the
            // previous player lost. Revisiting a seat after a reversal costs nothing.
            Player cursor = game.getPlayer(previous);
            for (int i = 0; cursor != null && i < game.getPlayers().size(); i++) {
                cursor = game.getNextPlayerAfter(cursor);
                if (cursor == null || cursor.equals(active)) break;
                visit(game, cursor);
            }
            visit(game, active);
            previous = active.getId();
            return round;
        }

        private void visit(Game game, Player seat) {
            if (remaining.isEmpty()) {
                round++;
                for (Player player : game.getPlayers()) remaining.add(player.getId());
            }
            remaining.remove(seat.getId());
        }
    }

    static synchronized int round(Game game, int turn, int id) {
        if (game == null || id < 0) return 0;
        Player active = game.getPlayer(id);
        if (active == null) return 0;
        return clocks.computeIfAbsent(game, ignored -> new RoundClock())
                .observe(game, turn, active);
    }

    static void describe(Game game, StackItemView view, JsonObject out) {
        if (game == null) return;
        // The UI view is a snapshot. A matching live instance may already have left.
        for (var si : game.getStack()) {
            if (si.getId() != view.getId()) continue;
            SpellAbility sa = si.getSpellAbility();
            if (sa.isCopied()) out.addProperty("copy", true);
            if (game.getStack().getResolvingAbility() == sa) out.addProperty("resolving", true);
            if (sa.isTrigger()) {
                out.addProperty("triggerMode", sa.getTrigger().getMode().toString());
                for (AbilityKey key : new AbilityKey[]{AbilityKey.SourceSA, AbilityKey.SpellAbility, AbilityKey.Cause}) {
                    if (!(sa.getTriggeringObject(key) instanceof SpellAbility cause)) continue;
                    var parent = game.getStack().getInstanceMatchingSpellAbilityID(cause);
                    if (parent != null && parent.getId() != si.getId()) out.addProperty("causeId", parent.getId());
                    break;
                }
            }
            return;
        }
    }
}
