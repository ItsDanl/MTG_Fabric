package mtgbridge;

import com.google.gson.JsonObject;
import com.google.gson.JsonParser;

import java.nio.charset.StandardCharsets;
import java.nio.file.Files;
import java.nio.file.Path;
import java.security.MessageDigest;
import java.util.ArrayList;
import java.util.Base64;
import java.util.List;

/**
 * Real-Forge CLI coverage against the repo's pinned data: not a claim about the live tournament card pool.
 * Run with compiled bridge/test classes and the bridge jar on the classpath:
 * java mtgbridge.StandardDeckCheckTest <forge-res-folder> <isolated-temp-folder>
 */
public final class StandardDeckCheckTest {
    private record Reply(int code, JsonObject json) { }

    public static void main(String[] args) throws Exception {
        Path res = Path.of(args[0]).toAbsolutePath();
        Path temp = Files.createTempDirectory(Path.of(args[1]).toAbsolutePath(), "standard-decks-");
        // Llanowar Elves' older printing is legal because it has a Standard printing in this pinned catalog.
        Path valid = write(temp, "valid", "Deck\r\n59 Forest\r\n1 Llanowar Elves (M19) 314\r\n");
        Path rotated = write(temp, "rotated", "Deck\n59 Forest\n1 Sol Ring (C21) 263\n");
        Path banned = write(temp, "banned", "Deck\n59 Forest\n1 Badgermole Cub (TLA) 167\n");
        Path copies = write(temp, "copies", "Deck\n56 Forest\n4 Llanowar Elves\n\nSideboard\n1 Llanowar Elves\n");
        Path shortDeck = write(temp, "short", "Deck\n59 Forest\n");
        Path hasCommander = write(temp, "commander-section", "Commander\n1 Omnath, Locus of Mana\nDeck\n60 Forest\n");
        Path hugeCount = write(temp, "outside-int-range", "Deck\n999999999999 Forest\n");

        Reply standard = call(temp, "--format", "Standard", res.toString(), valid.toString(), rotated.toString(),
                banned.toString(), copies.toString(), shortDeck.toString(), hasCommander.toString(),
                hugeCount.toString(), temp.resolve("missing.txt").toString());
        require(standard.code == 0, standard);
        require("Standard".equals(standard.json.get("format").getAsString()), standard);
        require(sha256(res.resolve("formats/Sanctioned/Standard.txt")).equals(standard.json.get("catalogSha256").getAsString()), standard);
        var results = standard.json.getAsJsonArray("decks");
        require(results.size() == 8, results);
        var accepted = results.get(0).getAsJsonObject();
        require(accepted.get("ok").getAsBoolean() && accepted.get("cards").getAsInt() == 60, accepted);
        require(sha256(valid).equals(accepted.get("deckSha256").getAsString()), accepted);
        problem(results.get(1).getAsJsonObject(), "Sol Ring");
        problem(results.get(2).getAsJsonObject(), "Badgermole Cub");
        problem(results.get(3).getAsJsonObject(), "copies");
        problem(results.get(4).getAsJsonObject(), "at least");
        problem(results.get(5).getAsJsonObject(), "cannot have commanders");
        problem(results.get(6).getAsJsonObject(), "integer range");
        require(results.get(7).getAsJsonObject().has("error") && !results.get(7).getAsJsonObject().has("ok"), results.get(7));
        System.out.println("PASS Standard: valid reprint, rotated, banned, sideboard copies, minimum size, wrong section, malformed count, missing file");

        Reply unknown = call(temp, "--format", "Modern", res.toString(), valid.toString());
        require(unknown.code == 2 && unknown.json.has("error") && !unknown.json.has("decks"), unknown);
        Reply missingCatalog = call(temp, "--format", "Standard", temp.toString(), valid.toString());
        require(missingCatalog.code != 0 && missingCatalog.json.has("error") && !missingCatalog.json.has("decks"), missingCatalog);
        System.out.println("PASS Explicit format and missing catalog fail closed");

        Path commander = write(temp, "legacy", "Commander\n1 Omnath, Locus of Mana (WWK) 107\nDeck\n99 Forest\n");
        Reply oldSingle = call(temp, res.toString(), commander.toString());
        oldShape(oldSingle.json, commander, true);
        require(oldSingle.code == 0 && oldSingle.json.get("cards").getAsInt() == 100, oldSingle);
        Reply oldBatch = call(temp, res.toString(), commander.toString(), valid.toString());
        require(oldBatch.code == 0 && oldBatch.json.keySet().equals(java.util.Set.of("decks")), oldBatch);
        oldShape(oldBatch.json.getAsJsonArray("decks").get(0).getAsJsonObject(), commander, true);
        oldShape(oldBatch.json.getAsJsonArray("decks").get(1).getAsJsonObject(), valid, false);
        System.out.println("PASS Legacy Commander single/batch protocol and conformance");
    }

    private static void oldShape(JsonObject value, Path file, boolean ok) {
        require(value.keySet().equals(java.util.Set.of("file", "ok", "cards", "problems")), value);
        require(value.get("file").getAsString().equals(file.toString()) && value.get("ok").getAsBoolean() == ok, value);
    }

    private static void problem(JsonObject value, String message) {
        require(!value.get("ok").getAsBoolean() && value.getAsJsonArray("problems").toString().contains(message), value);
    }

    private static Path write(Path folder, String name, String text) throws Exception {
        return Files.writeString(folder.resolve(name + ".txt"), text, StandardCharsets.UTF_8);
    }

    private static String sha256(Path path) throws Exception {
        return Base64.getEncoder().encodeToString(MessageDigest.getInstance("SHA-256").digest(Files.readAllBytes(path)));
    }

    private static Reply call(Path temp, String... args) throws Exception {
        var command = new ArrayList<>(List.of(Path.of(System.getProperty("java.home"), "bin", "java").toString(),
                "-Djava.io.tmpdir=" + temp, "-Dfile.encoding=UTF-8", "-cp", System.getProperty("java.class.path"),
                "mtgbridge.DeckCheck"));
        command.addAll(List.of(args));
        Process proc = new ProcessBuilder(command).redirectError(ProcessBuilder.Redirect.INHERIT).start();
        String out = new String(proc.getInputStream().readAllBytes(), StandardCharsets.UTF_8).strip();
        int code = proc.waitFor();
        return new Reply(code, JsonParser.parseString(out).getAsJsonObject());
    }

    private static void require(boolean condition, Object observed) {
        if (!condition) throw new AssertionError("Unexpected reply: " + observed);
    }
}
