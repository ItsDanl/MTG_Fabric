package mtgbridge.human;

/** Pure budget checks: no Forge model, expanded collections, listening socket, or game initialization. */
public final class LocalStandardDeckBoundsTest {
    public static void main(String[] args) {
        accepts(60, "Deck\n60 Mountain\n");
        accepts(61, "// normal export\nDeck:\n60 Mountain\n\nSIDEBOARD:\n1x Shock (MKM) 144 *F*\n");
        accepts(256, "Deck\n242 Mountain\nSideboard\n14 Plains\n");
        accepts(256, "Deck\n256 Mountain\n");
        rejects("at most 256", "Deck\n257 Mountain\n");
        rejects("at most 256", "Deck\n250 Mountain\nSideboard:\n7 Plains\n");
        rejects("at most 256", "64 Mountain\nSideboard:\n64 Plains\nDeck\n128 Mountain\nSideboard\n1 Plains\n");
        rejects("at most 256", "Deck\n129 Mountain\n129 Mountain\n");
        // Overflow is pure text only and is never submitted to Forge or materialized as a deck.
        rejects("at most 256", "Deck\n9223372036854775808 Mountain\n");
        for (String entry : new String[] {"0 Mountain", "-1 Mountain", "+1 Mountain", "1.5 Mountain", "1x", "Mountain"}) {
            rejects("positive whole-card", "Deck\n" + entry);
        }
        rejects("Deck and Sideboard", "Commander:\n1 Mountain\nDeck\n60 Mountain\n");
        rejects("positive whole-card", "Companion:\n1 Mountain\nDeck\n60 Mountain\n");
        rejects("entry is too long", "Deck\n1 " + "a".repeat(513));
        System.out.println("PASS local Standard budget: 256 combined per deck, ordinary exports, checked quantities, sections and bounded entries");
    }

    private static void accepts(long expected, String fixture) {
        long observed = LocalStandardDeckBounds.countWithinLimit(fixture.lines().toList());
        if (observed != expected) throw new AssertionError("Expected " + expected + " but counted " + observed);
    }

    private static void rejects(String reason, String fixture) {
        try {
            LocalStandardDeckBounds.countWithinLimit(fixture.lines().toList());
        } catch (LocalStandardDeckBounds.Rejected expected) {
            if (expected.getMessage().contains(reason)) return;
            throw new AssertionError("Wrong budget rejection: " + expected.getMessage());
        }
        throw new AssertionError("Expected budget rejection: " + reason);
    }
}
