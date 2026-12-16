package mtgbridge.human;

import com.google.gson.JsonArray;
import com.google.gson.JsonObject;
import forge.ai.LobbyPlayerAi;
import forge.deck.Deck;
import forge.game.Game;
import forge.game.GameFormat;
import forge.gamemodes.match.HostedMatch;
import forge.gui.GuiBase;
import forge.localinstance.properties.ForgePreferences.FPref;
import forge.model.FModel;
import forge.player.LobbyPlayerHuman;
import forge.util.MyRandom;
import mtgbridge.DeckText;
import mtgbridge.StateJson;

import java.net.InetAddress;
import java.net.ServerSocket;
import java.net.Socket;
import java.nio.file.FileAlreadyExistsException;
import java.nio.file.Files;
import java.nio.file.LinkOption;
import java.nio.file.Path;
import java.util.ArrayList;
import java.util.List;
import java.util.Locale;
import java.util.Map;
import java.util.Random;
import java.util.concurrent.CountDownLatch;
import java.util.concurrent.TimeUnit;

/**
 * Opt-in one-client Standard test fixture, not a user-facing launcher or rejoinable game.
 * Any local process can claim its sole seat: loopback and an ephemeral port are not authentication.
 */
final class OfflineStandardLoopback {
    static final String FLAG = "--offline-standard";
    private static final String CATALOG = "res/formats/Sanctioned/Standard.txt";
    private static final String USAGE = FLAG + " --bind 127.0.0.1 --port 0 <scratch> <copied-forge-gui> <human.txt> <ai.txt>";

    private OfflineStandardLoopback() { }

    record Options(Path assets, Path catalog, Path humanDeck, Path aiDeck) {
        static Options parse(String[] args) throws Exception {
            if (args.length != 9 || !FLAG.equals(args[0]) || !"--bind".equals(args[1])
                    || !"127.0.0.1".equals(args[2]) || !"--port".equals(args[3]) || !"0".equals(args[4])) {
                throw new IllegalArgumentException("Use the exact isolated fixture arguments: " + USAGE);
            }
            Path scratch = physical(Path.of(args[5]));
            Path assets = physical(Path.of(args[6]));
            Path human = physical(Path.of(args[7]));
            Path ai = physical(Path.of(args[8]));
            if (!assets.startsWith(scratch) || Files.exists(assets.resolve("forge.profile.properties"), LinkOption.NOFOLLOW_LINKS)
                    || !Files.isRegularFile(assets.resolve(CATALOG), LinkOption.NOFOLLOW_LINKS)
                    || !isLocalList(scratch, human) || !isLocalList(scratch, ai)) {
                throw new IllegalArgumentException("Use copied pinned Forge resources with no profile override and two .txt fixtures inside scratch.");
            }
            Path catalog = physical(assets.resolve(CATALOG));
            if (!scratch.equals(Path.of("").toRealPath()))
                throw new IllegalArgumentException("Run the fixture with its scratch directory as the working directory.");

            Path home = physical(Path.of(System.getProperty("user.home", "")));
            Path profile = home.getParent();
            if (profile == null || !physical(scratch.resolve("profiles")).equals(profile.getParent()))
                throw new IllegalArgumentException("Fixture requires a disposable child of scratch/profiles.");
            requireEmptyProfileDirectory(profile, System.getProperty("user.home"), "HOME");
            requireEmptyProfileDirectory(profile, System.getenv("HOME"), "HOME");
            requireEmptyProfileDirectory(profile, System.getProperty("java.io.tmpdir"), "TEMP");
            requireEmptyProfileDirectory(profile, System.getenv("TEMP"), "TEMP");
            if (System.getProperty("os.name").toLowerCase(Locale.ROOT).contains("windows")) {
                for (String key : List.of("APPDATA", "LOCALAPPDATA", "USERPROFILE"))
                    requireEmptyProfileDirectory(profile, System.getenv(key), key);
            }
            try {
                // Reserve this scratch profile once before Forge can create preferences or a listener.
                Files.createFile(profile.resolve(".offline-standard-used"));
            } catch (FileAlreadyExistsException e) {
                throw new IllegalArgumentException("Fixture requires a fresh single-use scratch profile.");
            }
            return new Options(assets, catalog, human, ai);
        }

        private static Path physical(Path input) throws Exception {
            Path absolute = input.toAbsolutePath().normalize();
            Path real = absolute.toRealPath();
            if (!absolute.equals(real)) throw new IllegalArgumentException("Fixture paths may not use symbolic links or junctions.");
            return real;
        }

        private static boolean isLocalList(Path scratch, Path path) {
            return path.startsWith(scratch) && Files.isRegularFile(path)
                    && path.getFileName().toString().toLowerCase(Locale.ROOT).endsWith(".txt");
        }

        private static void requireEmptyProfileDirectory(Path profile, String value, String folder) throws Exception {
            Path expected = profile.resolve(folder);
            if (value == null || !expected.equals(Path.of(value)) || !Files.isDirectory(expected, LinkOption.NOFOLLOW_LINKS)
                    || !expected.equals(physical(expected)))
                throw new IllegalArgumentException("Fixture requires its own scratch profile " + folder + " directory.");
            try (var contents = Files.list(expected)) {
                if (contents.findAny().isPresent())
                    throw new IllegalArgumentException("Fixture requires a fresh empty scratch profile " + folder + " directory.");
            }
        }
    }

