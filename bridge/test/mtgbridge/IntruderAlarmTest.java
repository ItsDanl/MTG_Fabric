package mtgbridge;

import forge.ai.LobbyPlayerAi;
import forge.deck.Deck;
import forge.game.Game;
import forge.game.GameRules;
import forge.game.GameStage;
import forge.game.GameType;
import forge.game.Match;
import forge.game.ability.AbilityKey;
import forge.game.card.Card;
import forge.game.phase.PhaseType;
import forge.game.player.Player;
import forge.game.player.RegisteredPlayer;
import forge.game.zone.ZoneType;
import java.util.ArrayList;

/**
 * Run from the repo root after building the bridge and Forge runtime (PowerShell):
 * javac --release 17 -cp bridge/target/mtg-bridge.jar -d build/alarms bridge/test/mtgbridge/IntruderAlarmTest.java
 * java -cp "build/alarms;bridge/target/mtg-bridge.jar" mtgbridge.IntruderAlarmTest
 */
public final class IntruderAlarmTest {
    private static Card put(Player player, ZoneType zone, String name) {
        Card card = Card.fromPaperCard(HeadlessMatch.findCard(name), player);
        player.getZone(zone).add(card);
        return card;
    }

    private static void expect(boolean condition, String message) {
        if (!condition) throw new AssertionError(message);
    }

    private static void untapStep(Player player, int turn) {
        Game game = player.getGame();
        game.getPhaseHandler().devModeSet(PhaseType.UNTAP, player, false, turn);
        game.getUntap().executeAt();
    }

    private static void enter(Player player, String name) {
        Game game = player.getGame();
        Card card = put(player, ZoneType.Hand, name);
        game.copyLastState();
        Card entered = game.getAction().moveToPlay(card, null, AbilityKey.newMap());
        expect(entered != null && entered.isInPlay(), name + " did not enter the battlefield");
        game.getAction().checkStateEffects(false);
        game.getStack().addAllTriggeredAbilitiesToStack();
    }

    private static void expectTrigger(Card alarm) {
        var stack = alarm.getGame().getStack();
        expect(stack.size() == 1, "Expected one Alarm trigger, found " + stack.size() + " stack objects");
        var trigger = stack.peekAbility();
        expect(trigger.isTrigger() && trigger.getHostCard().getId() == alarm.getId(), "Wrong trigger source");
        expect(trigger.getActivatingPlayer() == alarm.getController(), "Wrong trigger controller");
    }

    public static void main(String[] args) {
        HeadlessMatch.startEngine(args.length == 0 ? "build/forge-gui/res/" : args[0]);
        var seats = new ArrayList<RegisteredPlayer>();
        for (String name : new String[]{"A", "B"}) {
            var seat = new RegisteredPlayer(new Deck(name));
            seat.setPlayer(new LobbyPlayerAi(name, null));
            seats.add(seat);
        }
        Game game = new Match(new GameRules(GameType.Constructed), seats, "Untap").createGame();
        game.setNoGUIUser();
        game.setAge(GameStage.Play);
        Player a = game.getPlayers().get(0);
        Player b = game.getPlayers().get(1);
        a.setStartingLife(20);
        b.setStartingLife(20);
        Card elves = put(a, ZoneType.Battlefield, "Llanowar Elves");
        Card lions = put(b, ZoneType.Battlefield, "Savannah Lions");
        Card forest = put(a, ZoneType.Battlefield, "Forest");
        Card plains = put(b, ZoneType.Battlefield, "Plains");
        Card alarm = put(a, ZoneType.Battlefield, "Intruder Alarm");
        elves.setTapped(true);
        lions.setTapped(true);
        forest.setTapped(true);
        plains.setTapped(true);

        untapStep(a, 4);
        expect(!forest.isTapped() && plains.isTapped(), "Only A's land should untap on A's turn");
        expect(elves.isTapped() && lions.isTapped(), "No creature should untap on A's turn");
        untapStep(b, 5);
        expect(!plains.isTapped(), "B's land should untap on B's turn");
        expect(elves.isTapped() && lions.isTapped(), "No creature should untap on B's turn");

        game.getPhaseHandler().devModeSet(PhaseType.MAIN1, b, false, 5);
        // The fixture was placed directly in its zones, not played as spells.
        game.getTriggerHandler().resetActiveTriggers();
        plains.setTapped(true);
        enter(b, "Island");
        expect(game.getStack().isEmpty(), "A noncreature entering should not trigger the Alarm");
        enter(b, "Grizzly Bears");
        expectTrigger(alarm);
        expect(elves.isTapped() && lions.isTapped(), "Creatures untapped before the trigger resolved");
        game.getStack().resolveStack();
        expect(game.getStack().isEmpty(), "Unexpected stack entry after resolution");
        expect(!elves.isTapped() && !lions.isTapped(), "Resolution must untap creatures on both sides");
        expect(plains.isTapped(), "Resolution should not untap a land");

        // CR 113.7a: removing the source in response does not remove the pending ability.
        enter(a, "Birds of Paradise");
        expectTrigger(alarm);
        elves.setTapped(true);
        game.getAction().moveToGraveyard(alarm, null);
        game.getAction().checkStateEffects(false);
        expect(!alarm.isInPlay() && elves.isTapped(), "Removing the Alarm must not untap creatures");
        expectTrigger(alarm);
        game.getStack().resolveStack();
        expect(!elves.isTapped(), "The pending trigger must untap creatures tapped in response");

        elves.setTapped(true);
        untapStep(a, 6);
        expect(!elves.isTapped(), "A creature must untap normally once the Alarm leaves");
        game.getPhaseHandler().devModeSet(PhaseType.MAIN1, a, false, 6);
        lions.setTapped(true);
        enter(a, "Elvish Mystic");
        expect(game.getStack().isEmpty() && lions.isTapped(), "The Alarm must not trigger from the graveyard");
        System.out.println("PASS Intruder Alarm: both untap steps, both players' entries, resolution and removal");
    }
}
