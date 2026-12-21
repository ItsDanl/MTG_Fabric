package mtgbridge;

import java.util.Set;
import java.util.function.Function;

/** Offline lookup-policy test: no Forge engine, process, socket or billing/service dependencies. */
public final class DeckNameSpellingTest {
    static int cases;
    static void eq(String expected, String actual) {
        if (!java.util.Objects.equals(expected, actual)) throw new AssertionError(expected + " != " + actual);
        cases++;
    }
    public static void main(String[] args) {
        String rules = "Ratonhnhak\u00e9:ton", printed = "Ratonhnhak\u00e9\ua789ton";
        var catalog = Set.of(rules, "Sol Ring", "Other:Thing", "Front");
        for (var s : new String[]{printed, rules, "Ratonhnhake\u0301:ton", "Ratonhnhake\u0301\ua789ton", "Ratonhnhake:ton", "Ratonhnhake\ua789ton"})
            eq(rules, DeckText.forgeName(s, Function.identity(), catalog::contains));
        for (var s : new String[]{"Other\ua789Thing", "Ratonhnhake-ton", "Ratonhnhake::ton"})
            eq(null, DeckText.forgeName(s, Function.identity(), catalog::contains));
        eq(printed, DeckText.forgeName(printed, Function.identity(), Set.of(printed, rules)::contains));
        eq(null, DeckText.forgeName(printed, Function.identity(), Set.<String>of()::contains));
        eq("Sol Ring", DeckText.forgeName("Sol Ring", Function.identity(), catalog::contains));
        eq("Front", DeckText.forgeName("Front / Back", Function.identity(), catalog::contains));
        eq("Sol Ring", DeckText.forgeName("Flavor title", n -> "Sol Ring", catalog::contains));
        System.out.println(cases + " deck-title lookup cases passed");
    }
}