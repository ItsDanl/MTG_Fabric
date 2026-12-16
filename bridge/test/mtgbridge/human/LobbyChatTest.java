package mtgbridge.human;

import com.google.gson.JsonElement;
import com.google.gson.JsonNull;
import com.google.gson.JsonObject;
import com.google.gson.JsonParser;
import com.google.gson.JsonPrimitive;

import java.io.ByteArrayOutputStream;
import java.io.IOException;
import java.io.InputStream;
import java.io.OutputStream;
import java.io.PipedInputStream;
import java.io.PipedOutputStream;
import java.io.PrintStream;
import java.net.Socket;
import java.nio.charset.StandardCharsets;
import java.util.ArrayList;
import java.util.List;
import java.util.Set;
import java.util.concurrent.CountDownLatch;
import java.util.concurrent.LinkedBlockingQueue;
import java.util.concurrent.TimeUnit;
import java.util.concurrent.atomic.AtomicReference;

/** Synthetic D54 contract: no listeners, socket connections, Forge model, user data, or wall clock. */
public final class LobbyChatTest {
    private static final long SECOND = 1_000_000_000L;

    public static void main(String[] args) throws Exception {
        admissionAndServerIdentity();
        literalBounds();
        versionAndStrictJson();
        burstAndPrivateStatuses();
        slowRecipient();
        phaseAndReplacement();
        serializedInMemoryConnection();
        System.out.println("PASS D54 invite admission, exact version/ACK, receipt+broadcast and canonical server identity");
        System.out.println("PASS D54 literal UTF-16/Unicode, fixed errors, monotonic burst and paced sender-only status");
        System.out.println("PASS D54 capped per-recipient FIFO, dropped excess, and no queued chat across leave/start");
    }

    private static void admissionAndServerIdentity() {
        var lobby = new Fixture();
        var host = lobby.admit(1, "  Host  ");
        var guest = lobby.admit(3, "<Guest>");
        var other = lobby.admit(4, "Other");
        var legacy = lobby.admit(5, "Old screen");
        var stranger = new Screen();
        lobby.chat.receive(stranger, optIn(new JsonPrimitive(1)));
        lobby.send(stranger, "not admitted");
        lobby.optIn(host);
        check(host.box.poll() == null, "opt-in before advertisement ignored");
        host.box.advertised();
        lobby.send(host, "before opt-in");
        check(host.box.poll() == null, "pre-opt-in ignored");
        lobby.optIn(host);
        lobby.optIn(host);
        LobbyChat.Frame ack = host.box.poll();
        check(ack != null && host.box.canWrite(ack) && "lobbyChatAck".equals(type(ack.body())), "one ACK queued");
        check(ack.body().keySet().equals(Set.of("type", "version")) && ack.body().get("version").getAsInt() == 1,
                "ACK exact protocol");
        lobby.send(host, "while ACK queued or in flight");
        check(host.box.pendingCount() == 1, "no payload or error before ACK completed");
        host.box.finish(ack, true);
        lobby.optIn(host);
        check(host.box.poll() == null, "duplicate ACK ignored");

        lobby.negotiate(guest);
        lobby.negotiate(other);
        legacy.box.advertised();
        var packet = request("lobbyChatSend");
        packet.addProperty("text", "  plain <b>literal</b> \uD83D\uDE03  ");
        packet.addProperty("seat", 99);
        packet.addProperty("name", "spoof");
        packet.addProperty("recipient", 1);
        lobby.chat.receive(guest, packet);
        for (Screen admitted : List.of(host, guest, other)) {
            JsonObject msg = requireOne(admitted);
            check(msg.keySet().equals(Set.of("type", "seat", "name", "text")) && "lobbyChat".equals(type(msg)),
                    "accepted shape is exact");
            check(msg.get("seat").getAsInt() == 3 && "<Guest>".equals(msg.get("name").getAsString()),
                    "server-assigned seat and nickname, not client metadata");
            check("plain <b>literal</b> \uD83D\uDE03".equals(msg.get("text").getAsString()), "only trim spaces, literal output");
        }
        check(legacy.box.poll() == null, "no opted-in capability means no messages");
        lobby.send(legacy, "not opted in");
        check(host.box.poll() == null, "legacy cannot send");
        guest.connected = false;
        lobby.send(host, "closed recipient");
        requireOne(host);
        requireOne(other);
        check(guest.box.poll() == null, "closed peer cannot receive");
    }

