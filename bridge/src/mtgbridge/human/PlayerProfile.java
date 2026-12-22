package mtgbridge.human;

import com.google.gson.JsonElement;
import com.google.gson.JsonObject;

/**
 * How a player looks to the others in the lobby: a picture and a banner (each a card whose art is shown), a border
 * and a title. The wire carries names only, never image data, file paths or account details: every screen gets the
 * art itself, and shows its own default for an id it doesn't know (a newer version's border, say).
 *
 * Everything here was typed by another player's game, so it is copied field by field and never passed on as sent.
 */
record PlayerProfile(Art picture, Art banner, String border, String title) {

    /** One printing of a card. Set and number are optional: without them the screen picks a printing. */
    record Art(String card, String set, String number) {
        JsonObject wire() {
            JsonObject o = new JsonObject();
            o.addProperty("card", card);
            if (set != null) o.addProperty("set", set);
            if (number != null) o.addProperty("number", number);
            return o;
        }
    }

    static final int MAX_NAME = 24, MAX_CARD = 160;

    /** Reads the "profile" of a join or lobbyProfile message; null if there is none. */
    static PlayerProfile from(JsonObject envelope) {
        JsonElement v = envelope == null ? null : envelope.get("profile");
        if (v == null || !v.isJsonObject()) return null;
        JsonObject o = v.getAsJsonObject();
        return new PlayerProfile(art(o.get("picture")), art(o.get("banner")), id(o, "border"), id(o, "title"));
    }

    JsonObject wire() {
        JsonObject o = new JsonObject();
        if (picture != null) o.add("picture", picture.wire());
        if (banner != null) o.add("banner", banner.wire());
        if (border != null) o.addProperty("border", border);
        if (title != null) o.addProperty("title", title);
        return o;
    }

    private static Art art(JsonElement e) {
        if (e == null || !e.isJsonObject()) return null;
        JsonObject o = e.getAsJsonObject();
        String card = text(string(o, "card"), MAX_CARD);
        if (card.isEmpty()) return null;
        String set = string(o, "set"), number = string(o, "number");
        return new Art(card, set.matches("[A-Za-z0-9]{2,8}") ? set : null,
                number.matches("[\\p{L}\\p{N}★†-]{1,12}") ? number : null);
    }

    /** A built-in border or title, by its id. */
    private static String id(JsonObject o, String field) {
        String s = string(o, field);
        return s.matches("[a-z0-9-]{1,32}") ? s : null;
    }

    static String string(JsonObject o, String field) {
        JsonElement e = o == null ? null : o.get(field);
        return e != null && e.isJsonPrimitive() && e.getAsJsonPrimitive().isString() ? e.getAsString() : "";
    }

    /** One line of someone else's text: no control or invisible formatting characters, no more than {@code max} letters. */
    static String text(String s, int max) {
        String clean = s.replaceAll("[\\p{Cc}\\p{Cf}\\p{Zl}\\p{Zp}\\s]+", " ").trim();
        if (clean.codePointCount(0, clean.length()) <= max) return clean;
        return clean.substring(0, clean.offsetByCodePoints(0, max)).trim();
    }
}
