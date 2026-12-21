package mtgbridge.human;

import com.google.gson.JsonArray;
import com.google.gson.JsonElement;
import com.google.gson.JsonObject;
import forge.game.GameView;
import forge.game.player.RegisteredPlayer;
import java.util.IdentityHashMap;
import java.util.Map;

/** Wire v1 public art catalogue. Never relay a client object or accept a player ID from a client. */
final class PublicSeatCosmetics {
    private PublicSeatCosmetics() {}

    record Style(String mat, String icon, String sleeve) {
        JsonObject wire() {
            JsonObject o = new JsonObject();
            o.addProperty("mat", mat); o.addProperty("icon", icon); o.addProperty("sleeve", sleeve);
            return o;
        }
    }

    private static String id(JsonObject o, String field) {
        JsonElement e = o.get(field);
        return e != null && e.isJsonPrimitive() && e.getAsJsonPrimitive().isString() ? e.getAsString() : "";
    }

    static Style from(JsonObject envelope) {
        JsonElement v = envelope == null ? null : envelope.get("cosmetics");
        if (v == null || !v.isJsonObject()) return null;
        JsonObject o = v.getAsJsonObject();
        String sleeve = switch (id(o, "sleeve")) {
            case "tideweave" -> "tideweave";
            case "emberglass" -> "emberglass";
            case "moonveil" -> "moonveil";
            default -> "compass";
        };
        return new Style("astral".equals(id(o, "mat")) ? "astral" : "stone",
                "owl".equals(id(o, "icon")) ? "owl" : "plain", sleeve);
    }

    static void emit(JsonObject target, Style style) {
        if (style != null) target.add("cosmetics", style.wire());
    }

    // Freeze a single accepted submission. A legacy replacement must not retain another deck's style.
    static void useSubmittedDeck(JsonObject join, JsonObject picked) {
        join.add("deckText", picked.get("deckText"));
        join.remove("cosmetics");
        emit(join, from(picked));
    }

    // All keys come from server registration, not names, connection order, lobby seat numbers or UI ownership.
    static final class Roster {
        private final Map<RegisteredPlayer, Style> styles = new IdentityHashMap<>();
        void register(RegisteredPlayer registered, Style style) {
            if (registered != null && style != null) styles.put(registered, style);
        }
        void paint(GameView view, JsonObject state) {
            if (styles.isEmpty() || view == null || view.getGame() == null) return;
            JsonArray rows = state.getAsJsonArray("players");
            if (rows == null) return;
            for (var player : view.getGame().getRegisteredPlayers()) {
                Style style = styles.get(player.getRegisteredPlayer());
                if (style != null) paintAt(rows, player.getId(), style);
            }
        }
    }

    static void paintAt(JsonArray rows, int registeredPlayerId, Style style) {
        if (registeredPlayerId < 0 || style == null) return;
        JsonObject matched = null;
        for (JsonElement entry : rows) {
            if (!entry.isJsonObject()) continue;
            JsonObject row = entry.getAsJsonObject();
            JsonElement id = row.get("id");
            if (id == null || !id.isJsonPrimitive() || !id.getAsJsonPrimitive().isNumber() ||
                    !Integer.toString(registeredPlayerId).equals(id.getAsString())) continue;
            if (matched != null) return; // ambiguous/invalid board: do not guess
            matched = row;
        }
        if (matched != null) emit(matched, style);
    }
}