    private static void versionAndStrictJson() {
        var lobby = new Fixture();
        var peer = lobby.admit(9, "Name");
        peer.box.advertised();
        for (JsonElement version : List.of(new JsonPrimitive(2), new JsonPrimitive("1"), new JsonPrimitive(true),
                new JsonPrimitive(1.0), JsonNull.INSTANCE)) {
            lobby.chat.receive(peer, optIn(version));
            check(peer.box.poll() == null, "wrong opt-in version ignored");
        }
        lobby.chat.receive(peer, request("lobbyChatOptIn"));
        check(peer.box.poll() == null, "missing version ignored");
        lobby.optIn(peer);
        requireOne(peer);
        for (String invalid : List.of("{type:\"lobbyChatSend\",text:\"hi\"}", "{\"type\":\"lobbyChatSend\",\"text\":'hi'}",
                "{\"type\":\"lobbyChatSend\",\"text\":\"hi\"} this-is-not-json", "{\"type\":\"lobbyChatSend\"", "[]")) {
            check(LobbyChat.strictRequest(invalid) == null, "malformed chat wire is ignored");
        }
        check(LobbyChat.strictRequest("{\"type\":\"lobbyChatSend\",\"text\":\"ok\"}") != null, "strict JSON ChatSend");
        check(LobbyChat.strictRequest("{\"type\":\"action\",\"text\":\"ignored\"}") == null, "no route outside chat kinds");
    }

    private static void literalBounds() {
        expectValid("x", "x", " Name ", "Name");
        expectValid("  x  ", "x", "x".repeat(24), "x".repeat(24));
        expectValid("a".repeat(280), "a".repeat(280), "a".repeat(25), "Player 2");
        expectValid("\uD83D\uDE03".repeat(140), "\uD83D\uDE03".repeat(140), "n\nx", "Player 2");
        expectValid("\u0801".repeat(280), "\u0801".repeat(280), null, "Player 2");
        for (String text : List.of("", "   ", " ".repeat(280) + "x", "a".repeat(281), "\uD83D\uDE03".repeat(141),
                "line\nbreak", "tab\tinside", "leading\t", "slash\\text", "del" + (char)0x7f, "c1"+ (char)0x85,
                "c0" + (char)0x01, "separator" + (char)0x2028, "separator" + (char)0x2029,
                "format" + (char)0x200d, "format" + (char)0x202e,
                "unpaired" + (char)0xd83d, "unpaired" + (char)0xde03, "" + (char)0xde03 + (char)0xd83d)) {
            expectInvalid(new JsonPrimitive(text));
        }
        expectInvalid(new JsonPrimitive(9));
        expectInvalid(new JsonPrimitive(true));
        expectInvalid(new JsonObject());
        expectInvalid(JsonNull.INSTANCE);
        expectInvalid(null);
    }

    private static void expectValid(String entered, String cleaned, String nickname, String expectedNickname) {
        var lobby = new Fixture();
        var sender = lobby.admit(2, nickname);
        lobby.negotiate(sender);
        lobby.send(sender, entered);
        JsonObject value = requireOne(sender);
        check(cleaned.equals(value.get("text").getAsString()), "valid literal counted in UTF-16 including scalar pairs");
        check(expectedNickname.equals(value.get("name").getAsString()), "nickname validated with 24-unit bound");
    }

    private static void expectInvalid(JsonElement text) {
        var lobby = new Fixture();
        var sender = lobby.admit(1, "A");
        var other = lobby.admit(2, "B");
        lobby.negotiate(sender);
        lobby.negotiate(other);
        var packet = request("lobbyChatSend");
        if (text != null) packet.add("text", text);
        lobby.chat.receive(sender, packet);
        assertStatus(requireOne(sender), "invalid");
        check(other.box.poll() == null, "invalid text never reaches any other peer");
    }

