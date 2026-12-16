package mtgbridge.human;

import java.util.List;

/** Resource budget for the dedicated local Standard child, not a rule of the Standard format. */
final class LocalStandardDeckBounds {
    static final int MAX_CARDS_PER_DECK = 256;
    static final int MAX_SNAPSHOT_BYTES = 256 * 1024;
    private static final int MAX_ENTRY_LENGTH = 512;

    private LocalStandardDeckBounds() { }

    /**
     * Count the positive multiplicities before either snapshot is handed to any Forge deck collection.
     * Only Deck/Sideboard headers and the quantity prefix of DeckText's text grammar are used here.
     * Card syntax, names, sections, construction and rotation are still checked by DeckText and Forge.
     */
    static long countWithinLimit(List<String> lines) {
        long total = 0;
        for (String raw : lines) {
            String line = raw.trim();
            if (line.isEmpty() || line.startsWith("//")) continue;
            if (line.length() > MAX_ENTRY_LENGTH)
                throw new Rejected("A local Standard deck entry is too long.");

            String header = line.endsWith(":") ? line.substring(0, line.length() - 1).trim() : line;
            if ("Deck".equalsIgnoreCase(header) || "Sideboard".equalsIgnoreCase(header)) continue;
            if ("Commander".equalsIgnoreCase(header))
                throw new Rejected("Local Standard deck snapshots support Deck and Sideboard sections only.");

            int end = 0;
            while (end < line.length() && line.charAt(end) >= '0' && line.charAt(end) <= '9') end++;
            int following = end < line.length() && line.charAt(end) == 'x' ? end + 1 : end;
            if (end == 0 || following == line.length() || !isDeckSpace(line.charAt(following)))
                throw new Rejected("Local Standard deck entries require a positive whole-card quantity.");

            final long quantity;
            try {
                quantity = Long.parseLong(line, 0, end, 10);
            } catch (NumberFormatException overflow) {
                throw overLimit();
            }
            if (quantity <= 0) throw new Rejected("Local Standard deck entries require a positive whole-card quantity.");
            if (quantity > MAX_CARDS_PER_DECK) throw overLimit();
            total = Math.addExact(total, quantity); // operands are independently bounded even for repeated lines/sections
            if (total > MAX_CARDS_PER_DECK) throw overLimit();
        }
        return total;
    }

    private static boolean isDeckSpace(char value) {
        return value == ' ' || value == '\t' || value == '\f' || value == 0x0b;
    }

    private static Rejected overLimit() {
        return new Rejected("Local Standard supports at most " + MAX_CARDS_PER_DECK
                + " cards per deck, including its sideboard.");
    }

    static final class Rejected extends IllegalArgumentException {
        Rejected(String message) { super(message); }
    }
}
