package mtgbridge;

import com.google.common.eventbus.Subscribe;
import com.google.gson.JsonObject;
import forge.ai.LobbyPlayerAi;
import forge.deck.Deck;
import forge.game.Game;
import forge.game.GameRules;
import forge.game.GameType;
import forge.game.Match;
import forge.game.event.GameEvent;
import forge.game.player.RegisteredPlayer;

import java.io.BufferedWriter;
import java.io.File;
import java.io.IOException;
import java.io.OutputStreamWriter;
import java.net.InetAddress;
import java.net.ServerSocket;
import java.net.Socket;
import java.nio.charset.StandardCharsets;
import java.util.ArrayList;
import java.util.EnumSet;
import java.util.List;

/**
 * STEP 2a: the "bridge" server.
 *
 * 1. Loads Forge's engine.
 * 2. Waits for a viewer (later: Unity) to connect on localhost.
 * 3. Starts a Commander game (AI players for now).
 * 4. Every time something happens in the game, sends the viewer a JSON
 *    snapshot of the whole board - one JSON message per line ("JSON Lines").
 *
 * Usage:
 *   java mtgbridge.GameServer <forge-res-folder> [--port 7777] [--delay-ms 150] <deck1.txt> <deck2.txt> ...
 *
 * --delay-ms slows the game down so a human can watch it happen.
 */
public class GameServer {

    public static final int PROTOCOL_VERSION = 1;

    private final BufferedWriter out;
    private final int delayMs;
    private int messagesSent = 0;

    GameServer(Socket socket, int delayMs) throws IOException {
        // We only ever WRITE in this version. Reading player choices comes in step 2b.
        this.out = new BufferedWriter(new OutputStreamWriter(socket.getOutputStream(), StandardCharsets.UTF_8));
        this.delayMs = delayMs;
    }

    public static void main(String[] args) throws Exception {
        // ---- Read command-line options ----
        String res = null;
        int port = 7777;
        int delayMs = 0;
        List<String> deckFiles = new ArrayList<>();
        for (int i = 0; i < args.length; i++) {
            switch (args[i]) {
                case "--port" -> port = Integer.parseInt(args[++i]);
                case "--delay-ms" -> delayMs = Integer.parseInt(args[++i]);
                default -> {
                    if (res == null) res = args[i].endsWith("/") ? args[i] : args[i] + "/";
                    else deckFiles.add(args[i]);
                }
            }
        }
        if (res == null || deckFiles.size() < 2) {
            System.out.println("Usage: GameServer <forge-res-folder> [--port 7777] [--delay-ms 150] <deck1.txt> <deck2.txt> ...");
            return;
        }

        // ---- Load engine and decks BEFORE accepting a connection, so errors show up early ----
        HeadlessMatch.startEngine(res);
        List<Deck> decks = new ArrayList<>();
        for (String f : deckFiles) {
            Deck d = DeckText.read(new File(f));
            if (d == null) return;
            decks.add(d);
        }

        // ---- Wait for the viewer ----
        // Bound to localhost only: other computers can't connect yet (that's step 7, online play).
        try (ServerSocket server = new ServerSocket(port, 1, InetAddress.getLoopbackAddress())) {
            System.out.println("READY - waiting for a viewer on localhost:" + port + " ...");
            try (Socket socket = server.accept()) {
                System.out.println("Viewer connected from " + socket.getRemoteSocketAddress());
                new GameServer(socket, delayMs).runGame(decks);
            }
        }
        System.out.println("Server finished.");
    }

    void runGame(List<Deck> decks) throws IOException {
        List<RegisteredPlayer> players = new ArrayList<>();
        int i = 1;
        for (Deck d : decks) {
            RegisteredPlayer rp = RegisteredPlayer.forCommander(d);
            rp.setPlayer(new LobbyPlayerAi("AI " + i + " (" + d.getName() + ")", null));
            players.add(rp);
            i++;
        }
        GameRules rules = new GameRules(GameType.Commander);
        rules.setAppliedVariants(EnumSet.of(GameType.Commander));
        Match match = new Match(rules, players, "Bridge game");
        Game game = match.createGame();
        game.setNoGUIUser();

        // First message: tells the viewer who we are and which protocol version we speak.
        JsonObject hello = new JsonObject();
        hello.addProperty("type", "hello");
        hello.addProperty("protocolVersion", PROTOCOL_VERSION);
        hello.addProperty("gameType", "Commander");
        send(hello);

        // Ask Forge to tell us about every game event (card tapped, life changed, ...).
        game.subscribeToEvents(new EventListener(game));

        match.startGame(game); // plays the whole game; our listener fires along the way

        // Final message with the result.
        send(StateJson.snapshot(game.getView()));
        JsonObject over = new JsonObject();
        over.addProperty("type", "gameOver");
        over.addProperty("draw", game.getOutcome().isDraw());
        over.addProperty("winner", game.getOutcome().isDraw() ? "" : game.getOutcome().getWinningLobbyPlayer().getName());
        over.addProperty("turns", game.getPhaseHandler().getTurn());
        send(over);
        System.out.println("Game over. Sent " + messagesSent + " messages.");
    }

    /** Receives Forge's game events. Guava's EventBus calls onEvent() for each one. */
    private class EventListener {
        private final Game game;
        EventListener(Game game) { this.game = game; }

        @Subscribe
        public void onEvent(GameEvent ev) {
            try {
                // 1) A short "event" message saying WHAT happened (useful for animations/sounds later)
                JsonObject e = new JsonObject();
                e.addProperty("type", "event");
                e.addProperty("event", ev.getClass().getSimpleName().replace("GameEvent", ""));
                e.addProperty("description", String.valueOf(ev));
                send(e);
                // 2) A full snapshot of the board AFTER it happened (what to draw)
                send(StateJson.snapshot(game.getView()));
                if (delayMs > 0) Thread.sleep(delayMs);
            } catch (IOException ex) {
                // The viewer disconnected. Stop the game rather than play to an empty room.
                throw new RuntimeException("Viewer disconnected", ex);
            } catch (InterruptedException ignored) {
                Thread.currentThread().interrupt();
            }
        }
    }

    /** Sends one message as a single line of JSON. */
    private synchronized void send(JsonObject msg) throws IOException {
        out.write(msg.toString());
        out.write('\n');
        out.flush();
        messagesSent++;
    }
}
