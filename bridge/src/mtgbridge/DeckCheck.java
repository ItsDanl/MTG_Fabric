package mtgbridge;

import com.google.gson.JsonArray;
import com.google.gson.JsonObject;
import forge.deck.Deck;
import forge.deck.DeckFormat;

import java.io.File;
import java.util.ArrayList;
import java.util.List;

/**
 * Checks a deck file with Forge: unknown cards (DeckText) and Forge's own Commander rules
 * (DeckFormat.Commander: deck size, singleton, colour identity, banned cards, legal commander).
 * Prints one JSON line: {"ok":true|false,"cards":100,"problems":["..."]}.
 *
 * Usage: java -cp mtg-bridge.jar mtgbridge.DeckCheck <forge-res-folder> <deck.txt>
 */
public class DeckCheck {

    public static void main(String[] args) throws Exception {
        if (args.length < 2) {
            System.out.println("Usage: DeckCheck <forge-res-folder> <deck.txt>");
            return;
        }
        String res = args[0].endsWith("/") ? args[0] : args[0] + "/";
        java.io.PrintStream out = System.out;
        System.setOut(new java.io.PrintStream(java.io.OutputStream.nullOutputStream())); // Forge's loading chatter
        HeadlessMatch.startEngine(res);
        CustomContent.loadCustomCards("content/custom_cards");

        List<String> problems = new ArrayList<>();
        Deck deck = DeckText.read(new File(args[1]), problems);
        int cards = 0;
        if (deck != null) {
            cards = deck.getMain().countAll() + deck.getCommanders().size();
            String rules = DeckFormat.Commander.getDeckConformanceProblem(deck);
            if (rules != null) problems.add(rules);
        }
        JsonObject result = new JsonObject();
        result.addProperty("ok", deck != null && problems.isEmpty());
        result.addProperty("cards", cards);
        JsonArray list = new JsonArray();
        problems.forEach(list::add);
        result.add("problems", list);
        System.setOut(out);
        System.out.println(result);
        System.exit(0);
    }
}
