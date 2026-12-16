package mtgbridge;

import com.google.gson.JsonArray;
import com.google.gson.JsonObject;
import forge.deck.Deck;
import forge.deck.DeckFormat;
import forge.game.GameFormat;

import java.io.File;
import java.io.OutputStream;
import java.io.PrintStream;
import java.nio.charset.StandardCharsets;
import java.nio.file.Files;
import java.nio.file.Path;
import java.security.MessageDigest;
import java.util.ArrayList;
import java.util.Base64;
import java.util.List;

/** An explicit check against the installed, bundled Standard catalog, not live tournament data. */
final class StandardDeckCheck {
    private static final String FORMAT = "Standard";
    private static final String CATALOG = "formats/Sanctioned/Standard.txt";

    private StandardDeckCheck() { }

    /** Unlike the legacy Commander endpoint, always returns an envelope, even for one deck. */
    static int run(String[] args) {
        JsonObject result = new JsonObject();
        if (args.length > 1) result.addProperty("format", args[1]);
        if (args.length < 4 || !FORMAT.equals(args[1])) {
            result.addProperty("error", args.length < 4
                    ? "Usage: DeckCheck --format Standard <forge-res-folder> <deck.txt> [<deck.txt> ...]"
                    : "Unsupported explicit deck format: " + args[1]);
            System.out.println(result);
            return 2;
        }

        PrintStream originalOut = System.out;
        try (var quiet = new PrintStream(OutputStream.nullOutputStream())) {
            System.setOut(quiet);
            Path res = Path.of(args[2]).toAbsolutePath().normalize();
            Path catalog = res.resolve(CATALOG);
            byte[] catalogBytes = Files.readAllBytes(catalog);
            HeadlessMatch.startEngine(res.toString().replace('\\', '/') + "/");
            GameFormat standard = new BundledCatalog(res.resolve("formats").toFile()).readOne(catalog.toFile());
            if (standard == null || !FORMAT.equals(standard.getName())
                    || standard.getFormatType() != GameFormat.FormatType.SANCTIONED
                    || standard.getFormatSubType() != GameFormat.FormatSubType.STANDARD
                    || standard.getAllowedSetCodes().isEmpty()) {
                throw new IllegalStateException("Bundled Standard catalog is incomplete or not sanctioned Standard.");
            }
            // The native reader opens the file itself. Do not return a verdict for a catalog changed during loading.
            if (!MessageDigest.isEqual(catalogBytes, Files.readAllBytes(catalog)))
                throw new IllegalStateException("Bundled Standard catalog changed during validation.");

            JsonArray checked = new JsonArray();
            for (int i = 3; i < args.length; i++) checked.add(check(args[i], standard));
            result.addProperty("catalogSha256", sha256(catalogBytes));
            result.add("decks", checked);
        } catch (Exception e) {
            result.addProperty("error", "Could not check Standard against the bundled Forge catalog: " + e.getMessage());
        } finally {
            System.setOut(originalOut);
        }
        originalOut.println(result);
        return result.has("error") ? 1 : 0;
    }

    /** Use the native reader for exactly one shipped file. No user-format scan or custom card registration. */
    private static final class BundledCatalog extends GameFormat.Reader {
        BundledCatalog(File formats) { super(formats, null, false); }
        GameFormat readOne(File catalog) { return super.read(catalog); }
    }

    private static JsonObject check(String file, GameFormat standard) throws Exception {
        JsonObject result = new JsonObject();
        result.addProperty("file", file);
        if (!file.toLowerCase(java.util.Locale.ROOT).endsWith(".txt")) {
            result.addProperty("error", "Explicit Standard checks take a plain-text deck list (.txt).");
            return result;
        }

        String text;
        try {
            text = Files.readString(Path.of(file), StandardCharsets.UTF_8);
        } catch (java.io.IOException e) {
            result.addProperty("error", "Could not read the deck: " + e.getMessage());
            return result;
        }

        List<String> problems = new ArrayList<>();
        Deck deck;
        try {
            deck = DeckText.read(Path.of(file).getFileName().toString(), text.lines().toList(), problems, false);
        } catch (NumberFormatException e) {
            deck = null;
            problems.add("A card count is outside the supported integer range.");
        }
        if (deck != null) {
            if (!deck.getCommanders().isEmpty()) problems.add("A Standard deck cannot have commanders.");
            String structure = DeckFormat.Constructed.getDeckConformanceProblem(deck);
            if (structure != null) problems.add(structure);
            String legality = standard.getDeckConformanceProblem(deck);
            if (legality != null) problems.add(legality);
        }
        result.addProperty("deckSha256", sha256(text.getBytes(StandardCharsets.UTF_8)));
        result.addProperty("ok", deck != null && problems.isEmpty());
        result.addProperty("cards", deck == null ? 0 : deck.getMain().countAll());
        JsonArray list = new JsonArray();
        problems.forEach(list::add);
        result.add("problems", list);
        return result;
    }

    private static String sha256(byte[] bytes) throws Exception {
        return Base64.getEncoder().encodeToString(MessageDigest.getInstance("SHA-256").digest(bytes));
    }
}
