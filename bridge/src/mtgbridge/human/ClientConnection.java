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
 * same player again (they prove it with {@link #token}) and re-sends what the screen needs. There is no time limit:
 * the game waits for the player until the game ends, unless another player concedes the seat for them
 * ({@link #concedeWhileAway}); only then are open questions answered with Forge's defaults.
 */
public class ClientConnection {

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

    /** The player's name at the table (set when the game starts), for "Waiting for Ana to rejoin". */
    public volatile String name;
    /** Runs when this seat's screen leaves or comes back (the server tells everyone who is away). */
    public volatile Runnable presenceChanged = () -> {};
    /** Runs when this screen asks to concede another (away) seat: {"type":"concedeFor","seat":N}. */
    public volatile java.util.function.IntConsumer concedeForAsked = seat -> {};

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
    private volatile boolean conceded; // conceded while away (by another player): questions get defaults
    private final String label;
    private final boolean inviteLobbyOrigin;
    private volatile LobbyChat.Mailbox lobbyChatOutput;
    private volatile Consumer<JsonObject> lobbyChatInput;
    // Player actions run here, one at a time, in the order they arrived.
    private final java.util.concurrent.ExecutorService actionThread = java.util.concurrent.Executors.newSingleThreadExecutor(r -> {
        Thread t = new Thread(r, "client-actions");
        t.setDaemon(true);
        return t;
    });

    public ClientConnection(Socket socket, String label) throws IOException {
        this(socket, label, false);
    }

    ClientConnection(Socket socket, String label, boolean inviteLobbyOrigin) throws IOException {
        this.label = label;
        this.inviteLobbyOrigin = inviteLobbyOrigin;
        connect(socket);
    }

    void enableLobbyChat(LobbyChat.Mailbox mailbox, Consumer<JsonObject> input) {
        Socket initialSocket = socket;
        lobbyChatOutput = mailbox;
        lobbyChatInput = input;
        Thread writer = new Thread(() -> {
            try {
                LobbyChat.Frame frame;
                while ((frame = mailbox.take()) != null) sendLobbyChat(initialSocket, mailbox, frame);
            } catch (InterruptedException stopped) {
                Thread.currentThread().interrupt();
            } finally {
                mailbox.close();
            }
        }, "lobby-chat-writer");
        writer.setDaemon(true);
        writer.start();
    }

    void disableLobbyChat() {
        lobbyChatInput = null;
        LobbyChat.Mailbox mailbox = lobbyChatOutput;
        lobbyChatOutput = null;
        if (mailbox != null) mailbox.close();
    }

    synchronized void sendLobbyUpdate(JsonObject msg) {
        LobbyChat.Mailbox mailbox = lobbyChatOutput;
        if (mailbox == null || !mailbox.active()) return;
        send(msg);
        if (open) mailbox.advertised();
    }

    private synchronized void sendLobbyChat(Socket initialSocket, LobbyChat.Mailbox mailbox, LobbyChat.Frame frame) {
        boolean sent = false;
        try {
            if (!open || socket != initialSocket || lobbyChatOutput != mailbox || !mailbox.canWrite(frame)) return;
            send(frame.body());
            sent = open;
        } finally {
            mailbox.finish(frame, sent);
        }
    }

    private synchronized Consumer<JsonObject> currentLobbyChatInput(Socket initialSocket) {
        // An opt-in/send arriving while the ad/ACK flushes observes its completed write, not a scheduling race.
        // Only this connection's reader waits, and the lobby state lock is not held or acquired here.
        return open && socket == initialSocket ? lobbyChatInput : null;
    }

    public void setActionHandler(Consumer<JsonObject> handler) { this.actionHandler = handler; }
    /** Called after a rejoin, before the cached screen messages are re-sent (e.g. to send the current state). */
    public void setOnReattach(Runnable r) { this.onReattach = r; }
    public boolean isOpen() { return open; }
    /** True while the screen is away but may still come back. */
    public boolean mayReturn() { return !open && !conceded; }
    /** Someone conceded this seat while its player was away. */
    public boolean isConceded() { return conceded; }
    /** When the screen left (System.currentTimeMillis), or 0 while it is here. */
    public long awaySince() { return open ? 0 : disconnectedAt; }

    private synchronized void connect(Socket s) throws IOException {
        socket = s;
        out = new BufferedWriter(new OutputStreamWriter(s.getOutputStream(), StandardCharsets.UTF_8));
        open = true;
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
        presenceChanged.run();
    }

    /**
     * Another player conceded this seat while its player is away (the game would otherwise wait forever).
     * Open questions get Forge's defaults, then Forge's own concede runs on this seat's action thread, exactly as if
     * the player had pressed Concede. Returns false if the seat is here or already conceded.
     */
    public synchronized boolean concedeWhileAway() {
        if (open || conceded) return false;
        conceded = true;
        System.out.println("[" + label + "] conceded while away");
        pending.values().forEach(f -> f.complete(null));
        JsonObject concede = new JsonObject();
        concede.addProperty("type", "action");
        concede.addProperty("action", "concede");
        actionThread.execute(() -> {
            try {
                actionHandler.accept(concede);
            } catch (Exception e) {
                System.out.println("[" + label + "] concede failed: " + e);
            }
        });
        presenceChanged.run();
        return true;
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
        if (conceded) return null;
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
        try (BufferedReader in = new BufferedReader(inviteLobbyOrigin
                ? new InputStreamReader(s.getInputStream(), StandardCharsets.UTF_8.newDecoder())
                : new InputStreamReader(s.getInputStream(), StandardCharsets.UTF_8))) {
            String line;
            while ((line = in.readLine()) != null) {
                if (line.isBlank()) continue;
                JsonObject msg;
                try {
                    msg = JsonParser.parseString(line).getAsJsonObject();
                } catch (Exception e) {
                    System.out.println("[" + label + "] ignoring bad JSON");
                    continue;
                }
                String type = inviteLobbyOrigin ? LobbyChat.string(msg.get("type"))
                        : msg.has("type") ? msg.get("type").getAsString() : "";
                if (type == null) continue;
                if (LobbyChat.isRequest(type)) {
                    var handler = lobbyChatInput == null ? null : currentLobbyChatInput(s);
                    if (handler != null && s == socket) {
                        JsonObject request = LobbyChat.strictRequest(line);
                        if (request != null) handler.accept(request);
                    }
                } else if (type.equals("join")) {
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
                } else if (type.equals("concedeFor")) {
                    if (msg.has("seat")) concedeForAsked.accept(msg.get("seat").getAsInt());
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
                            if (inviteLobbyOrigin) System.out.println("[" + label + "] action failed");
                            else System.out.println("[" + label + "] action failed: " + action + " -> " + e);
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
        if (inviteLobbyOrigin) disableLobbyChat();
        disconnectedAt = System.currentTimeMillis();
        joined.complete(null);
        System.out.println("[" + label + "] " + why + "; the seat waits for it to come back (until the game ends)");
        presenceChanged.run();
    }
}