    private static void burstAndPrivateStatuses() {
        var lobby = new Fixture();
        var sender = lobby.admit(1, "A");
        var other = lobby.admit(2, "B");
        lobby.negotiate(sender);
        lobby.negotiate(other);
        for (int i = 0; i < 3; i++) {
            lobby.send(sender, "burst");
            check("lobbyChat".equals(type(requireOne(sender))) && "lobbyChat".equals(type(requireOne(other))),
                    "exact three-message burst, receipt to sender");
        }
        lobby.send(sender, "fourth");
        assertStatus(requireOne(sender), "rateLimited");
        check(other.box.poll() == null, "rate limit is sender-only");
        lobby.now = SECOND - 1;
        lobby.send(sender, "too early");
        check(sender.box.poll() == null, "no duplicate status below an exact monotonic second");
        lobby.now = SECOND;
        lobby.send(sender, "one refilled");
        requireOne(sender);
        requireOne(other);
        lobby.send(sender, "one per second");
        assertStatus(requireOne(sender), "rateLimited");

        lobby.now = SECOND * 20 + 333;
        for (int i = 0; i < 3; i++) {
            lobby.send(sender, "long idle returns to three");
            requireOne(sender);
            requireOne(other);
        }
        lobby.now += SECOND - 1;
        lobby.send(sender, "elapsed idle time did not bank a fourth token");
        assertStatus(requireOne(sender), "rateLimited");

        var slow = new Fixture();
        var single = slow.admit(1, "A");
        slow.negotiate(single);
        slow.send(single, "");
        slow.now = SECOND;
        slow.send(single, "");
        check(single.box.pendingCount() == 2, "bounded status burst staged while peer not reading");
        var first = single.box.poll();
        check(single.box.canWrite(first), "first pending status is eligible");
        single.box.finish(first, true);
        var second = single.box.poll();
        check(!single.box.canWrite(second), "queued statuses cannot burst after a delayed writer");
        single.box.finish(second, false);
    }

    private static void slowRecipient() {
        var lobby = new Fixture();
        var slow = lobby.admit(1, "Slow");
        lobby.negotiate(slow);
        var senders = new ArrayList<Screen>();
        for (int i = 0; i < 7; i++) {
            Screen screen = lobby.admit(2 + i, "Sender");
            lobby.negotiate(screen);
            senders.add(screen);
        }
        var expected = new ArrayList<String>();
        int n = 0;
        for (Screen p : senders) {
            for (int i = 0; i < 3; i++) {
                String label = "frame-" + n++;
                lobby.send(p, label);
                if (expected.size() < 16) expected.add(label);
                for (Screen fast : senders) requireOne(fast); // one stalled recipient never blocks a healthy one
            }
        }
        check(slow.box.pendingCount() == LobbyChat.MAX_PENDING, "exactly 16 pending, dropping excess");
        var inFlight = slow.box.poll();
        check(inFlight != null && slow.box.pendingCount() == LobbyChat.MAX_PENDING, "in-flight frame counts toward cap");
        lobby.now = SECOND;
        lobby.send(senders.get(0), "must also be dropped while first is in flight");
        for (Screen fast : senders) requireOne(fast);
        check(slow.box.pendingCount() == LobbyChat.MAX_PENDING, "no added frame while in-flight at bound");
        check(slow.box.canWrite(inFlight) && expected.get(0).equals(inFlight.body().get("text").getAsString()), "first frame FIFO");
        slow.box.finish(inFlight, true);
        for (String label : expected.subList(1, expected.size())) {
            var next = slow.box.poll();
            check(next != null && slow.box.canWrite(next) && label.equals(next.body().get("text").getAsString()), "FIFO retained, tail silent");
            slow.box.finish(next, true);
        }
        check(slow.box.poll() == null, "no excess frame or status");
    }

