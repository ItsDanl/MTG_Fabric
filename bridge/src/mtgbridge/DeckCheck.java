package mtgbridge;

import com.google.gson.JsonArray;
import com.google.gson.JsonObject;
import forge.deck.Deck;
import forge.deck.DeckFormat;

import java.io.File;
import java.util.ArrayList;
import java.util.List;

/**
 * Checks deck files with Forge: unknown cards (DeckText) and Forge's own Commander rules
 * (DeckFormat.Commander: deck size, singleton, colour identity, banned cards, legal commander).
 * One deck prints one JSON line: {"file":"...","ok":true|false,"cards":100,"problems":["..."]}.
 * Several decks (one Forge start for all) print one line: {"decks":[ ...one object per deck... ]}.
 *
 * Usage: java -cp mtg-bridge.jar mtgbridge.DeckCheck <forge-res-folder> <deck.txt> [<deck.txt> ...]
 */
public class DeckCheck {

    public static void main(String[] args) throws Exception {
        if (args.length > 0 && "--format".equals(args[0])) {
            System.exit(StandardDeckCheck.run(args));
            return;
        }
        if (args.length < 2) {
            System.out.println("Usage: DeckCheck <forge-res-folder> <deck.txt> [<deck.txt> ...]");
            return;
        }
        String res = args[0].endsWith("/") ? args[0] : args[0] + "/";
        java.io.PrintStream out = System.out;
        System.setOut(new java.io.PrintStream(java.io.OutputStream.nullOutputStream())); // Forge's loading chatter
        HeadlessMatch.startEngine(res);
        CustomContent.loadCustomCards("content/custom_cards");

        JsonArray all = new JsonArray();
        for (int i = 1; i < args.length; i++) all.add(check(args[i]));
        System.setOut(out);
        if (all.size() == 1) {
            System.out.println(all.get(0));
        } else {
            JsonObject result = new JsonObject();
            result.add("decks", all);
            System.out.println(result);
        }
        System.exit(0);
    }

    private static JsonObject check(String file) {
        List<String> problems = new ArrayList<>();
        Deck deck;
        try {
            deck = DeckText.read(new File(file), problems);
        } catch (Exception e) {
            deck = null;
            problems.add("Could not read the deck: " + e.getMessage());
        }
        int cards = 0;
        if (deck != null) {
            cards = deck.getMain().countAll() + deck.getCommanders().size();
            String rules = DeckFormat.Commander.getDeckConformanceProblem(deck);
            if (rules != null) problems.add(rules);
        }
        JsonObject result = new JsonObject();
        result.addProperty("file", file);
        result.addProperty("ok", deck != null && problems.isEmpty());
        result.addProperty("cards", cards);
        JsonArray list = new JsonArray();
        problems.forEach(list::add);
        result.add("problems", list);
        return result;
    }

    /** Why this deck text can't be played in Commander (empty = it can): the same rules as {@link #check}. */
    public static List<String> problems(List<String> lines) {
        List<String> problems = new ArrayList<>();
        Deck deck = DeckText.read("Lobby deck", lines, problems);
        String rules = deck == null ? null : DeckFormat.Commander.getDeckConformanceProblem(deck);
        if (rules != null) problems.add(rules);
        return problems;
    }
}
