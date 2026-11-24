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
 * Lines starting with "//" are comments.
 */
public class DeckText {

    // "1 Sol Ring (C21) 263"  ->  count 1, name "Sol Ring", set "C21", number "263"
    private static final Pattern LINE = Pattern.compile("^(\\d+)x?\\s+(.+?)(?:\\s+\\(([A-Za-z0-9]+)\\)(?:\\s+(\\S+))?)?\\s*$");

    /** Reads the deck and prints any problems. Returns null if the deck can't be played. */
    public static Deck read(File file) throws Exception {
        List<String> problems = new ArrayList<>();
        Deck deck = read(file, problems);
        for (String p : problems) System.out.println("Deck '" + file.getName() + "': " + p);
        return deck;
    }

    /** Reads the deck; problems for the player (unknown cards, unreadable lines) are added to {@code problems}. */
    public static Deck read(File file, List<String> problems) throws Exception {
        return read(file.getName().replaceFirst("\\.txt$", ""), Files.readAllLines(file.toPath()), problems);
    }

    /** Reads a deck from its text lines (e.g. sent by a remote player). Returns null if it can't be played. */
    public static Deck read(String name, List<String> lines, List<String> problems) {
        Deck deck = new Deck(name);
        DeckSection section = DeckSection.Main;
        List<String> unknown = new ArrayList<>();
        int total = 0;

        for (String raw : lines) {
            String line = raw.trim();
            if (line.isEmpty() || line.startsWith("//")) continue;

            if (line.equalsIgnoreCase("Commander")) { section = DeckSection.Commander; continue; }
            if (line.equalsIgnoreCase("Deck"))      { section = DeckSection.Main; continue; }
            if (line.equalsIgnoreCase("Sideboard")) { section = DeckSection.Sideboard; continue; }

            Matcher m = LINE.matcher(line);
            if (!m.matches()) {
                problems.add("Line not understood: " + line);
                continue;
            }
            int count = Integer.parseInt(m.group(1));
            String cardName = m.group(2).trim();
            String set = m.group(3), number = m.group(4);

            if (HeadlessMatch.findCard(cardName) == null) {
                unknown.add(cardName);
                continue;
            }
            // Forge's card request format "Name|SET|number" selects a printing; fall back to any printing.
            String request = cardName;
            if (set != null && StaticData.instance().getCommonCards().getCard(cardName, set, number) != null)
                request = cardName + "|" + set + (number != null ? "|" + number : "");
            deck.getOrCreate(section).add(request, count);
            if (section != DeckSection.Sideboard) total += count;
        }

        if (!unknown.isEmpty()) problems.add("Cards not found (left out): " + String.join(", ", unknown));
        if (deck.getCommanders().isEmpty()) {
            problems.add("No Commander section - a Commander game needs one.");
            return null;
        }
        System.out.println("Deck '" + name + "' loaded: " + total + " cards, commander: " + deck.getCommanders().get(0).getName());
        return deck;
    }
}