    private static void phaseAndReplacement() {
        var lobby = new Fixture();
        var receiver = lobby.admit(1, "Host");
        var old = lobby.admit(2, "Earlier");
        lobby.negotiate(receiver);
        lobby.negotiate(old);
        lobby.send(old, "currently draining");
        var oldFrame = receiver.box.poll();
        check(receiver.box.canWrite(oldFrame), "current author permitted");
        lobby.send(old, "queued from leaver");
        lobby.chat.remove(old);
        check(old.box.pendingCount() == 0 && !receiver.box.canWrite(oldFrame), "leave invalidates queued and not-yet-written sender data");
        receiver.box.finish(oldFrame, false);
        check(receiver.box.poll() == null, "queued author data purged");
        var replacement = lobby.admit(2, "Replacement");
        replacement.box.advertised();
        lobby.send(old, "old identity");
        lobby.send(replacement, "seat ID alone not enough");
        check(receiver.box.poll() == null, "replacement must negotiate independently");
        lobby.optIn(replacement);
        requireOne(replacement);
        lobby.send(replacement, "new current member");
        check("Replacement".equals(requireOne(receiver).get("name").getAsString()), "new assigned member only");
        requireOne(replacement);
        lobby.send(replacement, "in flight when game starts");
        var starting = receiver.box.poll();
        lobby.send(receiver, "pending at phase change");
        lobby.chat.close();
        check(receiver.box.pendingCount() == 0 && replacement.box.pendingCount() == 0, "start purges every mailbox");
        check(!receiver.box.canWrite(starting), "a pending writer cannot overtake lobbyStart");
        receiver.box.finish(starting, false);
        lobby.send(receiver, "after start");
        lobby.optIn(replacement);
        check(receiver.box.poll() == null && replacement.box.poll() == null, "no backlog or later rejoin");
    }

    /** Exercise the actual connection reader/writer with only in-memory streams (no bind/connect/accept). */
    private static void serializedInMemoryConnection() throws Exception {
        var original = System.out;
        var diagnostics = new ByteArrayOutputStream();
        try (var captured = new PrintStream(diagnostics, true, StandardCharsets.UTF_8);
             var invitedWire = new MemorySocket(); var ordinaryWire = new MemorySocket()) {
            System.setOut(captured);
            var invited = new ClientConnection(invitedWire, "fixture-invited", true);
            var ordinary = new ClientConnection(ordinaryWire, "fixture-ordinary");
            var processedInvited = new AtomicReference<>(new CountDownLatch(1));
            var processedOrdinary = new CountDownLatch(1);
            invited.setActionHandler(action -> processedInvited.get().countDown());
            ordinary.setActionHandler(action -> processedOrdinary.countDown());

            invitedWire.feed("{\"type\":\"lobbyChatOptIn\",\"version\":1}");
            invitedWire.feed("{\"type\":\"action\"}");
            check(processedInvited.get().await(3, TimeUnit.SECONDS) && invitedWire.sent.isEmpty(),
                    "real reader ignores opt-in before admission");
            ordinaryWire.feed("{\"type\":\"lobbyChatOptIn\",\"version\":1}");
            ordinaryWire.feed("{\"type\":\"lobbyChatSend\",\"text\":\"private-normal-fixture\"}");
            ordinaryWire.feed("{\"type\":\"lobbyChatSend\",\"text\":\"private-malformed-normal-fixture\"");
            ordinaryWire.feed("{\"type\":\"action\"}");
            check(processedOrdinary.await(3, TimeUnit.SECONDS) && ordinaryWire.sent.isEmpty(),
                    "ordinary reader still handles actions and never admits chat");

            var chat = new LobbyChat<ClientConnection>(System::nanoTime);
            var mailbox = chat.admit(invited, 2, new JsonPrimitive("Foyer"), invited::isOpen);
            invited.enableLobbyChat(mailbox, message -> chat.receive(invited, message));
            JsonObject advertisement = request("lobby");
            advertisement.addProperty("chatVersion", 1);
            invited.sendLobbyUpdate(advertisement);
            check("lobby".equals(type(invitedWire.next())), "real advertisement is written first");
            invitedWire.feed("{\"type\":\"lobbyChatOptIn\",\"version\":1}");
            check("lobbyChatAck".equals(type(invitedWire.next())), "real ACK precedes any relay");
            invitedWire.feed("{type:\"lobbyChatSend\",text:\"private-malformed-invite-lenient-fixture\"}");
            invitedWire.feed("{\"type\":\"lobbyChatSend\",\"text\":\"private-malformed-invite-fixture\"");
            invitedWire.feed("{\"type\":\"lobbyChatSend\",\"text\":\"private-accepted-fixture\"}");
            JsonObject receipt = invitedWire.next();
            check("lobbyChat".equals(type(receipt)) && receipt.get("seat").getAsInt() == 2
                    && "private-accepted-fixture".equals(receipt.get("text").getAsString()),
                    "real reader relays only a valid strict chat, using the assigned seat");

            synchronized (invited) {
                // The same writer monitor blocks an already-queued chat until we move past the pregame phase.
                var pending = request("lobbyChatSend");
                pending.addProperty("text", "private-old-frame-fixture");
                chat.receive(invited, pending);
                chat.close();
                invited.disableLobbyChat();
                invited.send(request("lobbyStart"));
            }
            check("lobbyStart".equals(type(invitedWire.next())), "terminal frame ordered before any stale pregame frame");
            invited.sendLobbyUpdate(advertisement); // a snapshot captured before the phase transition
            processedInvited.set(new CountDownLatch(1));
            invitedWire.feed("{\"type\":\"lobbyChatSend\",\"text\":\"private-after-start-fixture\"}");
            invitedWire.feed("{\"type\":\"lobbyChatOptIn\",\"version\":1}");
            invitedWire.feed("{\"type\":\"action\"}");
            check(processedInvited.get().await(3, TimeUnit.SECONDS)
                    && invitedWire.sent.poll(150, TimeUnit.MILLISECONDS) == null, "no later delivery or ACK after start");
            check(!diagnostics.toString(StandardCharsets.UTF_8).contains("private-"), "no raw incoming or relayed text in logs");
        } finally {
            System.setOut(original);
        }
        System.out.println("PASS D54 real reader/writer order and diagnostics using synthetic streams only");
    }

