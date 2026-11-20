package mtgbridge;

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
 *   1 Kozilek, the Great Distortion
 *
 *   Deck
 *   1 Sol Ring
 *   30 Wastes
 *
 * Set codes at the end of a line, like "1 Sol Ring (C21) 263", are ignored.
 * Lines starting with "//" are comments.
 */
public class DeckText {

    // "1 Sol Ring (C21) 263"  ->  count = 1, name = "Sol Ring"
    private static final Pattern LINE = Pattern.compile("^(\\d+)x?\\s+(.+?)(\\s+\\([A-Za-z0-9]+\\)(\\s+\\S+)?)?\\s*$");

    public static Deck read(File file) throws Exception {
        String name = file.getName().replaceFirst("\\.txt$", "");
        Deck deck = new Deck(name);
        DeckSection section = DeckSection.Main;
        List<String> unknown = new ArrayList<>();
        int total = 0;

        for (String raw : Files.readAllLines(file.toPath())) {
            String line = raw.trim();
            if (line.isEmpty() || line.startsWith("//")) continue;

            // Section headers
            if (line.equalsIgnoreCase("Commander")) { section = DeckSection.Commander; continue; }
            if (line.equalsIgnoreCase("Deck"))      { section = DeckSection.Main; continue; }
            if (line.equalsIgnoreCase("Sideboard")) { section = DeckSection.Sideboard; continue; }

            Matcher m = LINE.matcher(line);
            if (!m.matches()) {
                System.out.println("Skipping line I don't understand: " + line);
                continue;
            }
            int count = Integer.parseInt(m.group(1));
            String cardName = m.group(2).trim();

            if (HeadlessMatch.findCard(cardName) == null) {
                unknown.add(cardName);
                continue;
            }
            deck.getOrCreate(section).add(cardName, count);
            if (section != DeckSection.Sideboard) total += count;
        }

        if (!unknown.isEmpty()) {
            System.out.println("Deck '" + name + "': these cards weren't found and were left out: " + unknown);
        }
        if (deck.getCommanders().isEmpty()) {
            System.out.println("Deck '" + name + "' has no Commander section - can't start a Commander game.");
            return null;
        }
        System.out.println("Deck '" + name + "' loaded: " + total + " cards, commander: " + deck.getCommanders().get(0).getName());
        return deck;
    }
}
