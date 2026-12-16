package mtgbridge.human;

import com.google.gson.JsonArray;
import com.google.gson.JsonObject;

import java.util.List;

/** Synthetic, in-memory v2 serializer check. No Forge, socket, actual deck or profile access. */
public final class DeckDiagnosticsTest {
    public static void main(String[] args) {
        // Equal labels must not grant access. A replaced connection is also a new identity.
        String first = new String("duplicate"), second = new String("duplicate"), replacement = new String("duplicate");
        var a = new DeckDiagnostics<>(first, 1, "FIRST_NAME", List.of("Line not understood: FIRST_LINE", "FIRST_CARD"));
        var file = new DeckDiagnostics<String>(null, 2, "FILE_PRIVATE", List.of("FILE_LINE"));
        var b = new DeckDiagnostics<>(second, 3, "SECOND_NAME", List.of("SECOND_CARD"));
        var valid = new DeckDiagnostics<>(first, 4, "Public deck", List.of());
        var decks = List.of(a, file, b, valid);
        JsonObject mine = DeckDiagnostics.reportFor(first, decks);
        JsonObject theirs = DeckDiagnostics.reportFor(second, decks);
        JsonObject replaced = DeckDiagnostics.reportFor(replacement, decks);
        check("deckReport".equals(mine.get("type").getAsString()), "v2 report");
        JsonArray entries = mine.getAsJsonArray("decks");
        check(entries.size() == 4, "one row per seat, including non-human seats");
        check(entries.get(0).getAsJsonObject().getAsJsonArray("problems").size() == 2, "owner details");
        check(mine.toString().contains("FIRST_LINE") && mine.toString().contains("FIRST_CARD"), "owner text");
        check(theirs.toString().contains("SECOND_CARD"), "second owner text");
        check(!mine.toString().contains("SECOND_") && !theirs.toString().contains("FIRST_"), "other seat redacted");
        check(!replaced.toString().contains("FIRST_") && !replaced.toString().contains("SECOND_"), "new identity");
        for (JsonObject payload : List.of(mine, theirs, replaced)) {
            check(!payload.toString().contains("FILE_"), "unattributed file");
            var rows = payload.getAsJsonArray("decks");
            check("Seat 2".equals(rows.get(1).getAsJsonObject().get("name").getAsString()), "file seat");
            check(rows.get(1).getAsJsonObject().getAsJsonArray("problems").size() == 1, "generic warning retained");
            check("Public deck".equals(rows.get(3).getAsJsonObject().get("name").getAsString()), "valid name");
            check(rows.get(3).getAsJsonObject().getAsJsonArray("problems").size() == 0, "valid shape");
        }
        check(a.errorFor(first).get("message").getAsString().contains("FIRST_LINE"), "owner fatal");
        JsonObject other = a.errorFor(second);
        check("error".equals(other.get("type").getAsString()) && "Deck problem".equals(other.get("title").getAsString()), "v2 fatal");
        check(!other.toString().contains("FIRST_") && other.get("message").getAsString().contains("Seat 1"), "other fatal");
        check(!file.errorFor(null).toString().contains("FILE_"), "null identity cannot receive private data");
        check(!DeckDiagnostics.reportFor(null, decks).toString().contains("FILE_"), "null report");
        System.out.println("PASS per-connection deck warning and fatal audiences");
    }

    private static void check(boolean ok, String message) {
        if (!ok) throw new AssertionError(message);
    }
}
