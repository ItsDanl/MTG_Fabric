package mtgbridge.human;

import com.google.gson.JsonArray;
import com.google.gson.JsonObject;

import java.util.List;

/** A new v2 payload for each screen. Owners are connection identities, never names, list indices or seat claims. */
final class DeckDiagnostics<C> {
    private final C author;
    private final String seat;
    private final String name;
    private final List<String> problems;

    DeckDiagnostics(C author, int seatNumber, String name, List<String> problems) {
        this.author = author;
        this.seat = "Seat " + seatNumber;
        this.name = name;
        this.problems = List.copyOf(problems);
    }

    private boolean authoredBy(C viewer) {
        return author != null && author == viewer;
    }

    JsonObject errorFor(C viewer) {
        JsonObject error = new JsonObject();
        error.addProperty("type", "error");
        error.addProperty("title", "Deck problem");
        error.addProperty("message", authoredBy(viewer) && !problems.isEmpty()
                ? String.join(" ", problems) : seat + " could not load a deck.");
        return error;
    }

    private JsonObject entryFor(C viewer) {
        boolean redact = !problems.isEmpty() && !authoredBy(viewer);
        JsonObject entry = new JsonObject();
        entry.addProperty("name", redact ? seat : name);
        JsonArray messages = new JsonArray();
        if (redact) messages.add("Deck loaded with warnings.");
        else problems.forEach(messages::add);
        entry.add("problems", messages);
        return entry;
    }

    static <C> JsonObject reportFor(C viewer, List<DeckDiagnostics<C>> decks) {
        JsonArray entries = new JsonArray();
        for (DeckDiagnostics<C> deck : decks) entries.add(deck.entryFor(viewer));
        JsonObject report = new JsonObject();
        report.addProperty("type", "deckReport");
        report.add("decks", entries);
        return report;
    }
}
