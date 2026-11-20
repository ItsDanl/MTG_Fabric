package mtgbridge.experiments;

import forge.StaticData;
import forge.ai.LobbyPlayerAi;
import forge.deck.Deck;
import forge.deck.io.DeckSerializer;
import forge.game.Game;
import forge.game.GameLogEntry;
import forge.game.GameRules;
import forge.game.GameType;
import forge.game.Match;
import forge.game.player.Player;
import forge.game.player.RegisteredPlayer;
import forge.item.IPaperCard;
import mtgbridge.HeadlessMatch;

import java.io.File;
import java.util.ArrayList;
import java.util.EnumSet;
import java.util.List;

/**
 * EXPERIMENT for the Adventure / "Slay the Spire" mode:
 * 4 hero players (one team, low life, 40-card decks) vs 1 boss (big life).
 * Also applies a "relic" the same way Forge's Adventure mode does.
 *
 * Usage: TeamBattleTest <res> <games> <shared|separate> <bossLife> <boss.dck> <hero1.dck> ... <hero4.dck>
 */
public class TeamBattleTest {

    public static void main(String[] args) throws Exception {
        String res = args[0].endsWith("/") ? args[0] : args[0] + "/";
        int games = Integer.parseInt(args[1]);
        // "separate" = normal turns; "shared" = Forge's Two-Headed Giant (shared turns AND shared life);
        // "coop" = shared turns but individual life (our Forge patch 0001)
        String mode = args[2];
        boolean sharedTurns = mode.equals("shared") || mode.equals("coop");
        int bossLife = Integer.parseInt(args[3]);
        HeadlessMatch.startEngine(res);
        mtgbridge.CustomContent.loadCustomCards("content/custom_cards");

        // Optional boss emblems: -Demblems="Boss Emblem - Spirit Ward;Boss Emblem - Blood Harvest"
        List<IPaperCard> emblems = new ArrayList<>();
        String emblemProp = System.getProperty("emblems", "");
        for (String name : emblemProp.split(";")) {
            if (name.isBlank()) continue;
            IPaperCard c = StaticData.instance().getCommonCards().getCard(name.trim());
            if (c == null) { System.out.println("Unknown emblem: " + name); return; }
            emblems.add(c);
        }
        System.out.println("Boss emblems: " + (emblems.isEmpty() ? "none" : emblemProp));

        int heroWins = 0, bossWins = 0, totalRounds = 0;
        long totalMs = 0;
        for (int g = 1; g <= games; g++) {
            List<RegisteredPlayer> players = new ArrayList<>();

            // The boss: team 2
            Deck bossDeck = DeckSerializer.fromFile(new File(args[4]));
            RegisteredPlayer boss = new RegisteredPlayer(bossDeck);
            boss.setStartingLife(bossLife);
            boss.setTeamNumber(2);
            if (!emblems.isEmpty()) boss.addExtraCardsInCommandZone(emblems); // same call Adventure uses
            // Optional cards the boss starts with in play: -DbossStart="Grizzly Bears;Grizzly Bears"
            List<IPaperCard> bossStart = new ArrayList<>();
            for (String name : System.getProperty("bossStart", "").split(";")) {
                if (!name.isBlank()) bossStart.add(StaticData.instance().getCommonCards().getCard(name.trim()));
            }
            if (!bossStart.isEmpty()) boss.addExtraCardsOnBattlefield(bossStart);
            boss.setPlayer(new LobbyPlayerAi("BOSS (" + bossDeck.getName() + ")", null));
            players.add(boss);

            // The heroes: team 1
            for (int h = 5; h < args.length; h++) {
                Deck d = DeckSerializer.fromFile(new File(args[h]));
                RegisteredPlayer hero = new RegisteredPlayer(d);
                hero.setStartingLife(10);
                hero.setTeamNumber(1);
                hero.setPlayer(new LobbyPlayerAi("Hero " + (h - 4) + " (" + d.getName().replace("Adventure - Low ", "") + ")", null));
                if (h == 5) {
                    // RELIC TEST, same calls as Forge's Adventure DuelScene.addEffects():
                    // "Amulet of the Ancients": +2 starting life, start with Sol Ring in play.
                    hero.setStartingLife(hero.getStartingLife() + 2);
                    List<IPaperCard> relicCards = new ArrayList<>();
                    relicCards.add(StaticData.instance().getCommonCards().getCard("Sol Ring"));
                    hero.addExtraCardsOnBattlefield(relicCards);
                }
                players.add(hero);
            }

            GameRules rules = new GameRules(GameType.Constructed);
            // TwoHeadedGiant is the variant that turns on "teams take their turn together" in Forge.
            rules.setAppliedVariants(mode.equals("shared") ? EnumSet.of(GameType.Constructed, GameType.TwoHeadedGiant)
                                                           : EnumSet.of(GameType.Constructed));
            if (mode.equals("coop")) rules.setSharedTurnsIndividualLife(true); // MTG_Fabric patch 0001
            Match match = new Match(rules, players, "Team battle test");
            Game game = match.createGame();
            game.setNoGUIUser();

            // At the first turn, print the boss's creatures' actual vs printed power (checks static emblems)
            game.subscribeToEvents(new Object() {
                boolean done = false;
                @com.google.common.eventbus.Subscribe
                public void on(forge.game.event.GameEventTurnBegan ev) {
                    if (done) return;
                    done = true;
                    StringBuilder sb = new StringBuilder("   turn-1 boss creatures (actual vs printed):");
                    for (forge.game.card.Card c : game.getPlayers().get(0).getCreaturesInPlay()) {
                        sb.append(" ").append(c.getName()).append(" ").append(c.getNetPower()).append("/").append(c.getNetToughness())
                          .append(" (").append(c.getBasePower()).append("/").append(c.getBaseToughness()).append(")");
                    }
                    System.out.println(sb);
                }
            });

            long start = System.currentTimeMillis();
            match.startGame(game);
            long ms = System.currentTimeMillis() - start;
            totalMs += ms;

            int turns = game.getPhaseHandler().getTurn();
            boolean bossWon = !game.getOutcome().isDraw()
                    && game.getOutcome().getWinningLobbyPlayer().getName().startsWith("BOSS");
            if (bossWon) bossWins++; else heroWins++;
            totalRounds += turns;

            // Did the relic actually work? Look for Sol Ring on hero 1's side at game start.
            List<GameLogEntry> log = game.getGameLog().getLogEntries(null);
            StringBuilder lives = new StringBuilder();
            for (Player p : game.getPlayers()) lives.append(p.getName()).append("=").append(p.getLife()).append("  ");
            System.out.printf("Game %d: %s won | turns=%d | %.1fs | final life: %s%n",
                    g, bossWon ? "BOSS" : "HEROES", turns, ms / 1000.0, lives);
            // Emblem evidence: count log lines mentioning each emblem or its tokens
            if (!emblems.isEmpty()) {
                StringBuilder ev = new StringBuilder("   emblem activity:");
                for (IPaperCard e : emblems) {
                    long n = log.stream().filter(x -> x.message().contains(e.getName())).count();
                    ev.append(" [").append(e.getName().replace("Boss Emblem - ", "")).append(": ").append(n).append(" log lines]");
                }
                long spirits = log.stream().filter(x -> x.message().contains("Spirit Token")).count();
                ev.append(" [Spirit token mentions: ").append(spirits).append("]");
                System.out.println(ev);
                List<String> lines = new ArrayList<>(log.stream().map(Object::toString).toList());
                java.util.Collections.reverse(lines); // oldest first
                java.nio.file.Files.write(java.nio.file.Path.of("build/emblem-game" + g + ".log"), lines);
            }
            if (g == 1) {
                long solRingUses = log.stream().filter(e -> e.message().contains("Sol Ring")).count();
                System.out.println("   relic check: log lines mentioning Sol Ring = " + solRingUses);
                System.out.println("   hero 1 starting life setting = " + players.get(1).getStartingLife());
            }
        }
        System.out.printf("%nSUMMARY (%s turns, boss life %d): heroes %d - boss %d, avg turns %.1f, avg %.1fs per game%n",
                mode.toUpperCase(), bossLife, heroWins, bossWins,
                (double) totalRounds / games, totalMs / 1000.0 / games);
    }
}
