package mtgbridge.human;

import com.google.gson.JsonElement;
import com.google.gson.JsonObject;

import java.util.HashSet;
import java.util.Set;

/** Spots a snapshot taken while Forge was moving a card: off the battlefield, but in no other zone yet. */
final class MovingCards {
    private static final String[] ZONES = {"battlefield", "graveyard", "exile", "hand", "command"};

    private MovingCards() { }

    static boolean any(JsonObject before, JsonObject now) {
        if (before == null) return false;
        Set<Integer> here = new HashSet<>();
        for (JsonElement p : now.getAsJsonArray("players"))
            for (String zone : ZONES)
                for (JsonElement c : p.getAsJsonObject().getAsJsonArray(zone)) here.add(id(c));
        for (JsonElement s : now.getAsJsonArray("stack")) here.add(s.getAsJsonObject().get("sourceCardId").getAsInt());
        int missing = 0;
        for (JsonElement p : before.getAsJsonArray("players"))
            for (JsonElement c : p.getAsJsonObject().getAsJsonArray("battlefield"))
                // A token that leaves is simply gone.
                if (!c.getAsJsonObject().get("token").getAsBoolean() && !here.contains(id(c))) missing++;
        // Bounced or tucked cards are in a hidden zone, which has grown by as many.
        return missing > Math.max(0, hidden(now) - hidden(before));
    }

    private static int id(JsonElement card) { return card.getAsJsonObject().get("id").getAsInt(); }

    private static int hidden(JsonObject state) {
        int n = 0;
        for (JsonElement p : state.getAsJsonArray("players"))
            n += p.getAsJsonObject().get("handCount").getAsInt() + p.getAsJsonObject().get("libraryCount").getAsInt();
        return n;
    }
}
