package mtgbridge.human;

import com.google.gson.JsonArray;
import com.google.gson.JsonObject;

import java.io.File;
import java.net.ServerSocket;
import java.net.Socket;
import java.net.SocketTimeoutException;
import java.util.ArrayDeque;
import java.util.ArrayList;
import java.util.Deque;
import java.util.LinkedHashMap;
import java.util.List;
import java.util.HashSet;
import java.util.Map;
import java.util.Set;
import java.util.concurrent.ExecutorService;
import java.util.concurrent.Executors;
import java.util.concurrent.LinkedBlockingQueue;
import java.util.concurrent.TimeUnit;
import java.util.concurrent.atomic.AtomicInteger;

/**
 * The table before an online game. Players join with the code (any time until the game starts) and take the first
 * free seat; a player who leaves frees theirs; the host leaving ends the lobby for everyone (they're told).
 * Everyone picks a deck, which is checked with Forge's Commander rules, and says ready. The host can give an open
 * seat to the computer, close it, open it again, or remove a player.
 *
 * The game starts when every open seat is taken and everyone is ready, or earlier when the host presses Start
 * (allowed once everyone present is ready and there are at least two players, people or AI). Seats nobody took are
 * dropped (an Overlord's life is recounted for the heroes playing).
 *
 * ONE THREAD: sockets and the deck checker never touch the table themselves. They put what happened in
 * {@link #events}, and {@link #run} handles one at a time, so no two changes can ever overlap.
 */
final class Lobby {

    /** Checks a deck: the problems that stop it from being played (none = playable). Runs on its own thread. */
    interface DeckRules { List<String> problems(String deckText); }

    enum DeckState { NONE, CHECKING, OK, PROBLEM }

    static final int MAX_DECK = 256 * 1024, MAX_CHAT = 300, CHAT_KEPT = 50, CHAT_BURST = 8;
    static final long CHAT_BURST_MS = 10_000;

    /** One seat at the table. Exactly one of: a player's screen, an AI, open, or closed. */
    static final class Place {
        final GameSetup.Seat seat;
        final boolean boss;      // the Overlord: always the computer
        ClientConnection client; // null: nobody here
        JsonObject hello, join;
        String name;
        PlayerProfile profile;
        JsonObject deck;         // the last lobbyDeck message (or an AI's deck, sent by the host)
        DeckState deckState = DeckState.NONE;
        boolean ready, closed;
        final Deque<Long> chatTimes = new ArrayDeque<>();

        Place(GameSetup.Seat seat, boolean boss) { this.seat = seat; this.boss = boss; }

        boolean open() { return seat.human && client == null && !closed; }

        void clear() {
            client = null; hello = null; join = null; name = null; profile = null; deck = null;
            deckState = DeckState.NONE; ready = false; chatTimes.clear();
        }
    }

    private final GameSetup setup;
    private final String code;
    private final DeckRules rules;
    final List<Place> places = new ArrayList<>();
    private final Place host;
    private final Deque<JsonObject> chat = new ArrayDeque<>();
    private final LinkedBlockingQueue<Runnable> events = new LinkedBlockingQueue<>();
    private final ExecutorService checker = Executors.newSingleThreadExecutor(r -> daemon(r, "lobby-deck-check"));
    // Friends (see docs/PROTOCOL.md): secrets the host's friends made up for the host, so they can find this table.
    private Set<String> friends = Set.of(), invited = Set.of();
    private boolean startAsked;
    private volatile boolean over;

    Lobby(GameSetup setup, String code, DeckRules rules) {
        this.setup = setup;
        this.code = code;
        this.rules = rules;
        for (GameSetup.Seat s : setup.seats)
            places.add(new Place(s, "Overlord".equals(setup.mode) && s.team == 2));
        // The host's own screen connects first, as soon as we're READY.
        host = places.stream().filter(p -> p.seat.human).findFirst().orElseThrow();
    }

    private static Thread daemon(Runnable r, String name) {
        Thread t = new Thread(r, name);
        t.setDaemon(true);
        return t;
    }

    // ---- The loop ------------------------------------------------------------------------------------------------

