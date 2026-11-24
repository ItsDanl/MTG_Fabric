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
import java.util.concurrent.CompletableFuture;
import java.util.concurrent.ConcurrentHashMap;
import java.util.concurrent.atomic.AtomicInteger;
import java.util.function.Consumer;

/**
 * One connected player screen (Unity, or the test script). Speaks JSON Lines both ways.
 *
 *  - send(msg):           fire-and-forget message to the screen
 *  - request(msg):        send a question and BLOCK until the screen replies (with the same requestId)
 *  - incoming "action"s:  passed to the actionHandler (clicked a card, pressed OK, ...)
 *
 * A background thread reads the socket, so the game thread can wait on a reply
 * while the reader keeps receiving messages.
 */
public class ClientConnection {

    private final Socket socket;
    private final BufferedWriter out;
    private final Map<Integer, CompletableFuture<JsonObject>> pending = new ConcurrentHashMap<>();
    private final AtomicInteger nextRequestId = new AtomicInteger(1);
    private volatile Consumer<JsonObject> actionHandler = a -> {};
    /** The screen's "join" message (name, deck text, join code); completed with null if it disconnects first. */
    public final CompletableFuture<JsonObject> joined = new CompletableFuture<>();
    private volatile boolean open = true;
    private final String label;
    // Player actions run here, one at a time, in the order they arrived.
    private final java.util.concurrent.ExecutorService actionThread = java.util.concurrent.Executors.newSingleThreadExecutor(r -> {
        Thread t = new Thread(r, "client-actions");
        t.setDaemon(true);
        return t;
    });

    public ClientConnection(Socket socket, String label) throws IOException {
        this.socket = socket;
        this.label = label;
        this.out = new BufferedWriter(new OutputStreamWriter(socket.getOutputStream(), StandardCharsets.UTF_8));
        Thread reader = new Thread(this::readLoop, "client-reader-" + label);
        reader.setDaemon(true);
        reader.start();
    }

    public void setActionHandler(Consumer<JsonObject> handler) { this.actionHandler = handler; }
    public boolean isOpen() { return open; }

    /** Fire-and-forget. */
    public synchronized void send(JsonObject msg) {
        if (!open) return;
        try {
            out.write(msg.toString());
            out.write('\n');
            out.flush();
        } catch (IOException e) {
            open = false;
            System.out.println("[" + label + "] connection lost while sending: " + e.getMessage());
        }
    }

    /**
     * Sends a question and waits for the answer. Adds "type":"request" and a "requestId".
     * Returns null if the screen disconnects.
     */
    public JsonObject request(JsonObject msg) {
        int id = nextRequestId.getAndIncrement();
        msg.addProperty("type", "request");
        msg.addProperty("requestId", id);
        CompletableFuture<JsonObject> future = new CompletableFuture<>();
        pending.put(id, future);
        send(msg);
        try {
            return future.get(); // blocks the game thread until the player answers
        } catch (Exception e) {
            return null;
        } finally {
            pending.remove(id);
        }
    }

    private void readLoop() {
        try (BufferedReader in = new BufferedReader(new InputStreamReader(socket.getInputStream(), StandardCharsets.UTF_8))) {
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
            open = false;
            // Unblock anything waiting for an answer, so the game doesn't hang forever.
            pending.values().forEach(f -> f.complete(null));
            joined.complete(null);
            System.out.println("[" + label + "] disconnected");
        }
    }
}
