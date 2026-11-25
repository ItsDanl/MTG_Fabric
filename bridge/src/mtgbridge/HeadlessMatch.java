package mtgbridge;

import forge.CardStorageReader;
import forge.ImageKeys;
import forge.StaticData;
import forge.ai.AiProfileUtil;
import forge.ai.LobbyPlayerAi;
import forge.ai.simulation.AiCardLists;
import forge.ai.simulation.ComboCatalog;
import forge.card.CardDb;
import forge.card.CardType;
import forge.game.card.CardUtil;
import forge.util.FileSection;
import forge.util.FileUtil;
import java.util.Map;
import forge.deck.Deck;
import forge.deck.DeckSection;
import forge.game.Game;
import forge.game.GameLogEntry;
import forge.game.GameRules;
import forge.game.GameType;
import forge.game.Match;
import forge.game.player.RegisteredPlayer;
import forge.item.PaperCard;
import forge.util.Lang;
import forge.util.Localizer;

import java.io.File;
import java.nio.file.Files;
import java.util.ArrayList;
import java.util.Collections;
import java.util.EnumSet;
import java.util.List;

/**
 * PROOF OF CONCEPT: start Forge's rules engine with NO graphics and let two
 * AI players play a full Commander game, then print what happened.
 *
 * If this works, it proves we can drive Forge from our own code, which means
 * Unity can later be "the screen" while Forge does all the rules.
 *
 * Usage: java mtgbridge.HeadlessMatch <forge-res-folder> <deck1.txt> <deck2.txt> [more decks...]
 */
public class HeadlessMatch {

    public static void main(String[] args) throws Exception {
        if (args.length < 3) {
            System.out.println("Usage: HeadlessMatch <forge-res-folder> <deck1.txt> <deck2.txt> ...");
            return;
        }
        String res = args[0].endsWith("/") ? args[0] : args[0] + "/";

        // --- STEP 1: Load the card database (the 34,000+ card scripts) ---
        long t0 = System.currentTimeMillis();
        startEngine(res);
        System.out.printf("Engine ready: %d cards loaded in %.1f seconds%n",
                StaticData.instance().getCommonCards().getUniqueCards().size(),
                (System.currentTimeMillis() - t0) / 1000.0);

        // --- STEP 2: Read the decks and give each one to an AI player ---
        List<RegisteredPlayer> players = new ArrayList<>();
        for (int i = 1; i < args.length; i++) {
            Deck deck = DeckText.read(new File(args[i]));
            if (deck == null) return; // DeckText already printed what went wrong
            RegisteredPlayer rp = RegisteredPlayer.forCommander(deck); // 40 life, commander in command zone
            rp.setPlayer(new LobbyPlayerAi("AI " + i + " (" + deck.getName() + ")", null));
            players.add(rp);
        }

        // --- STEP 3: Set up Commander rules and play one game ---
        GameRules rules = new GameRules(GameType.Commander);
        rules.setAppliedVariants(EnumSet.of(GameType.Commander));
        Match match = new Match(rules, players, "Proof of concept");
        Game game = match.createGame();
        game.setNoGUIUser(); // tell Forge nobody is watching through its own UI

        long start = System.currentTimeMillis();
        match.startGame(game); // runs the WHOLE game until someone wins
        long ms = System.currentTimeMillis() - start;

        // --- STEP 4: Print the game log (oldest first) and the result ---
        List<GameLogEntry> log = game.getGameLog().getLogEntries(null);
        Collections.reverse(log);
        for (GameLogEntry entry : log) {
            System.out.println(entry);
        }
        System.out.println();

        // SANITY CHECK: a player who never cast anything usually means a setup bug
        // (this is how we caught the "Forests make no mana" bug in step 2).
        for (RegisteredPlayer rp : players) {
            String name = rp.getPlayer().getName();
            long casts = log.stream().filter(e -> e.message().startsWith(name + " cast ")).count();
            System.out.println(name + " cast " + casts + " spells");
            if (casts == 0) System.out.println("  WARNING: " + name + " never cast a spell - check the setup!");
        }
        // Forge counts every player's turn separately (so 2 players x 8 rounds = ~15 turns)
        System.out.println("Total turns taken (all players): " + game.getPhaseHandler().getTurn());
        if (game.getOutcome().isDraw()) {
            System.out.printf("RESULT: draw (%.1f s)%n", ms / 1000.0);
        } else {
            System.out.printf("RESULT: %s won (%.1f s)%n",
                    game.getOutcome().getWinningLobbyPlayer().getName(), ms / 1000.0);
        }
    }

    /** Loads everything the rules engine needs. Mirrors the engine-only part of Forge's own startup. */
    public static void startEngine(String res) {
        // Forge's image-cache folders. We don't use Forge's images (Unity gets them from Scryfall),
        // but loading .dck deck files touches these settings, so they must not be empty.
        String cache = System.getProperty("java.io.tmpdir") + "/mtg-bridge-cache/";
        ImageKeys.initializeDirs(cache + "cards/", new java.util.HashMap<>(), cache + "tokens/", cache + "icons/",
                cache + "boosters/", cache + "fatpacks/", cache + "boosterboxes/", cache + "precons/", cache + "tournamentpacks/");

        Lang.createInstance("en-US");
        Localizer.getInstance().initialize("en-US", res + "languages/");

        // Each card is a small text file. Forge reads one when it is first needed (lazy): seconds instead of ~25.
        CardStorageReader cards = new CardStorageReader(res + "cardsfolder", CardStorageReader.ProgressObserver.emptyObserver, true);
        CardStorageReader tokens = new CardStorageReader(res + "tokenscripts", CardStorageReader.ProgressObserver.emptyObserver, false);

        // Creating StaticData builds the card database and makes it available everywhere.
        new StaticData(cards, tokens, null, null,
                res + "editions", res + "editions", res + "blockdata", res + "setlookup",
                CardDb.CardArtPreference.LATEST_ART_ALL_EDITIONS.name(),
                false, true, false, false);

        // Card TYPE lists. IMPORTANT: this is what tells Forge that "Forest" is a basic
        // land type, which is what gives a Forest its "{T}: Add {G}" ability.
        // (Bug found in step 2: without it, colored basic lands made no mana!)
        Map<String, List<String>> types = FileSection.parseSections(FileUtil.readFile(res + "lists/TypeLists.txt"));
        for (Map.Entry<String, List<String>> section : types.entrySet()) {
            CardType.Helper.parseTypes(section.getKey(), section.getValue());
        }
        CardType.Constant.LOADED.set();

        // Keywords that don't stack (e.g. two copies of Flying don't do anything extra)
        for (String kw : FileUtil.readFile(res + "lists/NonStackingKWList.txt")) {
            if (kw.length() > 1) CardUtil.NON_STACKING_LIST.add(kw);
        }

        // AI settings and "card role" lists (which cards are ramp, removal, combo pieces...)
        AiProfileUtil.loadAllProfiles(res + "ai");
        AiCardLists.configure(
                () -> FileUtil.readFile(res + "lists/ai-card-roles.txt"),
                () -> FileUtil.readFile(res + "lists/commander-bracket-combos.txt"),
                () -> FileUtil.readFile(res + "lists/ai-commander-combos.txt"));
        ComboCatalog.configure(() -> FileUtil.readFile(res + "lists/ai-combos.txt"));
    }

    /** Small helper used to check card names. */
    public static PaperCard findCard(String name) {
        return StaticData.instance().getCommonCards().getCard(name);
    }
}