    /** Runs the lobby until the game may start. Returns false if the host left (everyone was told). */
    boolean run(ServerSocket server) throws Exception {
        server.setSoTimeout(500); // accept wakes every half second to see whether the lobby is over
        Thread acceptor = daemon(() -> accept(server), "lobby-acceptor");
        acceptor.start();
        System.out.println("Lobby: waiting for players to join, pick a deck and be ready ...");
        boolean started = false;
        try {
            while (true) {
                Runnable event = events.poll(150, TimeUnit.MILLISECONDS);
                if (event != null) event.run();
                if (host.client != null && !host.client.isOpen()) break;
                dropLeavers();
                boolean ask = startAsked;
                startAsked = false;
                if (canStart() && (ask || places.stream().noneMatch(Place::open))) { started = true; break; }
            }
        } finally {
            over = true;
            checker.shutdownNow();
        }
        acceptor.join(2000);
        server.setSoTimeout(0);
        for (Runnable late; (late = events.poll()) != null; ) late.run(); // a join that just missed it is turned away
        if (started) System.out.println("Lobby: starting with " + present() + " player(s)");
        else sayHostLeft();
        return started;
    }

    private void accept(ServerSocket server) {
        AtomicInteger screens = new AtomicInteger();
        while (!over && !server.isClosed()) {
            Socket s;
            try { s = server.accept(); }
            catch (SocketTimeoutException t) { continue; }
            catch (Exception e) { continue; }
            // Each new screen says hello on its own thread, so a silent one never holds up the others.
            daemon(() -> {
                try {
                    s.setSoTimeout(0);
                    int n = screens.incrementAndGet();
                    ClientConnection c = new ClientConnection(s, "player" + n);
                    JsonObject hello = HumanGameServer.hello(setup, n, c);
                    JsonObject join = c.joined.get(120, TimeUnit.SECONDS);
                    if (over) HumanGameServer.refuse(c, s, "This game has already started.");
                    else post(() -> join(c, s, hello, join));
                } catch (Exception e) {
                    System.out.println("Lobby: a join failed");
                    try { s.close(); } catch (Exception ignored) { }
                }
            }, "lobby-join").start();
        }
    }

    private void post(Runnable event) { events.add(event); }

    private void turnAway(ClientConnection c, Socket s, String why) {
        daemon(() -> HumanGameServer.refuse(c, s, why), "lobby-refuse").start(); // it waits a moment before closing
    }

    // ---- What players do -----------------------------------------------------------------------------------------

    void join(ClientConnection c, Socket s, JsonObject hello, JsonObject join) {
        if (join == null) { turnAway(c, s, "No join message."); return; }
        if (PlayerProfile.string(join, "type").equals("look")) { look(c, s, join); return; }
        if (!code.equalsIgnoreCase(PlayerProfile.string(join, "code"))) { turnAway(c, s, "Wrong join code."); return; }
        if (over) { turnAway(c, s, "This game has already started."); return; }
        // The host's seat is for the host's own screen (on this PC); friends take the others.
        Place p = s.getInetAddress().isLoopbackAddress() && host.client == null ? host
                : places.stream().filter(x -> x != host && x.open()).findFirst().orElse(null);
        if (p == null) { turnAway(c, s, "The table is full."); return; }
        p.clear();
        p.client = c;
        p.hello = hello;
        p.join = join;
        p.name = PlayerProfile.text(PlayerProfile.string(join, "name"), PlayerProfile.MAX_NAME);
        if (p.name.isEmpty()) p.name = "Player " + number(p);
        p.profile = PlayerProfile.from(join);
        System.out.println("Lobby: " + (p == host ? "the host" : "a player") + " joined (seat " + number(p) + ")");
        for (JsonObject line : chat) c.send(line); // what was said before you came
        if (join.has("deckText")) pickDeck(p, join);
        else if (p.seat.deck != null) p.deckState = DeckState.OK; // the host's own launch deck, checked by the menu
        note("joined", p.name, p);
        c.setLobbyHandler(msg -> post(() -> { if (p.client == c && !over) receive(p, msg); }));
        broadcast();
    }

