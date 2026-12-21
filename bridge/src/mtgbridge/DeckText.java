package mtgbridge;

import forge.StaticData;
import forge.deck.Deck;
import forge.deck.DeckSection;

import java.io.File;
import java.nio.file.Files;
import java.util.ArrayList;
import java.util.List;
import java.util.regex.Matcher;
import java.util.regex.Pattern;

/**
 * Reads a deck from text in Moxfield's "Export for MTG Arena" format:
 *
 *   Commander
 *   1 Kozilek, the Great Distortion (CMM) 2
 *
 *   Deck
 *   1 Sol Ring (C21) 263
 *   30 Wastes
 *
 * "(SET) number" picks that printing when Forge has it; otherwise any printing is used.
 * Lines starting with "//" are comments. Also accepted (Moxfield's other exports): finish marks like "*F*",
 * headers with a colon ("SIDEBOARD:"), and two-faced names written with one slash ("Fire / Ice").
 */
public class DeckText {

    // "1 Sol Ring (C21) 263"  ->  count 1, name "Sol Ring", set "C21", number "263"
    private static final Pattern LINE = Pattern.compile("^(\\d+)x?\\s+(.+?)(?:\\s+\\(([A-Za-z0-9]+)\\)(?:\\s+(\\S+))?)?\\s*$");
    // Finish marks after the collector number: "*F*" (foil), "*E*" (etched)...
    private static final Pattern FINISH = Pattern.compile("(\\s+\\*[A-Za-z]+\\*)+$");

    /** Reads the deck and prints any problems. Returns null if the deck can't be played. */
    public static Deck read(File file) throws Exception {
        List<String> problems = new ArrayList<>();
        Deck deck = read(file, problems);
        for (String p : problems) System.out.println("Deck '" + file.getName() + "': " + p);
        return deck;
    }

    /** Reads the deck; problems for the player (unknown cards, unreadable lines) are added to {@code problems}. */
    public static Deck read(File file, List<String> problems) throws Exception {
        return read(file, problems, true);
    }

    /**
     * Reads a deck file: Forge's own .dck format (campaign enemies and starter decks) or a text list.
     * {@code needsCommander} = false for Campaign fights (40-card decks, no commander).
     */
    public static Deck read(File file, List<String> problems, boolean needsCommander) throws Exception {
        if (file.getName().toLowerCase().endsWith(".dck")) {
            Deck d = forge.deck.io.DeckSerializer.fromFile(file);
            if (d == null) problems.add("Not a readable Forge deck: " + file.getName());
            return d;
        }
        return read(file.getName().replaceFirst("\\.txt$", ""), Files.readAllLines(file.toPath()), problems, needsCommander);
    }

    public static Deck read(String name, List<String> lines, List<String> problems) {
        return read(name, lines, problems, true);
    }

    /** Reads a deck from its text lines (e.g. sent by a remote player). Returns null if it can't be played. */
    public static Deck read(String name, List<String> lines, List<String> problems, boolean needsCommander) {
        Deck deck = new Deck(name);
        DeckSection section = DeckSection.Main;
        List<String> unknown = new ArrayList<>();
        int total = 0;

        for (String raw : lines) {
            String line = FINISH.matcher(raw.trim()).replaceFirst("");
            if (line.isEmpty() || line.startsWith("//")) continue;

            String header = line.endsWith(":") ? line.substring(0, line.length() - 1).trim() : line;
            if (header.equalsIgnoreCase("Commander")) { section = DeckSection.Commander; continue; }
            if (header.equalsIgnoreCase("Deck"))      { section = DeckSection.Main; continue; }
            if (header.equalsIgnoreCase("Sideboard")) { section = DeckSection.Sideboard; continue; }

            Matcher m = LINE.matcher(line);
            if (!m.matches()) {
                problems.add("Line not understood: " + line);
                continue;
            }
            int count = Integer.parseInt(m.group(1));
            String cardName = forgeName(m.group(2).trim());
            String set = m.group(3), number = m.group(4);

            if (cardName == null) {
                unknown.add(m.group(2).trim());
                continue;
            }
            // A bare numeric field in Forge's text syntax can be an art index.
            // Resolve the actual collector number before adding the PaperCard.
            var printing = set != null && number != null
                    ? StaticData.instance().getCommonCards().getCard(cardName, set, number) : null;
            if (printing != null) deck.getOrCreate(section).add(printing, count);
            else deck.getOrCreate(section).add(cardName + (set == null ? "" : "|" + set), count);
            if (section != DeckSection.Sideboard) total += count;
        }

        if (!unknown.isEmpty()) problems.add("Cards not found (left out): " + String.join(", ", unknown));
        if (!needsCommander) {
            System.out.println("Deck '" + name + "' loaded: " + total + " cards");
            return deck;
        }
        if (deck.getCommanders().isEmpty()) {
            problems.add("No Commander section - a Commander game needs one.");
            return null;
        }
        System.out.println("Deck '" + name + "' loaded: " + total + " cards, commander: " + deck.getCommanders().get(0).getName());
        return deck;
    }

    /**
     * Forge's name for a card as written in a list, or null if Forge doesn't have it. Two-faced cards may be written
     * "A / B" or "A // B"; Forge names split cards "A // B" and the others by their front face.
     */
    static String forgeName(String written) {
        return forgeName(written, CardAliases::canonical, n -> HeadlessMatch.findCard(n) != null);
    }

    // Same lookup policy for file and multiplayer deck text; keep the engine out of the policy tests.
    static String forgeName(String written, java.util.function.Function<String, String> titleAlias,
                            java.util.function.Predicate<String> exists) {
        String name = written.replaceAll("\\s+/{1,2}\\s+", " // ");
        // Lazy Forge only registers print nicknames after the base card has loaded.
        String base = titleAlias.apply(name);
        if (exists.test(base)) return base;
        // Forge 24b9d96 spells ACR 62/150/244 with an ASCII colon. Only accept verified
        // forms of this title; do not strip punctuation or diacritics from unrelated cards.
        String rules = "Ratonhnhak\u00e9:ton";
        if ((base.equalsIgnoreCase("Ratonhnhak\u00e9\ua789ton")
                || base.equalsIgnoreCase("Ratonhnhake\u0301:ton")
                || base.equalsIgnoreCase("Ratonhnhake\u0301\ua789ton")
                || base.equalsIgnoreCase("Ratonhnhake:ton")
                || base.equalsIgnoreCase("Ratonhnhake\ua789ton")) && exists.test(rules)) return rules;
        int slash = name.indexOf(" // ");
        if (slash > 0 && exists.test(name.substring(0, slash))) return name.substring(0, slash);
        return null;
    }
}
