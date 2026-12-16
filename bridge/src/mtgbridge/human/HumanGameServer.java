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

    /** Names this game (sent in every hello): a saved seat from an older game doesn't match a newer one. */
    static final String GAME_ID = java.util.UUID.randomUUID().toString();
    /** Once the game has begun, it outlives the screen that started it (see exitWhenParentDies). */
    static volatile boolean gameStarted;
    /** The server stops once no player screen has been connected for this long (nobody came back). */
    static final long NOBODY_HERE_STOP_MS = 10 * 60_000;

    /**
     * When Unity starts this server it passes its own process id. If Unity exits or crashes without
     * stopping us before the game begins, we exit too, so no orphaned Java process keeps running (and holding the port).
     * Once the game has begun it keeps going: the host can restart and rejoin, and the other players keep their game.
     * The server then stops by itself when the game ends or nobody has been connected for {@link #NOBODY_HERE_STOP_MS}.
     */
    static void exitWhenParentDies(long parentPid) {
        java.util.Optional<ProcessHandle> parent = ProcessHandle.of(parentPid);
        if (parent.isEmpty()) {
            System.out.println("Parent process " + parentPid + " is not running. Exiting.");
            System.exit(2);
        }
        parent.get().onExit().thenRun(() -> {
            if (gameStarted) {
                System.out.println("Parent process " + parentPid + " exited. The game goes on: its players can rejoin.");
                return;
            }
            System.out.println("Parent process " + parentPid + " exited. Stopping the server.");
            System.exit(3);
        });
    }

    /** Presence messages go out one at a time on their own thread (never while a seat holds its own lock). */
    static final java.util.concurrent.ExecutorService PRESENCE = java.util.concurrent.Executors.newSingleThreadExecutor(r -> {
        Thread t = new Thread(r, "presence");
        t.setDaemon(true);
        return t;
    });

    /**
     * Tells every screen who is away: {"type":"presence","you":N,"canConcedeAway":bool,"seats":[{seat,name,connected,
     * conceded,awaySeconds}]}. Seats are numbered like the rejoin seats (1 = the first human seat = the host's).
     */
    static void sendPresence(List<ClientConnection> clients) {
        long now = System.currentTimeMillis();
        com.google.gson.JsonArray seats = new com.google.gson.JsonArray();
        for (int k = 0; k < clients.size(); k++) {
            ClientConnection c = clients.get(k);
            JsonObject o = new JsonObject();
            o.addProperty("seat", k + 1);
            o.addProperty("name", c.name != null ? c.name : "Player " + (k + 1));
            o.addProperty("connected", c.isOpen());
            o.addProperty("conceded", c.isConceded());
            long since = c.awaySince();
            o.addProperty("awaySeconds", since == 0 ? 0 : (now - since) / 1000);
            seats.add(o);
        }
        for (int k = 0; k < clients.size(); k++) {
            ClientConnection c = clients.get(k);
            if (!c.isOpen()) continue;
            JsonObject m = new JsonObject();
            m.addProperty("type", "presence");
            m.addProperty("you", k + 1);
            m.addProperty("canConcedeAway", mayConcedeAway(clients, k));
            m.add("seats", seats);
            c.send(m);
        }
    }

    /**
     * Who may concede an away player's seat: the host (the first human seat), or anyone who is here while the host
     * is away too (otherwise a crashed host would leave the game stuck).
     */
    static boolean mayConcedeAway(List<ClientConnection> clients, int k) {
        if (!clients.get(k).isOpen()) return false;
        return k == 0 || !clients.get(0).isOpen();
    }

    /** A screen asked to concede seat {@code seat} for its away player. Checked here; the screen only asks. */
    static void concedeFor(List<ClientConnection> clients, int requester, int seat) {
        if (seat < 1 || seat > clients.size() || seat - 1 == requester) return;
        if (!mayConcedeAway(clients, requester)) {
            System.out.println("Seat " + (requester + 1) + " may not concede for others; ignored");
            return;
        }
        ClientConnection away = clients.get(seat - 1);
        if (away.concedeWhileAway()) System.out.println("Seat " + (requester + 1) + " conceded seat " + seat + " for its away player");
    }

    /**
     * During the game, a screen that dropped can come back: it connects and first sends
     * {"type":"rejoin","seat":N,"token":"..."} (token from its hello). Anything else is turned away.
     */
    static void acceptRejoins(ServerSocket server, List<ClientConnection> clients, List<JsonObject> hellos) {
        Thread t = new Thread(() -> {
            while (!server.isClosed()) {
                try {
                    Socket s = server.accept();
                    s.setSoTimeout(10_000);
                    String line = new java.io.BufferedReader(new java.io.InputStreamReader(s.getInputStream(), java.nio.charset.StandardCharsets.UTF_8)).readLine();
                    s.setSoTimeout(0);
                    JsonObject m = line == null ? null : com.google.gson.JsonParser.parseString(line).getAsJsonObject();
                    // The token (from this seat's hello) says which seat it is.
                    int seat = -1;
                    if (m != null && "rejoin".equals(m.has("type") ? m.get("type").getAsString() : "") && m.has("token"))
                        for (int k = 0; k < clients.size(); k++)
                            if (clients.get(k).token.equals(m.get("token").getAsString())) seat = k + 1;
                    if (seat > 0) {
                        clients.get(seat - 1).attach(s, hellos.get(seat - 1));
                    } else {
                        s.getOutputStream().write("{\"type\":\"error\",\"title\":\"Game in progress\",\"message\":\"This game has started; only its players can rejoin.\"}\n".getBytes(java.nio.charset.StandardCharsets.UTF_8));
                        s.close();
                    }
                } catch (Exception e) {
                    if (!server.isClosed()) System.out.println("Rejoin attempt failed: " + e.getMessage());
                }
            }
        }, "rejoin-acceptor");
        t.setDaemon(true);
        t.start();
    }

    public static void main(String[] args) throws Exception {
        if (java.util.Arrays.stream(args).anyMatch(arg -> arg.equals(OfflineStandardLoopback.FLAG)
                || arg.startsWith(OfflineStandardLoopback.FLAG + "="))) {
            System.exit(OfflineStandardLoopback.run(args));
            return;
        }
        String assets = null, config = null, bind = null, code = null;
        int port = 7777, humans = 1;
        List<String> deckFiles = new ArrayList<>();
        for (int i = 0; i < args.length; i++) {
            switch (args[i]) {
                case "--port" -> port = Integer.parseInt(args[++i]);
                case "--humans" -> humans = Integer.parseInt(args[++i]);
                case "--config" -> config = args[++i];
                case "--bind" -> bind = args[++i];   // e.g. 0.0.0.0 to accept players from other computers
                case "--code" -> code = args[++i];   // join code remote players must send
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
            //  - load each card script when it is first needed (Forge desktop option): ~12 s faster start
            prefs.setPref(ForgePreferences.FPref.LOAD_CARD_SCRIPTS_LAZILY, true);
            return null;
        });
        CustomContent.loadCustomCards("content/custom_cards");
        // Forge Adventure's own item and boss cards (campaign equipment that sits in the command zone)
        File adventureCards = new File(assets, "res/adventure/common/custom_cards");
        if (adventureCards.isDirectory()) CustomContent.loadCustomCards(adventureCards.getPath());
        System.out.printf("Forge model ready in %.1f s%n", (System.currentTimeMillis() - t0) / 1000.0);

        // 2) Wait for the human players' screens to connect (localhost only for now)
        List<ClientConnection> clients = new ArrayList<>();
        List<GameSetup.Seat> humanSeats = setup.seats.stream().filter(x -> x.human).toList();
        Map<GameSetup.Seat, JsonObject> joins = new LinkedHashMap<>();
        InetAddress address = bind == null ? InetAddress.getLoopbackAddress() : InetAddress.getByName(bind);
        // Stays open for the whole game: screens that drop can rejoin their seat (see acceptRejoins).
        ServerSocket server = new ServerSocket(port, humans, address);
        List<JsonObject> hellos = new ArrayList<>();
        Map<GameSetup.Seat, ClientConnection> bySeat = new LinkedHashMap<>();
        Map<GameSetup.Seat, JsonObject> helloBySeat = new LinkedHashMap<>();
        boolean claims = humanSeats.stream().anyMatch(x -> x.claim != null);
        // An online game (a join code, not a Campaign fight): players come and go in a lobby, pick decks there and say
        // ready; the game starts when the table is full and everyone is ready, or when the host starts it (see runLobby).
        final boolean lobby = code != null && !claims;
        System.out.println("READY - waiting for " + humans + " player screen(s) on " + address.getHostAddress() + ":" + port + " ...");
        if (lobby) {
            runLobby(server, code, setup, bySeat, helloBySeat, joins);
        } else {
            for (int i = 0; i < humans; i++) {
                Socket s = server.accept();
                ClientConnection c = new ClientConnection(s, "seat" + (i + 1));
                JsonObject hello = hello(setup, i + 1, c);
                // Seats fill in connection order, unless the join claims one (Campaign: each hero's own seat).
                GameSetup.Seat seat = humanSeats.stream().filter(x -> !bySeat.containsKey(x)).findFirst().orElse(null);
                if (code != null || seat.deck == null || claims) {
                    // Remote seats send {"type":"join","name":..,"deckText":..,"code":..}; a wrong code is turned away.
                    JsonObject join = c.joined.get(120, java.util.concurrent.TimeUnit.SECONDS);
                    String sent = join == null || !join.has("code") ? null : join.get("code").getAsString();
                    if (join != null && claims) {
                        String claim = join.has("claim") ? join.get("claim").getAsString() : "";
                        seat = humanSeats.stream().filter(x -> claim.equals(x.claim) && !bySeat.containsKey(x)).findFirst().orElse(null);
                    }
                    if (join == null || seat == null || (code != null && !code.equalsIgnoreCase(sent)) || (seat.deck == null && !join.has("deckText"))) {
                        refuse(c, s, join == null ? "No join message." : seat == null ? "That seat isn't in this game." : "Wrong join code or no deck.");
                        i--; // the seat is still free
                        continue;
                    }
                    joins.put(seat, join);
                }
                bySeat.put(seat, c);
                helloBySeat.put(seat, hello);
                System.out.println("Player screen " + (i + 1) + " connected");
            }
        }

        // The seats being played (the lobby drops seats nobody took).
        for (GameSetup.Seat seat : setup.seats) {
            if (!seat.human) continue;
            clients.add(bySeat.get(seat));
            hellos.add(helloBySeat.get(seat));
        }

        // 3) Decks: from files, or from the remote player's join message. Forge reports unknown cards.
        List<Deck> decks = new ArrayList<>();
        com.google.gson.JsonArray deckReports = new com.google.gson.JsonArray();
        for (GameSetup.Seat seat : setup.seats) {
            JsonObject join = joins.get(seat);
            List<String> problems = new ArrayList<>();
            Deck d = seat.deck != null
                    ? DeckText.read(new File(seat.deck), problems, !setup.isCampaign())
                    : DeckText.read(join.has("name") ? join.get("name").getAsString() : "Remote deck",
                                    List.of(join.get("deckText").getAsString().split("\\r?\\n")), problems);
            for (String p : problems) System.out.println("Deck '" + (seat.deck != null ? seat.deck : "remote") + "': " + p);
            if (d == null) {
                JsonObject err = new JsonObject();
                err.addProperty("type", "error");
                err.addProperty("title", "Deck problem");
                err.addProperty("message", String.join(" ", problems));
                for (ClientConnection c : clients) c.send(err);
                Thread.sleep(500);
                System.exit(1);
            }
            if (join != null && join.has("name") && seat.name == null) seat.name = join.get("name").getAsString();
            decks.add(d);
            JsonObject r = new JsonObject();
            r.addProperty("name", d.getName());
            com.google.gson.JsonArray pr = new com.google.gson.JsonArray();
            problems.forEach(pr::add);
            r.add("problems", pr);
            deckReports.add(r);
        }
        JsonObject report = new JsonObject();
        report.addProperty("type", "deckReport");
        report.add("decks", deckReports);
        for (ClientConnection c : clients) c.send(report);

        // 4) Seats in setup order; human seats get the screens in the order they connected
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

        // 5) Start the match through Forge's HostedMatch (wires PlayerControllerHuman to our screens)
        // Never on a game other computers can join, except a Campaign fight whose host has Developer mode on
        // (the host's table, the host's choice; only the host's screen shows the tools).
        DevTools.enabled = setup.dev && (bind == null || setup.isCampaign());
        HostedMatch match = GuiBase.getInterface().hostMatch();
        if (DevTools.enabled && setup.board != null) {
            // Test table: Forge's start-of-game hook (as its puzzles do) puts the board in place when the first turn
            // begins, on the game thread, after the opening hands.
            String boardText = java.nio.file.Files.readString(java.nio.file.Path.of(setup.board));
            match.setStartGameHook(() -> {
                try {
                    DevTools.loadBoard(match.getGame(), boardText);
                    System.out.println("Board placed: " + setup.board);
                } catch (Exception e) {
                    System.out.println("Board could not be placed: " + e.getMessage());
                }
            });
        }
        // Presence: who is away, and conceding for an away player (the game waits for them otherwise).
        for (int k = 0; k < clients.size(); k++) {
            ClientConnection c = clients.get(k);
            final int me = k;
            int seatIndex = setup.seats.indexOf(setup.seats.stream().filter(x -> x.human).skip(k).findFirst().orElse(null));
            if (seatIndex >= 0 && seatIndex < players.size()) c.name = players.get(seatIndex).getPlayer().getName();
            c.presenceChanged = () -> PRESENCE.execute(() -> sendPresence(clients));
            c.concedeForAsked = seat -> concedeFor(clients, me, seat);
        }
        match.startMatch(setup.rules(), setup.variants(), players, guis, null);
        gameStarted = true;
        PRESENCE.execute(() -> sendPresence(clients)); // a seat may already be away
        // Coin flips and dice rolls go to every screen (animated, with sound); see FxEvents.
        Game started = null;
        for (int w = 0; w < 600 && (started = match.getGame()) == null; w++) Thread.sleep(50);
        if (started != null) {
            started.subscribeToEvents(new FxEvents(clients, started));
            for (IGuiGame gui : guis.values()) started.subscribeToEvents(gui);
        }
        acceptRejoins(server, clients, hellos);

        // 5) Wait for the game to end. Players who leave can rejoin any time until then; the server only stops early
        //    when nobody has been connected for NOBODY_HERE_STOP_MS, or every human seat was conceded while away.
        long start = System.currentTimeMillis();
        long lastSomeoneHere = start;
        Game game;
        while (true) {
            game = match.getGame();
            if (game != null && game.isGameOver()) break;
            long now = System.currentTimeMillis();
            if (clients.stream().anyMatch(ClientConnection::isOpen)) lastSomeoneHere = now;
            if (clients.stream().noneMatch(c -> c.isOpen() || c.mayReturn())) {
                System.out.println("All player screens are gone. Stopping.");
                System.exit(1);
            }
            if (now - lastSomeoneHere > NOBODY_HERE_STOP_MS) {
                System.out.println("Nobody has been connected for " + NOBODY_HERE_STOP_MS / 60_000 + " minutes. Stopping.");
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
        // Every seat's end: final life and whether it lost (Campaign carries hero HP from fight to fight).
        com.google.gson.JsonArray seatResults = new com.google.gson.JsonArray();
        List<forge.game.player.Player> registered = new ArrayList<>(game.getRegisteredPlayers());
        for (int k = 0; k < setup.seats.size() && k < registered.size(); k++) {
            GameSetup.Seat seat = setup.seats.get(k);
            forge.game.player.Player p = registered.get(k);
            JsonObject r = new JsonObject();
            if (seat.claim != null) r.addProperty("claim", seat.claim);
            r.addProperty("name", p.getName());
            r.addProperty("team", seat.team);
            r.addProperty("life", p.getLife());
            r.addProperty("lost", p.hasLost());
            seatResults.add(r);
        }
        over.add("seats", seatResults);
        for (ClientConnection c : clients) c.send(over);
        Thread.sleep(500);
        System.exit(0);
    }

    /** The first message a screen gets: protocol version, game type, its seat number, its rejoin token, the game's id
     *  and this engine's process id (the host's screen can stop a game it left, after a restart). */
    static JsonObject hello(GameSetup setup, int seat, ClientConnection c) {
        JsonObject hello = new JsonObject();
        hello.addProperty("type", "hello");
        hello.addProperty("protocolVersion", PROTOCOL_VERSION);
        hello.addProperty("gameType", setup.mode);
        hello.addProperty("seat", seat);
        hello.addProperty("token", c.token); // proves it's this seat when rejoining
        hello.addProperty("gameId", GAME_ID);
        hello.addProperty("enginePid", ProcessHandle.current().pid());
        c.send(hello);
        c.send(mtgbridge.StateJson.glossary());
        return hello;
    }

    /** Turns a screen away with a message it shows ("Could not join"). */
    static void refuse(ClientConnection c, Socket s, String why) {
        JsonObject err = new JsonObject();
        err.addProperty("type", "error");
        err.addProperty("title", "Could not join");
        err.addProperty("message", why);
        c.send(err);
        try { Thread.sleep(200); s.close(); } catch (Exception ignored) { }
    }

    /**
     * The online lobby. Players join with the code (any time until the game starts) and take the first free seat;
     * a player who leaves frees their seat for someone else; the host leaving ends it for everyone (they're told).
     * Everyone picks a deck and says ready. The game starts when every seat is taken and everyone is ready, or
     * earlier when the host presses Start (allowed once everyone present is ready and there are at least two
     * players, people or AI). Seats nobody took are dropped (an Overlord's life is recounted for the heroes playing).
     */
    static void runLobby(ServerSocket server, String code, GameSetup setup, Map<GameSetup.Seat, ClientConnection> bySeat,
                         Map<GameSetup.Seat, JsonObject> helloBySeat, Map<GameSetup.Seat, JsonObject> joins) throws Exception {
        final Object lock = new Object();
        final List<GameSetup.Seat> humanSeats = setup.seats.stream().filter(x -> x.human).toList();
        final GameSetup.Seat hostSeat = humanSeats.get(0); // the host's own screen connects first, as soon as we're READY
        final java.util.concurrent.atomic.AtomicBoolean open = new java.util.concurrent.atomic.AtomicBoolean(true);
        final java.util.concurrent.atomic.AtomicBoolean startAsked = new java.util.concurrent.atomic.AtomicBoolean(false);
        final java.util.concurrent.atomic.AtomicInteger screens = new java.util.concurrent.atomic.AtomicInteger();
        final LobbyChat<ClientConnection> chat = new LobbyChat<>(System::nanoTime);
        final Runnable broadcast = () -> {
            synchronized (lock) {
                if (!open.get()) return;
                List<LobbyUpdate> updates = lobbyUpdates(setup, humanSeats, bySeat, joins,
                        canStart(setup, humanSeats, bySeat, joins));
                for (LobbyUpdate update : updates) update.client().queueLobbyUpdate(update.message());
            }
        };

        // New screens, on their own thread (accept wakes every half second to see whether the lobby closed).
        server.setSoTimeout(500);
        Thread acceptor = new Thread(() -> {
            while (open.get() && !server.isClosed()) {
                Socket s;
                try { s = server.accept(); }
                catch (java.net.SocketTimeoutException t) { continue; }
                catch (Exception e) { continue; }
                Thread join = new Thread(() -> {
                    try {
                        s.setSoTimeout(0);
                        int n = screens.incrementAndGet();
                        ClientConnection c = new ClientConnection(s, "player" + n, true);
                        JsonObject hello = hello(setup, n, c);
                        JsonObject msg = c.joined.get(120, java.util.concurrent.TimeUnit.SECONDS);
                        String sent = msg == null || !msg.has("code") ? null : msg.get("code").getAsString();
                        String problem = null;
                        GameSetup.Seat seat = null;
                        synchronized (lock) {
                            if (msg == null) problem = "No join message.";
                            else if (!code.equalsIgnoreCase(sent)) problem = "Wrong join code.";
                            else if (!open.get()) problem = "This game has already started.";
                            else {
                                // The host's seat is for the host's own screen (on this PC); friends take the others.
                                boolean local = s.getInetAddress().isLoopbackAddress();
                                seat = local && !bySeat.containsKey(hostSeat) ? hostSeat
                                        : humanSeats.stream().filter(x -> x != hostSeat && !bySeat.containsKey(x)).findFirst().orElse(null);
                                if (seat == null) problem = "The table is full.";
                                else {
                                    bySeat.put(seat, c);
                                    helloBySeat.put(seat, hello);
                                    joins.put(seat, msg);
                                    var mailbox = chat.admit(c, setup.seats.indexOf(seat) + 1, msg.get("name"), c::isOpen);
                                    c.enableLobbyChat(mailbox, request -> {
                                        synchronized (lock) {
                                            if (open.get()) chat.receive(c, request);
                                        }
                                    });
                                }
                            }
                        }
                        if (problem != null) { refuse(c, s, problem); return; }
                        c.lobbyChanged = broadcast;
                        if (seat == hostSeat) c.startAsked = () -> startAsked.set(true);
                        System.out.println("Lobby: " + (seat == hostSeat ? "the host" : "a player") + " joined (seat " + (setup.seats.indexOf(seat) + 1) + ")");
                        broadcast.run();
                    } catch (Exception e) {
                        System.out.println("Lobby: a join failed.");
                    }
                }, "lobby-join");
                join.setDaemon(true);
                join.start();
            }
        }, "lobby-acceptor");
        acceptor.setDaemon(true);
        acceptor.start();

        System.out.println("Lobby: waiting for players to join, pick a deck and be ready ...");
        while (true) {
            boolean go = false, changed = false, hostLeft = false;
            synchronized (lock) {
                ClientConnection host = bySeat.get(hostSeat);
                if (host != null && !host.isOpen()) hostLeft = true;
                // Players who left free their seat.
                for (GameSetup.Seat seat : new ArrayList<>(bySeat.keySet())) {
                    if (seat == hostSeat || bySeat.get(seat).isOpen()) continue;
                    ClientConnection left = bySeat.remove(seat);
                    chat.remove(left);
                    left.disableLobbyChat();
                    helloBySeat.remove(seat);
                    joins.remove(seat);
                    changed = true;
                    System.out.println("Lobby: the player in seat " + (setup.seats.indexOf(seat) + 1) + " left");
                }
                boolean full = humanSeats.stream().allMatch(bySeat::containsKey);
                boolean ask = startAsked.getAndSet(false);
                if (hostLeft || canStart(setup, humanSeats, bySeat, joins) && (full || ask)) {
                    go = !hostLeft;
                    open.set(false);
                    chat.freeze();
                }
            }
            if (hostLeft) {
                System.out.println("Lobby: the host left. Stopping.");
                JsonObject err = hostLeftTerminal();
                List<ClientConnection> closing;
                synchronized (lock) { closing = List.copyOf(bySeat.values()); }
                finishLobbyWrites(closing, err);
                Thread.sleep(500);
                System.exit(0);
            }
            if (changed) broadcast.run();
            if (go) break;
            Thread.sleep(150);
        }
        acceptor.join(2000);
        server.setSoTimeout(0);

        List<ClientConnection> starting;
        synchronized (lock) {
            // Seats nobody took are dropped; the decks picked in the lobby are the ones played.
            setup.seats.removeIf(x -> x.human && !bySeat.containsKey(x));
            if ("Overlord".equals(setup.mode)) {
                long heroes = setup.seats.stream().filter(x -> x.team == 1).count();
                for (GameSetup.Seat seat : setup.seats) if (seat.team == 2 && seat.life != null) seat.life = (int) (30 * heroes);
            }
            for (Map.Entry<GameSetup.Seat, ClientConnection> e : bySeat.entrySet()) {
                ClientConnection c = e.getValue();
                if (c.lobbyDeck == null) continue;
                JsonObject join = joins.computeIfAbsent(e.getKey(), k -> new JsonObject());
                join.add("deckText", c.lobbyDeck.get("deckText"));
                e.getKey().deck = null;
            }
            starting = List.copyOf(bySeat.values());
        }
        // A frame already on a client's writer precedes this; every pending chat/snapshot is invalidated.
        JsonObject go = new JsonObject();
        go.addProperty("type", "lobbyStart");
        finishLobbyWrites(starting, go);
        System.out.println("Lobby: starting with " + starting.size() + " player(s)");
    }

    static JsonObject hostLeftTerminal() {
        JsonObject err = new JsonObject();
        err.addProperty("type", "error");
        err.addProperty("title", "The host left");
        err.addProperty("message", "The host closed the lobby.");
        err.addProperty("lobbyClosed", true);
        return err;
    }

    // Queue every terminal first so a stalled screen cannot delay another screen's start. A single
    // short deadline reserves wire order for healthy screens without entering any socket writer monitor.
    static void finishLobbyWrites(List<ClientConnection> screens, JsonObject terminal) {
        finishLobbyWrites(screens, terminal, 750);
    }

    static void finishLobbyWrites(List<ClientConnection> screens, JsonObject terminal, long waitMillis) {
        final var clock = java.util.concurrent.TimeUnit.NANOSECONDS;
        var completions = screens.stream().map(c -> c.queueLobbyTerminal(terminal)).toList();
        long limit = System.nanoTime() + java.util.concurrent.TimeUnit.MILLISECONDS.toNanos(waitMillis);
        boolean interrupted = false;
        for (int i = 0; i < screens.size(); i++) {
            var done = completions.get(i);
            boolean delivered = false;
            try {
                long remaining = limit - System.nanoTime();
                delivered = done.isDone() ? done.getNow(false) : remaining > 0 && done.get(remaining, clock);
            } catch (InterruptedException stop) {
                interrupted = true;
            } catch (java.util.concurrent.ExecutionException | java.util.concurrent.TimeoutException failed) {
                // The old invite socket, not its seat identity, is retired below.
            }
            screens.get(i).completeLobbyHandoff(delivered);
        }
        if (interrupted) Thread.currentThread().interrupt();
    }

    /** Everyone present has a deck and is ready, the host is here, and there are at least two players (people or AI). */
    static boolean canStart(GameSetup setup, List<GameSetup.Seat> humanSeats, Map<GameSetup.Seat, ClientConnection> bySeat,
                            Map<GameSetup.Seat, JsonObject> joins) {
        if (humanSeats.isEmpty() || !bySeat.containsKey(humanSeats.get(0))) return false;
        int present = 0;
        for (GameSetup.Seat seat : humanSeats) {
            ClientConnection c = bySeat.get(seat);
            if (c == null) continue;
            if (!c.isOpen() || !c.ready || lobbyDeckText(seat, c, joins.get(seat)) == null) return false;
            present++;
        }
        long ai = setup.seats.stream().filter(x -> !x.human).count();
        return present + ai >= 2;
    }

    /** The deck text a lobby seat would play: picked in the lobby, else sent with the join, else its deck file. */
    static String lobbyDeckText(GameSetup.Seat seat, ClientConnection c, JsonObject join) {
        if (c != null && c.lobbyDeck != null && c.lobbyDeck.has("deckText")) return c.lobbyDeck.get("deckText").getAsString();
        if (join != null && join.has("deckText")) return join.get("deckText").getAsString();
        return seat.deck;
    }

    private record LobbyUpdate(ClientConnection client, JsonObject message) { }

    /** Prepare the existing lobby snapshot while its state is locked. No network write here. */
    private static List<LobbyUpdate> lobbyUpdates(GameSetup setup, List<GameSetup.Seat> humanSeats,
            Map<GameSetup.Seat, ClientConnection> bySeat, Map<GameSetup.Seat, JsonObject> joins, boolean canStart) {
        com.google.gson.JsonArray seats = new com.google.gson.JsonArray();
        int n = 0;
        for (GameSetup.Seat seat : setup.seats) {
            n++;
            JsonObject o = new JsonObject();
            o.addProperty("seat", n);
            ClientConnection c = bySeat.get(seat);
            JsonObject join = joins.get(seat);
            if (!seat.human) {
                o.addProperty("ai", true);
                o.addProperty("name", seat.name != null ? seat.name : "AI");
                if (seat.deck != null) o.addProperty("deckName", new File(seat.deck).getName().replaceFirst("\\.[^.]+$", ""));
                o.addProperty("ready", true);
            } else {
                o.addProperty("connected", c != null && c.isOpen());
                o.addProperty("name", join != null && join.has("name") ? join.get("name").getAsString() : c == null ? "Waiting for a player" : "Player " + n);
                JsonObject picked = c == null ? null : c.lobbyDeck;
                if (picked != null) {
                    if (picked.has("deckName")) o.add("deckName", picked.get("deckName"));
                    if (picked.has("bracket") && picked.get("bracket").isJsonPrimitive()
                            && picked.get("bracket").getAsString().matches("[1-5]"))
                        o.addProperty("bracket", picked.get("bracket").getAsInt());
                    if (picked.has("commander")) o.add("commander", picked.get("commander"));
                } else if (join != null && join.has("deckText")) o.addProperty("deckName", "Their deck");
                else if (seat.deck != null && c != null) o.addProperty("deckName", new File(seat.deck).getName().replaceFirst("\\.[^.]+$", ""));
                o.addProperty("ready", c != null && c.ready);
            }
            seats.add(o);
        }
        List<LobbyUpdate> updates = new ArrayList<>();
        for (GameSetup.Seat seat : humanSeats) {
            ClientConnection c = bySeat.get(seat);
            if (c == null) continue;
            JsonObject m = new JsonObject();
            m.addProperty("type", "lobby");
            m.addProperty("chatVersion", LobbyChat.VERSION);
            m.addProperty("mode", setup.mode);
            m.add("seats", seats);
            m.addProperty("you", setup.seats.indexOf(seat) + 1); // your seat number
            m.addProperty("canStart", canStart); // the host may start now (everyone present is ready)
            updates.add(new LobbyUpdate(c, m));
        }
        return updates;
    }
}