    /**
     * Someone asks who is here before joining: with the code (they clicked an invite) or as a friend of the host, whose
     * game asks now and then while it is in the menu. A friend learns the code only once the host invites them.
     */
    private void look(ClientConnection c, Socket s, JsonObject ask) {
        String friend = PlayerProfile.string(ask, "friend");
        boolean known = !friend.isEmpty() && friends.contains(friend), hasCode = code.equalsIgnoreCase(PlayerProfile.string(ask, "code"));
        if (host.client == null || !known && !hasCode) { turnAway(c, s, "This invite is no longer valid."); return; }
        if (known) {
            JsonObject seen = new JsonObject();
            seen.addProperty("type", "lobbyFriendSeen");
            seen.addProperty("key", friend);
            host.client.send(seen);
        }
        JsonObject m = new JsonObject();
        m.addProperty("type", "table");
        m.addProperty("mode", setup.mode);
        m.addProperty("name", host.name);
        if (host.profile != null) m.add("profile", host.profile.wire());
        m.addProperty("open", places.stream().filter(p -> p != host && p.open()).count());
        boolean welcome = hasCode || invited.contains(friend);
        m.addProperty("invited", welcome);
        if (welcome) m.addProperty("code", code);
        c.send(m);
        c.close();
    }

    /** A friend's secret: long enough that nobody guesses it. */
    private static boolean isKey(String s) { return s.matches("[A-Za-z0-9]{20,64}"); }

    private static Set<String> keys(JsonObject msg, String field) {
        Set<String> found = new HashSet<>();
        if (msg.has(field) && msg.get(field).isJsonArray())
            for (var e : msg.getAsJsonArray(field))
                if (e.isJsonPrimitive() && isKey(e.getAsString()) && found.size() < 200) found.add(e.getAsString());
        return found;
    }

    void receive(Place p, JsonObject msg) {
        switch (PlayerProfile.string(msg, "type")) {
            case "lobbyDeck" -> { pickDeck(p, msg); broadcast(); }
            case "lobbyProfile" -> {
                p.profile = PlayerProfile.from(msg);
                String name = PlayerProfile.text(PlayerProfile.string(msg, "name"), PlayerProfile.MAX_NAME);
                if (!name.isEmpty()) p.name = name;
                broadcast();
            }
            case "ready" -> {
                // Ready may arrive while the deck is still being checked: it counts once the deck passes.
                p.ready = isTrue(msg, "ready") && (p.deckState == DeckState.OK || p.deckState == DeckState.CHECKING);
                broadcast();
            }
            case "lobbyChat" -> say(p, msg);
            case "lobbyStart" -> { if (p == host) startAsked = true; }
            case "lobbySeat" -> { if (p == host) changeSeat(msg); }
            case "lobbyFriends" -> { if (p == host) { friends = keys(msg, "known"); invited = keys(msg, "invited"); } }
            case "lobbyFriend" -> { // "remember me": for the host alone
                String key = PlayerProfile.string(msg, "key");
                if (p == host || !isKey(key) || host.client == null) return;
                JsonObject m = new JsonObject();
                m.addProperty("type", "lobbyFriend");
                m.addProperty("seat", number(p));
                m.addProperty("key", key);
                host.client.send(m);
            }
            default -> { }
        }
    }

    private static boolean isTrue(JsonObject o, String field) {
        return o.has(field) && o.get(field).isJsonPrimitive() && o.get(field).getAsBoolean();
    }

    /** A new deck: ready again when you are, and only if Forge accepts it. The problems are told to its owner alone. */
    private void pickDeck(Place p, JsonObject picked) {
        p.ready = false;
        String text = PlayerProfile.string(picked, "deckText");
        if (text.isBlank()) return;
        p.deck = picked;
        p.deckState = DeckState.CHECKING;
        ClientConnection owner = p.client != null ? p.client : host.client; // the host picks for the computer
        checker.execute(() -> {
            List<String> found;
            try { found = text.length() > MAX_DECK ? List.of("This deck list is too long.") : rules.problems(text); }
            catch (Throwable e) { found = List.of("Could not read this deck. Check the deck list and try again."); }
            List<String> problems = found;
            post(() -> {
                if (p.deck != picked) return; // another deck was picked meanwhile
                p.deckState = problems.isEmpty() ? DeckState.OK : DeckState.PROBLEM;
                if (!problems.isEmpty()) p.ready = false;
                JsonObject m = new JsonObject();
                m.addProperty("type", "lobbyDeckCheck");
                m.addProperty("seat", number(p));
                m.addProperty("ok", problems.isEmpty());
                JsonArray list = new JsonArray();
                problems.forEach(list::add);
                m.add("problems", list);
                if (owner != null) owner.send(m);
                broadcast();
            });
        });
    }