    private static final class MemorySocket extends Socket {
        final PipedInputStream input = new PipedInputStream(8192);
        final PipedOutputStream remote = new PipedOutputStream(input);
        final LinkedBlockingQueue<String> sent = new LinkedBlockingQueue<>();
        final OutputStream output = new OutputStream() {
            final ByteArrayOutputStream partial = new ByteArrayOutputStream();

            @Override public void write(int b) {
                if (b == '\n') {
                    sent.add(partial.toString(StandardCharsets.UTF_8));
                    partial.reset();
                } else partial.write(b);
            }
        };

        MemorySocket() throws IOException { }
        @Override public InputStream getInputStream() { return input; }
        @Override public OutputStream getOutputStream() { return output; }
        @Override public void close() throws IOException { remote.close(); input.close(); }

        void feed(String line) throws IOException {
            remote.write((line + "\n").getBytes(StandardCharsets.UTF_8));
            remote.flush();
        }

        JsonObject next() throws InterruptedException {
            String line = sent.poll(3, TimeUnit.SECONDS);
            check(line != null, "in-memory writer did not produce its expected frame");
            return JsonParser.parseString(line).getAsJsonObject();
        }
    }

    private static JsonObject request(String type) {
        var msg = new JsonObject();
        msg.addProperty("type", type);
        return msg;
    }

    private static JsonObject optIn(JsonElement version) {
        var msg = request("lobbyChatOptIn");
        msg.add("version", version);
        return msg;
    }

    private static JsonObject requireOne(Screen who) {
        var frame = who.box.poll();
        check(frame != null && who.box.canWrite(frame), "missing deliverable frame");
        who.box.finish(frame, true);
        check(who.box.pendingCount() == 0, "expected exactly one frame");
        return frame.body();
    }

    private static String type(JsonObject frame) { return frame.get("type").getAsString(); }

    private static void assertStatus(JsonObject msg, String reason) {
        check("lobbyChatStatus".equals(type(msg)) && reason.equals(msg.get("reason").getAsString())
                && msg.keySet().equals(Set.of("type", "reason")), "only fixed code, no raw sender data");
    }

    private static void check(boolean ok, String name) {
        if (!ok) throw new AssertionError(name);
    }

    private static final class Screen {
        boolean connected = true;
        LobbyChat.Mailbox box;
    }

    private static final class Fixture {
        long now;
        final LobbyChat<Screen> chat = new LobbyChat<>(() -> now);

        Screen admit(int seat, String name) {
            var screen = new Screen();
            screen.box = chat.admit(screen, seat, name == null ? null : new JsonPrimitive(name), () -> screen.connected);
            return screen;
        }

        void optIn(Screen screen) { chat.receive(screen, LobbyChatTest.optIn(new JsonPrimitive(1))); }
        void send(Screen screen, String text) {
            var packet = request("lobbyChatSend");
            packet.addProperty("text", text);
            chat.receive(screen, packet);
        }
        void negotiate(Screen screen) {
            screen.box.advertised();
            optIn(screen);
            check("lobbyChatAck".equals(type(requireOne(screen))), "ACK completes independently per current connection");
        }
    }
}
