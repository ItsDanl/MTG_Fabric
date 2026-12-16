package mtgbridge.human;

import com.google.gson.Gson;
import forge.StaticData;
import forge.deck.Deck;
import forge.deck.DeckFormat;
import forge.game.GameFormat;
import forge.game.GameRules;
import forge.game.GameType;
import forge.game.player.RegisteredPlayer;
import forge.item.IPaperCard;
import mtgbridge.BundledStandardCatalog;
import mtgbridge.DeckText;

import java.io.File;
import java.io.FileReader;
import java.io.Reader;
import java.nio.ByteBuffer;
import java.nio.charset.StandardCharsets;
import java.nio.file.Files;
import java.nio.file.Path;
import java.util.ArrayList;
import java.util.EnumSet;
import java.util.List;

/**
 * What game to play. Read from a JSON file ({@code --config game.json}) or built from the plain command line
 * (decks + number of human seats). Example (Eldrazi Overlord: two humans vs. one AI boss):
 * <pre>
 * {"mode": "Overlord", "turns": "coop",
 *  "seats": [
 *    {"deck": "bridge/test-decks/green-omnath.txt", "human": true, "team": 1},
 *    {"deck": "bridge/test-decks/green-omnath.txt", "human": true, "team": 1},
 *    {"deck": "bridge/test-decks/eldrazi-kozilek.txt", "team": 2, "life": 60, "name": "Overlord",
 *     "emblems": ["Boss Emblem - War Drums"]}]}
 * </pre>
 * turns: "normal" (everyone takes their own turn), "shared" (Two-Headed Giant: a team shares turns and life),
 * "coop" (a team shares turns, each player keeps their own life: MTG_Fabric patch 0001).
 */
public final class GameSetup {

    public static final class Seat {
        public String deck;
        public boolean human;
        public int team;          // 0 = no team (free-for-all)
        public Integer life;      // null = the format's default (Commander: 40)
        public String name;       // null = "Player N" / "AI N"
        public List<String> emblems = new ArrayList<>(); // card names put into the command zone (boss emblems)
        public String claim;      // Campaign: the hero id whose game takes this seat (its join sends the same id)
        public List<String> battlefield = new ArrayList<>(); // Campaign equipment: cards or tokens in play at the start
    }

    public String mode = "Commander";
    public String turns = "normal";
    public List<Seat> seats = new ArrayList<>();
    /** Test table: developer tools on (add cards, set life, ...). Never set for online games. */
    public boolean dev;
    /** Test table: a board file (Forge game-state text) put in place once the opening hands are kept. */
    public String board;

    public static GameSetup fromJson(File file) throws Exception {
        try (Reader r = new FileReader(file, StandardCharsets.UTF_8)) {
            GameSetup s = new Gson().fromJson(r, GameSetup.class);
            if ("Standard".equalsIgnoreCase(s.mode))
                throw new IllegalArgumentException("Standard is not supported by the match server.");
            if (s.seats == null || s.seats.size() < 2) throw new IllegalArgumentException("A game needs at least two seats.");
            for (Seat seat : s.seats) {
                if (seat.emblems == null) seat.emblems = new ArrayList<>();
                if (seat.battlefield == null) seat.battlefield = new ArrayList<>();
            }
            return s;
        }
    }

    /** The original command-line form: the first {@code humans} decks are human seats, the rest AI. */
    public static GameSetup fromArgs(List<String> decks, int humans) {
        GameSetup s = new GameSetup();
        for (int i = 0; i < decks.size(); i++) {
            Seat seat = new Seat();
            seat.deck = decks.get(i);
            seat.human = i < humans;
            s.seats.add(seat);
        }
        return s;
    }

    public int humanCount() {
        return (int) seats.stream().filter(x -> x.human).count();
    }

    /** Campaign: 40-card decks without a commander (Constructed rules), heroes vs one enemy. */
    public boolean isCampaign() { return "Campaign".equals(mode); }

    private GameType baseType() { return isCampaign() ? GameType.Constructed : GameType.Commander; }

    public EnumSet<GameType> variants() {
        return turns.equals("shared") ? EnumSet.of(baseType(), GameType.TwoHeadedGiant) : EnumSet.of(baseType());
    }

    public GameRules rules() {
        GameRules rules = new GameRules(baseType());
        rules.setAppliedVariants(variants());
        // Forge's "AI can't play these cards well" list: a deck-building hint, not a question for every game start.
        rules.setWarnAboutAICards(false);
        if (turns.equals("coop")) rules.setSharedTurnsIndividualLife(true); // MTG_Fabric patch 0001
        return rules;
    }

