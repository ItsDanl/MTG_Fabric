package mtgbridge.human;

import com.google.gson.JsonObject;
import forge.ai.LobbyPlayerAi;
import forge.deck.Deck;
import forge.game.Game;
import forge.game.GameRules;
import forge.game.GameType;
import forge.game.player.RegisteredPlayer;
import forge.gamemodes.match.HostedMatch;
import forge.gui.GuiBase;
import forge.gui.interfaces.IGuiGame;
import forge.localinstance.properties.ForgePreferences;
import forge.model.FModel;
import forge.player.LobbyPlayerHuman;
import mtgbridge.CustomContent;
import mtgbridge.DeckText;

import java.io.File;
import java.net.InetAddress;
import java.net.ServerSocket;
import java.net.Socket;
import java.util.ArrayList;
import java.util.EnumSet;
import java.util.LinkedHashMap;
import java.util.List;
import java.util.Map;

/**
 * STEP 2b (Option B): a Commander game where some seats are HUMANS playing through a JSON screen
 * (Unity, or tools/scripted_human.py) using Forge's own human controller, and the rest are AI.
 *
 * Usage:
 *   java mtgbridge.human.HumanGameServer <forge-gui-folder> [--port 7777] [--humans 1] <deck1.txt> <deck2.txt> ...
 * The first N decks belong to the N human seats (in the order they connect); the rest are AI.
 */
public class HumanGameServer {

    public static final int PROTOCOL_VERSION = 2;

    /**
     * When Unity starts this server it passes its own process id. If Unity exits or crashes without
     * stopping us, we notice here and exit too, so no orphaned Java process keeps running (and holding the port).
     */
    static void exitWhenParentDies(long parentPid) {
        java.util.Optional<ProcessHandle> parent = ProcessHandle.of(parentPid);
        if (parent.isEmpty()) {
            System.out.println("Parent process " + parentPid + " is not running. Exiting.");
            System.exit(2);
        }
        parent.get().onExit().thenRun(() -> {
            System.out.println("Parent process " + parentPid + " exited. Stopping the server.");
            System.exit(3);
        });
    }

