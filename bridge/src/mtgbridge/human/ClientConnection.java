package mtgbridge.human;

import com.google.gson.JsonObject;
import com.google.gson.JsonParser;

import java.io.BufferedReader;
import java.io.BufferedWriter;
import java.io.IOException;
import java.io.InputStreamReader;
import java.io.OutputStreamWriter;
import java.net.Socket;
import java.nio.charset.StandardCharsets;
import java.util.Map;
import java.util.UUID;
import java.util.concurrent.CompletableFuture;
import java.util.concurrent.ConcurrentHashMap;
import java.util.concurrent.ConcurrentSkipListMap;
import java.util.concurrent.TimeUnit;
import java.util.concurrent.atomic.AtomicInteger;
import java.util.function.Consumer;

/**
 * One player's seat and its screen (Unity, or the test script). Speaks JSON Lines both ways.
 *
 *  - send(msg):           fire-and-forget message to the screen
 *  - request(msg):        send a question and BLOCK until the screen replies (with the same requestId)
 *  - incoming "action"s:  passed to the actionHandler (clicked a card, pressed OK, ...)
 *
 * The seat outlives its socket: if the screen drops, open questions keep waiting and {@link #attach} accepts the
 * same player again (they prove it with {@link #token}) and re-sends what the screen needs. Only when the seat
 * has been gone for {@link #GRACE_MS} are open questions answered with defaults, so the game can go on.
 */
public class ClientConnection {

    public static final long GRACE_MS = 180_000;

    /** Secret the screen gets in "hello" and must send back to rejoin this seat. */
    public final String token = UUID.randomUUID().toString();
    /** The screen's "join" message (name, deck text, join code); completed with null if it disconnects first. */
    public final CompletableFuture<JsonObject> joined = new CompletableFuture<>();

    /** Lobby (before an online game): the deck this player picked ({"deckText","deckName","commander"}) and whether
     *  they are ready. {@link #lobbyChanged} runs after either changes. */
    public volatile JsonObject lobbyDeck;
    public volatile boolean ready;
    public volatile Runnable lobbyChanged = () -> {};
    /** Lobby: the host pressed Start (only set on the host's seat). */
    public volatile Runnable startAsked = () -> {};

    private final Map<Integer, CompletableFuture<JsonObject>> pending = new ConcurrentHashMap<>();
    private final Map<Integer, JsonObject> pendingMessages = new ConcurrentSkipListMap<>(); // re-sent on rejoin, in order
    private final Map<String, JsonObject> lastScreen = new ConcurrentHashMap<>();           // openView, prompt, buttons, selection
    private final AtomicInteger nextRequestId = new AtomicInteger(1);
    private volatile Consumer<JsonObject> actionHandler = a -> {};
    private volatile Runnable onReattach = () -> {};
    private volatile Socket socket;
    private volatile BufferedWriter out;
    private volatile boolean open;
    private volatile long disconnectedAt;
    private volatile boolean abandoned; // gone longer than the grace period: questions get defaults
    private final String label;
    // Player actions run here, one at a time, in the order they arrived.
    private final java.util.concurrent.ExecutorService actionThread = java.util.concurrent.Executors.newSingleThreadExecutor(r -> {
        Thread t = new Thread(r, "client-actions");
        t.setDaemon(true);
        return t;
    });

    public ClientConnection(Socket socket, String label) throws IOException {
        this.label = label;
        connect(socket);
    }

    public void setActionHandler(Consumer<JsonObject> handler) { this.actionHandler = handler; }
    /** Called after a rejoin, before the cached screen messages are re-sent (e.g. to send the current state). */
    public void setOnReattach(Runnable r) { this.onReattach = r; }
    public boolean isOpen() { return open; }
    /** True while the screen is away but may still come back. */
    public boolean mayReturn() { return !open && !abandoned; }

    private synchronized void connect(Socket s) throws IOException {
        socket = s;
        out = new BufferedWriter(new OutputStreamWriter(s.getOutputStream(), StandardCharsets.UTF_8));
        open = true;
        abandoned = false;
        Thread reader = new Thread(() -> readLoop(s), "client-reader-" + label);
        reader.setDaemon(true);
        reader.start();
    }

