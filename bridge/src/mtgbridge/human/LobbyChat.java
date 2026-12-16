package mtgbridge.human;

import com.google.gson.JsonElement;
import com.google.gson.JsonObject;

import java.nio.charset.StandardCharsets;
import java.util.ArrayDeque;
import java.util.IdentityHashMap;
import java.util.Map;
import java.util.concurrent.CompletableFuture;
import java.util.function.BooleanSupplier;
import java.util.function.LongSupplier;

/** Invitation-lobby-only chat policy and bounded output. No socket, logger, history, or match integration. */
final class LobbyChat<P> {
    static final int VERSION = 1;
    static final int MAX_PENDING = 16;
    private static final int MAX_TEXT = 280, MAX_NAME = 24, MAX_UTF8 = 1024, BURST = 3;
    private static final long SECOND = 1_000_000_000L;
    private static final String OPT_IN = "lobbyChatOptIn", SEND = "lobbyChatSend";

    private final LongSupplier clock;
    private final Map<P, Participant> peers = new IdentityHashMap<>();
    private boolean open = true;

    LobbyChat(LongSupplier clock) { this.clock = clock; }

    synchronized Mailbox admit(P identity, int seat, JsonElement nickname, BooleanSupplier connected) {
        if (!open || peers.containsKey(identity)) throw new IllegalStateException("Invalid lobby admission.");
        String name = literal(string(nickname), MAX_NAME);
        var box = new Mailbox(connected, clock);
        if (name == null) name = "Player " + seat;
        peers.put(identity, new Participant(seat, name, box, clock.getAsLong()));
        return box;
    }

    synchronized void remove(P identity) {
        Participant peer = peers.remove(identity);
        if (peer == null) return;
        peer.out.close();
        for (Participant other : peers.values()) other.out.discardFrom(peer.out);
    }

    synchronized void close() {
        open = false;
        for (Participant peer : peers.values()) peer.out.close();
        peers.clear();
    }

    /** Stop routing immediately, leaving each recipient's writer available only for its terminal frame. */
    synchronized void freeze() {
        open = false;
        for (Participant peer : peers.values()) peer.out.freeze();
        peers.clear();
    }

    /** Only the exact, already admitted connection can negotiate or send. Never performs writer I/O. */
    synchronized void receive(P identity, JsonObject msg) {
        Participant peer = peers.get(identity);
        if (!open || peer == null || !peer.out.active() || !peer.out.advertised) return;
        String type = string(msg.get("type"));
        if (OPT_IN.equals(type)) {
            JsonElement version = msg.get("version");
            if (!peer.optedIn && version != null && version.isJsonPrimitive()
                    && version.getAsJsonPrimitive().isNumber() && "1".equals(version.getAsString())) {
                JsonObject ack = message("lobbyChatAck");
                ack.addProperty("version", VERSION);
                peer.optedIn = peer.out.offer(new Frame(ack, Kind.ACK, null));
            }
            return;
        }
        if (!SEND.equals(type) || !peer.out.acknowledged) return;
        long now = clock.getAsLong();
        // Invalid attempts consume the same budget; they only ever produce a fixed sender-only status.
        if (!peer.trySpend(now)) {
            peer.status("rateLimited", now);
            return;
        }
        String text = literal(string(msg.get("text")), MAX_TEXT);
        if (text == null) {
            peer.status("invalid", now);
            return;
        }
        JsonObject accepted = message("lobbyChat");
        accepted.addProperty("seat", peer.seat);
        accepted.addProperty("name", peer.name);
        accepted.addProperty("text", text);
        var frame = new Frame(accepted, Kind.CHAT, peer.out);
        for (Participant target : peers.values()) {
            if (target.out.acknowledged && target.out.active()) target.out.offer(frame);
        }
    }

    static boolean isRequest(String type) { return OPT_IN.equals(type) || SEND.equals(type); }

    static String string(JsonElement element) {
        return element != null && element.isJsonPrimitive() && element.getAsJsonPrimitive().isString()
                ? element.getAsString() : null;
    }

    /** Check the raw code units first; a forbidden character cannot disappear by trimming. */
    private static String literal(String raw, int limit) {
        if (raw == null || raw.isEmpty() || raw.length() > limit) return null;
        for (int at = 0; at < raw.length();) {
            char c = raw.charAt(at);
            int cp = c;
            if (Character.isHighSurrogate(c)) {
                if (at + 1 == raw.length() || !Character.isLowSurrogate(raw.charAt(at + 1))) return null;
                cp = Character.toCodePoint(c, raw.charAt(at + 1));
            } else if (Character.isLowSurrogate(c)) return null;
            if (cp == '\\' || cp < 0x20 || cp >= 0x7f && cp <= 0x9f
                    || cp == 0x2028 || cp == 0x2029 || Character.getType(cp) == Character.FORMAT) return null;
            at += Character.charCount(cp);
        }
        int first = 0, last = raw.length();
        while (first < last && raw.charAt(first) == ' ') first++;
        while (last > first && raw.charAt(last - 1) == ' ') last--;
        if (first == last) return null;
        String text = raw.substring(first, last);
        return text.getBytes(StandardCharsets.UTF_8).length <= MAX_UTF8 ? text : null;
    }

    private static JsonObject message(String type) {
        var msg = new JsonObject();
        msg.addProperty("type", type);
        return msg;
    }

