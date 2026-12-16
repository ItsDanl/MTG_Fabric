package mtgbridge;

import forge.game.GameFormat;

import java.io.File;
import java.io.IOException;
import java.nio.charset.StandardCharsets;
import java.nio.file.Files;
import java.nio.file.LinkOption;
import java.nio.file.Path;
import java.security.MessageDigest;
import java.util.Base64;
import java.util.HexFormat;

/** Native Forge parser for exactly the installed sanctioned catalog, never the merged user-format registry. */
public final class BundledStandardCatalog {
    private static final String CATALOG = "formats/Sanctioned/Standard.txt";
    // SHA-256 with LF line endings for vendor/forge 24b9d966. Update with the reviewed Forge pin, never from user input.
    private static final String LOCAL_STANDARD_PIN = "9fedc0d18436fb8c5ab4bbcbdc6346ac41cde1549e7d0bc16eb358e7fb4f855f";

    private BundledStandardCatalog() { }

    public record Loaded(GameFormat format, String catalogSha256) { }

    public static Loaded read(Path res) throws Exception {
        return read(res, () -> {});
    }

    /** Snapshot the exact file before initializing Forge, then confirm it did not change while opening it. */
    public static Loaded read(Path res, Runnable initializeForge) throws Exception {
        return read(res, false, initializeForge);
    }

    /** The local rules process is tied to the reviewed vendor catalog, not just any same-named format file. */
    public static GameFormat readPinned(Path res, Runnable initializeForge) throws Exception {
        return read(res, true, initializeForge).format();
    }

    private static Loaded read(Path res, boolean requirePin, Runnable initializeForge) throws Exception {
        Path root = res.toAbsolutePath().normalize();
        Path file = root.resolve(CATALOG);
        if (requirePin && (!Files.isRegularFile(file, LinkOption.NOFOLLOW_LINKS) || !file.equals(file.toRealPath())
                || Files.size(file) > 16_384)) throw new IOException("Pinned Standard catalog is unavailable.");
        byte[] before = Files.readAllBytes(file);
        if (requirePin) {
            byte[] canonical = new String(before, StandardCharsets.UTF_8).replace("\r\n", "\n")
                    .getBytes(StandardCharsets.UTF_8);
            if (!MessageDigest.isEqual(sha256(canonical), HexFormat.of().parseHex(LOCAL_STANDARD_PIN)))
                throw new IOException("Standard catalog does not match the reviewed Forge pin.");
        }
        initializeForge.run();
        var reader = new Reader(root.resolve("formats").toFile());
        GameFormat format = reader.readFile(file.toFile());
        if (format == null || !"Standard".equals(format.getName())
                || format.getFormatType() != GameFormat.FormatType.SANCTIONED
                || format.getFormatSubType() != GameFormat.FormatSubType.STANDARD
                || !"Sanctioned".equals(format.getFolder()) || format.getAllowedSetCodes().isEmpty()) {
            throw new IOException("Bundled Standard catalog is incomplete or not sanctioned Standard.");
        }
        // The native reader opens the file itself. Do not return a verdict for a catalog changed during loading.
        if (!MessageDigest.isEqual(before, Files.readAllBytes(file)))
            throw new IOException("Bundled Standard catalog changed during validation.");
        return new Loaded(format, Base64.getEncoder().encodeToString(sha256(before)));
    }

    private static byte[] sha256(byte[] input) throws Exception {
        return MessageDigest.getInstance("SHA-256").digest(input);
    }

    private static final class Reader extends GameFormat.Reader {
        Reader(File root) { super(root, null, false); }
        GameFormat readFile(File file) { return super.read(file); }
    }
}
