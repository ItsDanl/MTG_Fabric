package mtgbridge;

import forge.ai.LobbyPlayerAi;
import forge.deck.Deck;
import forge.game.Game;
import forge.game.GameRules;
import forge.game.GameType;
import forge.game.Match;
import forge.game.phase.PhaseType;
import forge.game.player.Player;
import forge.game.player.RegisteredPlayer;
import java.util.ArrayList;

/** Run with bridge/target/mtg-bridge.jar on the classpath. No match or AI loop. */
public final class RoundClockTest {
    private final Game game;
    private Player regular;
    private int turn;

    private RoundClockTest() {
        var seats = new ArrayList<RegisteredPlayer>();
        for (String name : new String[]{"A", "B", "C", "D"}) {
            var seat = new RegisteredPlayer(new Deck(name));
            seat.setPlayer(new LobbyPlayerAi(name, null));
            seats.add(seat);
        }
        game = new Match(new GameRules(GameType.Constructed), seats, "Rounds").createGame();
        game.setNoGUIUser();
    }

    private void next(int expected) {
        show(regular == null ? game.getPlayers().get(0) : game.getNextPlayerAfter(regular), false, expected);
    }

    private void skipOne(int expected) {
        // BeginTurn replacement bypasses a seat without emitting a new turn number.
        show(game.getNextPlayerAfter(game.getNextPlayerAfter(regular)), false, expected);
    }

    private void show(Player player, boolean extra, int expected) {
        if (!extra) regular = player;
        player.setExtraTurn(extra);
        game.getPhaseHandler().devModeSet(PhaseType.MAIN1, player, false, ++turn);
        game.updateTurnForView();
        for (int i = 0; i < 2; i++) {
            var state = StateJson.snapshot(game.getView());
            int actual = state.get("round").getAsInt();
            if (actual != expected || state.get("turn").getAsInt() != turn
                    || state.get("activePlayerId").getAsInt() != player.getId())
                throw new AssertionError(player + " turn " + turn + ": expected round " + expected + ", got " + actual);
        }
    }

    public static void main(String[] args) {
        HeadlessMatch.startEngine("build/forge-gui/res/");
        var normal = new RoundClockTest();
        for (int round : new int[]{1,1,1,1,2,2,2,2,3}) normal.next(round);

        var lost = new RoundClockTest();
        lost.next(1);
        lost.game.onPlayerLost(lost.regular);
        for (int round : new int[]{1,1,1,2,2,2,3}) lost.next(round);

        var extra = new RoundClockTest();
        for (int i = 0; i < 4; i++) extra.next(1);
        extra.show(extra.regular, true, 1);
        extra.show(extra.game.getPlayers().get(1), true, 1);
        extra.next(2);

        var skipped = new RoundClockTest();
        skipped.next(1);
        skipped.skipOne(1); // C
        skipped.next(1);
        skipped.skipOne(2); // B, skipping the opening seat A
        for (int round : new int[]{2,2,3}) skipped.next(round);

        var reverse = new RoundClockTest();
        reverse.next(1);
        reverse.next(1);
        reverse.game.reverseTurnOrder();
        // A B | A D C finish the first rotation. B starts the next.
        for (int round : new int[]{1,1,1,2,2,2,2,3}) reverse.next(round);

        var combined = new RoundClockTest();
        for (int i = 0; i < 3; i++) combined.next(1);
        combined.game.onPlayerLost(combined.game.getNextPlayerAfter(combined.regular));
        combined.game.reverseTurnOrder();
        for (int round : new int[]{2,2,2,3}) combined.next(round);
        System.out.println("PASS normal, eliminated, extra, skipped, reversed and repeated snapshots");
    }
}