    private void say(Place p, JsonObject msg) {
        String text = PlayerProfile.text(PlayerProfile.string(msg, "text"), MAX_CHAT);
        if (text.isEmpty()) return;
        // A stuck key or a paste can't flood the table: a few lines at once, then it waits.
        long now = System.currentTimeMillis();
        while (!p.chatTimes.isEmpty() && now - p.chatTimes.peekFirst() > CHAT_BURST_MS) p.chatTimes.removeFirst();
        if (p.chatTimes.size() >= CHAT_BURST) return;
        p.chatTimes.addLast(now);
        JsonObject line = new JsonObject();
        line.addProperty("type", "lobbyChat");
        line.addProperty("seat", number(p));
        line.addProperty("name", p.name);
        line.addProperty("text", text);
        chat.addLast(line);
        if (chat.size() > CHAT_KEPT) chat.removeFirst();
        sendAll(line, null);
    }

    /** The host changes a seat: {"seat":3,"to":"ai","deckText":..,"deckName":..,"commander":..}, "open" or "closed". */
    private void changeSeat(JsonObject msg) {
        int n = 0;
        try { n = msg.get("seat").getAsInt(); } catch (RuntimeException ignored) { }
        if (n < 1 || n > places.size()) return;
        Place p = places.get(n - 1);
        if (p == host || p.boss) return;
        String to = PlayerProfile.string(msg, "to");
        if (to.equals("ai") && PlayerProfile.string(msg, "deckText").isBlank()) return; // the computer needs a deck
        if (!to.equals("ai") && !to.equals("open") && !to.equals("closed")) return;
        if (p.client != null) {
            JsonObject bye = new JsonObject();
            bye.addProperty("type", "error");
            bye.addProperty("title", "You left the table");
            bye.addProperty("message", "The host gave your seat away.");
            p.client.send(bye);
            p.client.close();
            note("removed", p.name, p);
        }
        p.clear();
        p.seat.deck = null;
        p.seat.name = null;
        p.seat.human = !to.equals("ai");
        p.closed = to.equals("closed");
        if (to.equals("ai")) {
            p.name = PlayerProfile.text(PlayerProfile.string(msg, "name"), PlayerProfile.MAX_NAME);
            if (p.name.isEmpty()) p.name = "Computer " + number(p);
            pickDeck(p, msg);
        }
        // A different table than the one people said ready to. (It also keeps closing the last seat from starting the game.)
        boolean anyReady = places.stream().anyMatch(x -> x.client != null && x.ready);
        for (Place x : places) if (x.client != null) x.ready = false;
        if (anyReady) note("tableChanged", null, null);
        broadcast();
    }

    private void dropLeavers() {
        boolean changed = false;
        for (Place p : places) {
            if (p == host || p.client == null || p.client.isOpen()) continue;
            System.out.println("Lobby: the player in seat " + number(p) + " left");
            String name = p.name;
            p.clear();
            note("left", name, null);
            changed = true;
        }
        if (changed) broadcast();
    }

    // ---- What everyone sees --------------------------------------------------------------------------------------

    private int number(Place p) { return places.indexOf(p) + 1; }

    private long present() { return places.stream().filter(p -> p.client != null).count(); }

    /** Everyone present has a playable deck and is ready, the host is here, and there are two players (people or AI). */
    boolean canStart() {
        if (host.client == null) return false;
        int playing = 0;
        for (Place p : places) {
            if (p.client != null) {
                if (!p.client.isOpen() || !p.ready || p.deckState != DeckState.OK) return false;
                playing++;
            } else if (!p.seat.human) {
                if (p.deck != null && p.deckState != DeckState.OK) return false;
                playing++;
            }
        }
        return playing >= 2;
    }

    /** Small news for the chat ("Ana joined"): the screen words it. {@code except} doesn't get it (it's about them). */
    private void note(String what, String name, Place except) {
        JsonObject m = new JsonObject();
        m.addProperty("type", "lobbyNote");
        m.addProperty("note", what);
        if (name != null) m.addProperty("name", name);
        sendAll(m, except);
    }

    private void sendAll(JsonObject m, Place except) {
        for (Place p : places) if (p != except && p.client != null) p.client.send(m);
    }