    enum Kind { SNAPSHOT, ACK, CHAT, STATUS, TERMINAL }
    record Frame(JsonObject body, Kind kind, Mailbox author) { }

    private static final class Participant {
        final int seat;
        final String name;
        final Mailbox out;
        boolean optedIn, reported;
        long refillAt, reportedAt;
        int tokens = BURST;

        Participant(int seat, String name, Mailbox out, long now) {
            this.seat = seat;
            this.name = name;
            this.out = out;
            refillAt = now;
        }

        boolean trySpend(long now) {
            long ticks = (now - refillAt) / SECOND;
            if (tokens == BURST || ticks >= BURST - tokens) {
                tokens = BURST;
                refillAt = now; // do not bank elapsed time while full
            } else if (ticks > 0) {
                tokens += (int)ticks;
                refillAt += ticks * SECOND;
            }
            if (tokens == 0) return false;
            tokens--;
            return true;
        }

        void status(String reason, long now) {
            if (reported && now - reportedAt < SECOND) return;
            JsonObject status = message("lobbyChatStatus");
            status.addProperty("reason", reason);
            if (out.offer(new Frame(status, Kind.STATUS, null))) {
                reported = true;
                reportedAt = now;
            }
        }
    }

    /** One recipient writer: coalesced lobby snapshot, 16 chat frames including in-flight, one terminal. */
    static final class Mailbox {
        private enum Phase { LOBBY, FROZEN, TERMINAL, CLOSED }

        private final BooleanSupplier connected;
        private final LongSupplier clock;
        private final ArrayDeque<Frame> pending = new ArrayDeque<>();
        private volatile Phase phase = Phase.LOBBY;
        private volatile boolean advertised, acknowledged;
        private boolean statusWritten;
        private long statusAt;
        private Frame snapshot, terminal, inFlight;
        private CompletableFuture<Boolean> terminalDone;

        Mailbox(BooleanSupplier connected, LongSupplier clock) {
            this.connected = connected;
            this.clock = clock;
        }

        boolean active() { return phase == Phase.LOBBY && connected.getAsBoolean(); }
        void advertised() { if (active()) advertised = true; }

        synchronized void snapshot(JsonObject message) {
            if (!active()) return;
            snapshot = new Frame(message, Kind.SNAPSHOT, null);
            notifyAll();
        }

        synchronized boolean offer(Frame frame) {
            if (!active() || pendingCount() >= MAX_PENDING) return false;
            pending.addLast(frame);
            notifyAll();
            return true;
        }

        synchronized int pendingCount() {
            return pending.size() + (inFlight != null && inFlight.kind() != Kind.SNAPSHOT
                    && inFlight.kind() != Kind.TERMINAL ? 1 : 0);
        }

        synchronized void freeze() {
            if (phase != Phase.LOBBY) return;
            phase = Phase.FROZEN;
            advertised = acknowledged = false;
            pending.clear();
            snapshot = null;
            notifyAll();
        }

        synchronized CompletableFuture<Boolean> terminal(JsonObject message) {
            if (terminalDone != null) return terminalDone;
            if (!connected.getAsBoolean() || phase == Phase.CLOSED) return CompletableFuture.completedFuture(false);
            freeze();
            phase = Phase.TERMINAL;
            terminal = new Frame(message, Kind.TERMINAL, null);
            terminalDone = new CompletableFuture<>();
            notifyAll();
            return terminalDone;
        }

        synchronized Frame poll() {
            if (inFlight != null || !connected.getAsBoolean()) return null;
            if (phase == Phase.TERMINAL) {
                inFlight = terminal;
                terminal = null;
                return inFlight;
            }
            if (phase != Phase.LOBBY) return null;
            if (snapshot != null) {
                inFlight = snapshot;
                snapshot = null;
                return inFlight;
            }
            return inFlight = pending.pollFirst();
        }

        synchronized Frame take() throws InterruptedException {
            while (phase != Phase.CLOSED && connected.getAsBoolean()) {
                Frame next = poll();
                if (next != null) return next;
                wait();
            }
            return null;
        }

        /** Check on the socket's own writer immediately before writing; never acquires the lobby state lock. */
        synchronized boolean canWrite(Frame frame) {
            if (frame == null || inFlight != frame || !connected.getAsBoolean()) return false;
            if (frame.kind() == Kind.TERMINAL) return phase == Phase.TERMINAL;
            if (!active() || frame.author() != null && !frame.author().active()) return false;
            if (frame.kind() == Kind.STATUS) {
                long now = clock.getAsLong();
                if (statusWritten && now - statusAt < SECOND) return false;
                statusWritten = true;
                statusAt = now;
            }
            return true;
        }

        synchronized void finish(Frame frame, boolean sent) {
            if (inFlight != frame) return;
            if (sent && active()) {
                if (frame.kind() == Kind.SNAPSHOT) advertised = true;
                else if (frame.kind() == Kind.ACK) acknowledged = true;
            }
            inFlight = null;
            if (frame.kind() == Kind.TERMINAL) {
                terminalDone.complete(sent);
                close();
            }
        }

        synchronized void discardFrom(Mailbox sender) {
            pending.removeIf(frame -> frame.author() == sender);
        }

        synchronized void close() {
            phase = Phase.CLOSED;
            advertised = acknowledged = false;
            pending.clear();
            snapshot = terminal = inFlight = null;
            if (terminalDone != null) terminalDone.complete(false);
            notifyAll();
        }
    }
}