    /** The same player's screen is back (token checked by the caller): bring it up to date. */
    public void attach(Socket s, JsonObject hello) throws IOException {
        try { socket.close(); } catch (IOException ignored) { } // the old socket, if it was still half-open
        connect(s);
        System.out.println("[" + label + "] reconnected");
        send(hello);
        JsonObject view = lastScreen.get("openView");
        if (view != null) send(view);
        onReattach.run();
        for (String type : new String[]{"prompt", "buttons", "selection"}) {
            JsonObject m = lastScreen.get(type);
            if (m != null) send(m);
        }
        pendingMessages.values().forEach(this::send);
    }

    /** Fire-and-forget. Screen-defining messages are remembered so a rejoining screen can get them again. */
    public synchronized void send(JsonObject msg) {
        String type = msg.has("type") ? msg.get("type").getAsString() : "";
        if (type.equals("openView") || type.equals("prompt") || type.equals("buttons") || type.equals("selection"))
            lastScreen.put(type, msg);
        if (!open) return;
        try {
            out.write(msg.toString());
            out.write('\n');
            out.flush();
        } catch (IOException e) {
            markDisconnected("connection lost while sending: " + e.getMessage());
        }
    }

    /**
     * Sends a question and waits for the answer. Adds "type":"request" and a "requestId".
     * Returns null (= Forge's default) only if the seat stays away longer than the grace period.
     */
    public JsonObject request(JsonObject msg) {
        if (abandoned) return null;
        int id = nextRequestId.getAndIncrement();
        msg.addProperty("type", "request");
        msg.addProperty("requestId", id);
        CompletableFuture<JsonObject> future = new CompletableFuture<>();
        pending.put(id, future);
        pendingMessages.put(id, msg);
        send(msg);
        try {
            return future.get(); // blocks the game thread until the player answers
        } catch (Exception e) {
            return null;
        } finally {
            pending.remove(id);
            pendingMessages.remove(id);
        }
    }

    private void readLoop(Socket s) {
        try (BufferedReader in = new BufferedReader(new InputStreamReader(s.getInputStream(), StandardCharsets.UTF_8))) {
            String line;
            while ((line = in.readLine()) != null) {
                if (line.isBlank()) continue;
                JsonObject msg;
                try {
                    msg = JsonParser.parseString(line).getAsJsonObject();
                } catch (Exception e) {
                    System.out.println("[" + label + "] ignoring bad JSON: " + line);
                    continue;
                }
                String type = msg.has("type") ? msg.get("type").getAsString() : "";
                if (type.equals("join")) {
                    joined.complete(msg);
                } else if (type.equals("lobbyDeck")) {
                    lobbyDeck = msg;
                    ready = false; // a new deck: ready again when you are
                    lobbyChanged.run();
                } else if (type.equals("ready")) {
                    ready = msg.has("ready") && msg.get("ready").getAsBoolean();
                    lobbyChanged.run();
                } else if (type.equals("lobbyStart")) {
                    startAsked.run();
                } else if (type.equals("reply")) {
                    CompletableFuture<JsonObject> f = pending.get(msg.get("requestId").getAsInt());
                    if (f != null) f.complete(msg);
                } else if (type.equals("action")) {
                    // IMPORTANT: run actions on their own thread, never on this reader thread.
                    // An action can make Forge ask a question and wait for the reply; if we ran it here,
                    // this thread would be stuck waiting and could never read that reply (deadlock).
                    final JsonObject action = msg;
                    actionThread.execute(() -> {
                        try {
                            actionHandler.accept(action);
                        } catch (Exception e) {
                            System.out.println("[" + label + "] action failed: " + action + " -> " + e);
                        }
                    });
                }
            }
        } catch (IOException e) {
            // connection closed
        } finally {
            if (s == socket) markDisconnected("disconnected"); // a replaced socket closing is not a disconnect
        }
    }

    private void markDisconnected(String why) {
        if (!open) return;
        open = false;
        disconnectedAt = System.currentTimeMillis();
        joined.complete(null);
        System.out.println("[" + label + "] " + why + "; waiting up to " + GRACE_MS / 1000 + " s for it to come back");
        long since = disconnectedAt;
        CompletableFuture.delayedExecutor(GRACE_MS, TimeUnit.MILLISECONDS).execute(() -> {
            if (open || disconnectedAt != since) return; // came back (and maybe left again later)
            abandoned = true;
            System.out.println("[" + label + "] did not come back; open questions get Forge's defaults");
            pending.values().forEach(f -> f.complete(null));
        });
    }
}