    public static void main(String[] args) throws Exception {
        String assets = null, config = null;
        int port = 7777, humans = 1;
        List<String> deckFiles = new ArrayList<>();
        for (int i = 0; i < args.length; i++) {
            switch (args[i]) {
                case "--port" -> port = Integer.parseInt(args[++i]);
                case "--humans" -> humans = Integer.parseInt(args[++i]);
                case "--config" -> config = args[++i];
                case "--parent-pid" -> exitWhenParentDies(Long.parseLong(args[++i]));
                default -> { if (assets == null) assets = args[i]; else deckFiles.add(args[i]); }
            }
        }
        if (assets == null || (config == null && (deckFiles.size() < 2 || humans > deckFiles.size()))) {
            System.out.println("Usage: HumanGameServer <forge-gui-folder> [--port 7777] [--parent-pid <pid>]");
            System.out.println("         (--config game.json | [--humans 1] <deck1.txt> <deck2.txt> ...)");
            return;
        }
        GameSetup setup = config != null ? GameSetup.fromJson(new File(config)) : GameSetup.fromArgs(deckFiles, humans);
        humans = setup.humanCount();

        // 1) Start Forge's full model: card database, preferences, AI, etc. (the same startup Forge desktop uses)
        GuiBase.setInterface(new HeadlessGuiBase(assets));
        long t0 = System.currentTimeMillis();
        FModel.initialize(null, prefs -> {
            // Arena-style hints, sent to the screen in "selection" messages:
            //  - which cards can be played/activated right now (actionableCardIds)
            //  - during payment, which lands "Auto" would tap (listed twice = stronger highlight)
            prefs.setPref(ForgePreferences.FPref.UI_SHOW_ACTIONABLE_HIGHLIGHTS, true);
            prefs.setPref(ForgePreferences.FPref.UI_SHOW_AUTOTAP_PREVIEW, true);
            //  - Arena-style: pass priority automatically when the player has nothing they could do
            prefs.setPref(ForgePreferences.FPref.YIELD_AUTO_PASS_NO_ACTIONS, true);
            return null;
        });
        CustomContent.loadCustomCards("content/custom_cards");
        System.out.printf("Forge model ready in %.1f s%n", (System.currentTimeMillis() - t0) / 1000.0);

        List<Deck> decks = new ArrayList<>();
        com.google.gson.JsonArray deckReports = new com.google.gson.JsonArray();
        for (GameSetup.Seat seat : setup.seats) {
            String f = seat.deck;
            List<String> problems = new ArrayList<>();
            Deck d = DeckText.read(new File(f), problems);
            for (String p : problems) System.out.println("Deck '" + f + "': " + p);
            if (d == null) return;
            decks.add(d);
            JsonObject r = new JsonObject();
            r.addProperty("name", d.getName());
            com.google.gson.JsonArray pr = new com.google.gson.JsonArray();
            problems.forEach(pr::add);
            r.add("problems", pr);
            deckReports.add(r);
        }

        // 2) Wait for the human players' screens to connect (localhost only for now)
        List<ClientConnection> clients = new ArrayList<>();
        try (ServerSocket server = new ServerSocket(port, humans, InetAddress.getLoopbackAddress())) {
            System.out.println("READY - waiting for " + humans + " player screen(s) on localhost:" + port + " ...");
            for (int i = 0; i < humans; i++) {
                Socket s = server.accept();
                ClientConnection c = new ClientConnection(s, "seat" + (i + 1));
                JsonObject hello = new JsonObject();
                hello.addProperty("type", "hello");
                hello.addProperty("protocolVersion", PROTOCOL_VERSION);
                hello.addProperty("gameType", setup.mode);
                hello.addProperty("seat", i + 1);
                c.send(hello);
                JsonObject report = new JsonObject();
                report.addProperty("type", "deckReport");
                report.add("decks", deckReports);
                c.send(report);
                clients.add(c);
                System.out.println("Player screen " + (i + 1) + " connected");
            }
        }

        // 3) Seats in setup order; human seats get the screens in the order they connected
        List<RegisteredPlayer> players = new ArrayList<>();
        Map<RegisteredPlayer, IGuiGame> guis = new LinkedHashMap<>();
        int nextScreen = 0;
        for (int i = 0; i < decks.size(); i++) {
            GameSetup.Seat seat = setup.seats.get(i);
            RegisteredPlayer rp = setup.register(seat, decks.get(i));
            String label = " (" + decks.get(i).getName() + ")";
            if (seat.human) {
                rp.setPlayer(new LobbyPlayerHuman(seat.name != null ? seat.name : "Player " + (i + 1) + label));
                guis.put(rp, new JsonGuiGame(clients.get(nextScreen++)));
            } else {
                rp.setPlayer(new LobbyPlayerAi(seat.name != null ? seat.name : "AI " + (i + 1) + label, null));
            }
            players.add(rp);
        }

        // 4) Start the match through Forge's HostedMatch (wires PlayerControllerHuman to our screens)
        HostedMatch match = GuiBase.getInterface().hostMatch();
        match.startMatch(setup.rules(), setup.variants(), players, guis, null);

        // 5) Wait for the game to end (or every human screen to disconnect)
        long start = System.currentTimeMillis();
        Game game;
        while (true) {
            game = match.getGame();
            if (game != null && game.isGameOver()) break;
            if (clients.stream().noneMatch(ClientConnection::isOpen)) {
                System.out.println("All player screens disconnected. Stopping.");
                System.exit(1);
            }
            Thread.sleep(200);
        }
        String winner = game.getOutcome().isDraw() ? "" : game.getOutcome().getWinningLobbyPlayer().getName();
        System.out.printf("GAME OVER: %s after %d turns, %.1f s%n", winner.isEmpty() ? "draw" : winner + " won",
                game.getPhaseHandler().getTurn(), (System.currentTimeMillis() - start) / 1000.0);
        JsonObject over = new JsonObject();
        over.addProperty("type", "gameOver");
        over.addProperty("draw", game.getOutcome().isDraw());
        over.addProperty("winner", winner);
        over.addProperty("turns", game.getPhaseHandler().getTurn());
        for (ClientConnection c : clients) c.send(over);
        Thread.sleep(500);
        System.exit(0);
    }
}