    private void broadcast() {
        JsonArray seats = new JsonArray();
        for (Place p : places) seats.add(row(p));
        boolean canStart = canStart();
        String hostId = host.join == null ? "" : PlayerProfile.string(host.join, "hostId");
        for (Place p : places) {
            if (p.client == null) continue;
            JsonObject m = new JsonObject();
            m.addProperty("type", "lobby");
            m.addProperty("mode", setup.mode);
            m.add("seats", seats);
            m.addProperty("you", number(p)); // your seat number
            m.addProperty("host", number(host));
            if (isKey(hostId)) m.addProperty("hostId", hostId); // so that a friend's game knows this host again
            m.addProperty("canStart", canStart); // the host may start now (everyone present is ready)
            p.client.send(m);
        }
    }

    private JsonObject row(Place p) {
        JsonObject o = new JsonObject();
        o.addProperty("seat", number(p));
        boolean ai = !p.seat.human;
        o.addProperty("state", ai ? "ai" : p.client != null ? "player" : p.closed ? "closed" : "open");
        if (p.boss) o.addProperty("boss", true);
        if (ai) {
            o.addProperty("ai", true);
            o.addProperty("name", p.name != null ? p.name : p.seat.name != null ? p.seat.name : "AI");
            o.addProperty("ready", p.deck == null || p.deckState == DeckState.OK);
        } else {
            boolean here = p.client != null && p.client.isOpen();
            o.addProperty("connected", here);
            o.addProperty("name", p.client != null ? p.name : p.closed ? "Closed" : "Waiting for a player");
            o.addProperty("ready", p.ready);
            if (here) {
                PublicSeatCosmetics.emit(o, PublicSeatCosmetics.from(p.deck != null ? p.deck : p.join));
                if (p.profile != null) o.add("profile", p.profile.wire());
            }
        }
        if (p.deck != null) {
            String deckName = PlayerProfile.text(PlayerProfile.string(p.deck, "deckName"), PlayerProfile.MAX_CARD);
            String commander = PlayerProfile.text(PlayerProfile.string(p.deck, "commander"), PlayerProfile.MAX_CARD);
            o.addProperty("deckName", deckName.isEmpty() ? "Their deck" : deckName);
            if (!commander.isEmpty()) o.addProperty("commander", commander);
            if (p.deck.has("bracket") && p.deck.get("bracket").isJsonPrimitive()
                    && p.deck.get("bracket").getAsString().matches("[1-5]"))
                o.addProperty("bracket", p.deck.get("bracket").getAsInt());
        } else if (p.seat.deck != null && (ai || p.client != null)) {
            o.addProperty("deckName", new File(p.seat.deck).getName().replaceFirst("\\.[^.]+$", ""));
        }
        if (ai || p.client != null)
            o.addProperty("deckState", (ai && p.deck == null ? DeckState.OK : p.deckState).name().toLowerCase(java.util.Locale.ROOT));
        return o;
    }

    private void sayHostLeft() throws InterruptedException {
        System.out.println("Lobby: the host left. Stopping.");
        JsonObject err = new JsonObject();
        err.addProperty("type", "error");
        err.addProperty("title", "The host left");
        err.addProperty("message", "The host closed the lobby.");
        sendAll(err, host);
        Thread.sleep(500);
    }

    // ---- Into the game -------------------------------------------------------------------------------------------

    /** Hands the table to the match: seats nobody took are dropped, and the decks picked here are the ones played. */
    void seat(Map<GameSetup.Seat, ClientConnection> bySeat, Map<GameSetup.Seat, JsonObject> helloBySeat,
              Map<GameSetup.Seat, JsonObject> joins) {
        setup.seats.clear();
        for (Place p : places) {
            if (p.seat.human && p.client == null) continue;
            setup.seats.add(p.seat);
            if (p.client != null) {
                bySeat.put(p.seat, p.client);
                helloBySeat.put(p.seat, p.hello);
            }
            if (p.client == null && p.deck == null) continue; // an AI from the setup plays its deck file
            JsonObject join = new JsonObject();
            join.addProperty("name", p.name);
            if (p.deck != null) {
                PublicSeatCosmetics.useSubmittedDeck(join, p.deck);
                p.seat.deck = null;
            } else PublicSeatCosmetics.emit(join, PublicSeatCosmetics.from(p.join));
            joins.put(p.seat, join);
        }
        if ("Overlord".equals(setup.mode)) {
            long heroes = setup.seats.stream().filter(x -> x.team == 1).count();
            for (GameSetup.Seat s : setup.seats) if (s.team == 2 && s.life != null) s.life = (int) (30 * heroes);
        }
        JsonObject go = new JsonObject();
        go.addProperty("type", "lobbyStart");
        sendAll(go, null);
    }
}