    /** Read exactly the shipped file with Forge's native parser; never consult the global/user format registry. */
    private static final class BundledCatalog extends GameFormat.Reader {
        BundledCatalog(Path file) { super(file.getParent().getParent().toFile(), null, false); }
        GameFormat readOne(Path file) { return super.read(file.toFile()); }
    }

    static int run(String[] args) {
        try {
            Options options = Options.parse(args); // fail before creating any listener or initializing a normal profile
            GuiBase.setInterface(new HeadlessGuiBase(options.assets().toString().replace('\\', '/')));
            FModel.initialize(null, prefs -> {
                prefs.setPref(FPref.PLAYER_NAME, "Offline Standard");
                prefs.setPref(FPref.UI_SHOW_ACTIONABLE_HIGHLIGHTS, true);
                prefs.setPref(FPref.UI_SHOW_AUTOTAP_PREVIEW, true);
                prefs.setPref(FPref.YIELD_AUTO_PASS_NO_ACTIONS, true);
                prefs.setPref(FPref.LOAD_CARD_SCRIPTS_LAZILY, true);
                prefs.setPref(FPref.FILTERED_HANDS, false);
                return null;
            });
            // No registration of custom cards or custom format overrides. These are the exact decks the match gets.
            var duel = GameSetup.prepareOfflineStandard(new BundledCatalog(options.catalog()).readOne(options.catalog()),
                    readDeck(options.humanDeck()), readDeck(options.aiDeck()));
            try (Socket player = acceptOnce()) {
                play(duel, player);
            }
            return 0;
        } catch (Exception e) {
            System.err.println("Offline Standard fixture refused or stopped: " + e.getMessage());
            return 2;
        }
    }

    private static Deck readDeck(Path file) throws Exception {
        var problems = new ArrayList<String>();
        Deck deck = DeckText.read(file.toFile(), problems, false);
        if (deck == null || !problems.isEmpty())
            throw new IllegalArgumentException("Deck problem in " + file.getFileName() + ": " + String.join("; ", problems));
        return deck;
    }

    private static Socket acceptOnce() throws Exception {
        InetAddress loopback = InetAddress.getByAddress(new byte[] {127, 0, 0, 1});
        try (ServerSocket listener = new ServerSocket(0, 1, loopback)) {
            listener.setSoTimeout(30_000);
            System.out.println("READY - isolated Standard fixture on 127.0.0.1:" + listener.getLocalPort());
            return listener.accept(); // the listener itself closes now: no second screen or reconnect
        }
    }

    private static void play(GameSetup.OfflineStandard duel, Socket socket) throws Exception {
        var first = duel.players().get(0);
        var second = duel.players().get(1);
        first.setPlayer(new LobbyPlayerHuman("Offline player"));
        second.setPlayer(new LobbyPlayerAi("Offline opponent", null));
        var client = new ClientConnection(socket, "offline-standard");

        JsonObject hello = new JsonObject();
        hello.addProperty("type", "hello");
        hello.addProperty("protocolVersion", HumanGameServer.PROTOCOL_VERSION);
        hello.addProperty("gameType", "Standard");
        hello.addProperty("seat", 1);
        client.send(hello); // deliberately no rejoin token
        client.send(StateJson.glossary());

        JsonObject deckReport = new JsonObject();
        deckReport.addProperty("type", "deckReport");
        JsonArray reported = new JsonArray();
        for (var seat : duel.players()) {
            var deck = new JsonObject();
            deck.addProperty("name", seat.getDeck().getName());
            deck.add("problems", new JsonArray());
            reported.add(deck);
        }
        deckReport.add("decks", reported);
        client.send(deckReport);

        MyRandom.setRandom(new Random(6_031L)); // deterministic fixture, never a normal match setting
        JsonGuiGame gui = new JsonGuiGame(client);
        HostedMatch match = GuiBase.getInterface().hostMatch();
        var finished = new CountDownLatch(1);
        match.setEndGameHook(finished::countDown);
        match.startMatch(duel.rules(), null, duel.players(), Map.of(first, gui), null);

        long deadline = System.nanoTime() + TimeUnit.MINUTES.toNanos(3);
        while (!finished.await(20, TimeUnit.MILLISECONDS)) {
            if (!client.isOpen() || System.nanoTime() >= deadline)
                throw new IllegalStateException("The sole fixture screen disconnected or timed out.");
        }
        Game game = match.getGame();
        if (game == null || !game.isGameOver() || !match.getMatch().isMatchOver()) throw new IllegalStateException("Fixture did not end after one game.");
        JsonObject over = new JsonObject();
        over.addProperty("type", "gameOver");
        over.addProperty("draw", game.getOutcome().isDraw());
        over.addProperty("winner", game.getOutcome().isDraw() ? "" : game.getOutcome().getWinningLobbyPlayer().getName());
        over.addProperty("turns", game.getPhaseHandler().getTurn());
        JsonArray seats = new JsonArray();
        for (var p : game.getRegisteredPlayers()) {
            var seat = new JsonObject();
            seat.addProperty("name", p.getName());
            seat.addProperty("life", p.getLife());
            seat.addProperty("team", p.getTeam());
            seat.addProperty("lost", p.hasLost());
            seats.add(seat);
        }
        over.add("seats", seats);
        client.send(over);
    }
}