    /** A Commander seat with this seat's life, team and emblems. Same calls as Forge's Adventure mode. */
    public RegisteredPlayer register(Seat seat, Deck deck) {
        RegisteredPlayer rp = isCampaign() ? new RegisteredPlayer(deck) : RegisteredPlayer.forCommander(deck);
        if (seat.life != null) rp.setStartingLife(seat.life);
        if (seat.team > 0) rp.setTeamNumber(seat.team);
        List<IPaperCard> emblems = new ArrayList<>();
        for (String name : seat.emblems) {
            IPaperCard card = cardOrToken(name);
            if (card == null) System.out.println("Unknown command-zone card (skipped): " + name); // never break a fight
            else emblems.add(card);
        }
        if (!emblems.isEmpty()) rp.addExtraCardsInCommandZone(emblems);
        List<IPaperCard> inPlay = new ArrayList<>();
        for (String name : seat.battlefield) {
            IPaperCard card = cardOrToken(name);
            if (card == null) System.out.println("Unknown starting card (skipped): " + name); // equipment shouldn't break a fight
            else inPlay.add(card);
        }
        if (!inPlay.isEmpty()) {
            rp.addExtraCardsOnBattlefield(inPlay);
            rp.setEnableETBCountersEffect(true); // starting cards that enter with counters (as in Forge's Adventure)
        }
        return rp;
    }

    /**
     * Strict two-seat child entry, with the bundled pin and copies of the two owned deck snapshots.
     * The ordinary Commander/Campaign argument and JSON routes cannot call this factory.
     */
    static OfflineStandard prepareLocalStandard(Path res, Path humanSnapshot, Path aiSnapshot,
                                                Runnable initializeForge) throws Exception {
        var human = readBoundedSnapshot(humanSnapshot);
        var ai = readBoundedSnapshot(aiSnapshot);
        GameFormat catalog = BundledStandardCatalog.readPinned(res, initializeForge);
        return prepareOfflineStandard(catalog, parseLocalStandardDeck(human, "Local Standard player"),
                parseLocalStandardDeck(ai, "Local Standard AI"));
    }

    private static List<String> readBoundedSnapshot(Path snapshot) throws Exception {
        final int maxBytes = LocalStandardDeckBounds.MAX_SNAPSHOT_BYTES;
        try (var input = Files.newInputStream(snapshot)) {
            byte[] bytes = input.readNBytes(maxBytes + 1);
            if (bytes.length == 0 || bytes.length > maxBytes)
                throw new LocalStandardDeckBounds.Rejected("Each local Standard deck snapshot must be nonempty and at most 256 KiB.");
            String text = StandardCharsets.UTF_8.newDecoder().decode(ByteBuffer.wrap(bytes)).toString();
            List<String> lines = text.lines().toList();
            LocalStandardDeckBounds.countWithinLimit(lines);
            return lines;
        }
    }

    private static Deck parseLocalStandardDeck(List<String> lines, String safeName) {
        var problems = new ArrayList<String>();
        var deck = DeckText.read(safeName, lines, problems, false);
        if (deck == null || !problems.isEmpty())
            throw new IllegalArgumentException(safeName + " deck has invalid card entries.");
        return deck;
    }

    /**
     * The isolated Standard entry only: ordinary network/JSON setup never uses these two registrations.
     * Validate the exact Forge-registered Deck objects that will go into the match.
     */
    static OfflineStandard prepareOfflineStandard(GameFormat catalog, Deck first, Deck second) {
        if (catalog == null || !"Standard".equals(catalog.getName())
                || catalog.getFormatType() != GameFormat.FormatType.SANCTIONED
                || catalog.getFormatSubType() != GameFormat.FormatSubType.STANDARD
                || !"Sanctioned".equals(catalog.getFolder()) || catalog.getAllowedSetCodes().isEmpty()) {
            throw new IllegalArgumentException("An installed, sanctioned Standard catalog is required.");
        }
        var players = new ArrayList<RegisteredPlayer>();
        for (Deck deck : new Deck[] { first, second }) {
            if (deck == null || !deck.getCommanders().isEmpty())
                throw new IllegalArgumentException("Supply two parsed decks with no commanders.");
            // Forge's registration copies the parsed list. Check the actual registered deck consumed by Match.
            RegisteredPlayer player = new RegisteredPlayer(deck);
            Deck registered = player.getDeck();
            var valid = registered.getValid();
            if (!valid.getRight().isEmpty())
                throw new IllegalArgumentException("Standard deck contains unsupported Forge cards: " + valid.getRight());
            String problem = DeckFormat.Constructed.getDeckConformanceProblem(registered);
            if (problem == null) problem = catalog.getDeckConformanceProblem(registered);
            if (problem != null) throw new IllegalArgumentException("Standard deck '" + registered.getName() + "': " + problem);
            player.setStartingLife(20);
            players.add(player);
        }
        GameRules rules = new GameRules(GameType.Constructed);
        rules.setAppliedVariants(EnumSet.of(GameType.Constructed));
        rules.setGamesPerMatch(1);
        rules.setWarnAboutAICards(false);
        return new OfflineStandard(rules, List.copyOf(players));
    }

    record OfflineStandard(GameRules rules, List<RegisteredPlayer> players) { }

    /** A card ("Name" or "Name|SET") or a token script name ("r_1_1_goblin"), as Forge's Adventure items use. */
    static IPaperCard cardOrToken(String name) {
        IPaperCard card = StaticData.instance().getCommonCards().getCard(name);
        if (card != null) return card;
        try { return StaticData.instance().getAllTokens().getToken(name); } catch (Exception e) { return null; }
    }
}
