package mtgbridge.human;

import com.google.gson.JsonObject;
import forge.StaticData;
import forge.game.Game;
import forge.game.GameState;
import forge.game.ability.AbilityKey;
import forge.game.card.Card;
import forge.game.card.CardUtil;
import forge.game.player.Player;
import forge.game.zone.ZoneType;
import forge.item.PaperCard;

import java.nio.charset.StandardCharsets;
import java.nio.file.Files;
import java.nio.file.Path;
import java.util.ArrayList;
import java.util.List;
import java.util.regex.Matcher;
import java.util.regex.Pattern;

/**
 * The test table's tools (Developer mode only): put any card anywhere, set life, add mana, untap, and load or save a
 * whole board. Every change goes through Forge on its game thread, so the rules stay Forge's.
 *
 * A board is Forge's own game-state text (the format of its puzzles), e.g.
 * <pre>
 *   activeplayer=p0
 *   activephase=MAIN1
 *   p0life=40
 *   p0battlefield=Forest;Grizzly Bears|Tapped;Pacifism|AttachedTo:1
 *   p1battlefield=Serra Angel|Id:1
 * </pre>
 * Lines before "[state]" (a "[metadata]" block with Name: / Description:) are for our menu and are skipped here.
 */
final class DevTools {

    /** Set once by the local server after verifying its listener and configured seats. */
    static volatile boolean enabled;

    private DevTools() { }

    /** A developer request is not authorization for any explicit or multiplayer listener. */
    static boolean allowedInOfflineSession(boolean requested, boolean explicitBind, boolean boundLoopback,
                                          boolean joinCodePresent, boolean seatClaimsPresent, int configuredHumans) {
        return requested && !explicitBind && boundLoopback && !joinCodePresent && !seatClaimsPresent
                && configuredHumans == 1;
    }

    /** Handles {"action":"dev","op":...}. Returns an error message for the screen, or null when done. */
    static String handle(Game game, JsonObject a) {
        if (!enabled) return "Developer tools are off in this game.";
        if (game == null) return "The game hasn't started yet.";
        String op = a.has("op") ? a.get("op").getAsString() : "";
        try {
            switch (op) {
                case "addCard" -> {
                    Player p = player(game, a);
                    ZoneType zone = ZoneType.smartValueOf(a.has("zone") ? a.get("zone").getAsString() : "Hand");
                    int count = a.has("count") ? Math.max(1, Math.min(30, a.get("count").getAsInt())) : 1;
                    boolean tapped = a.has("tapped") && a.get("tapped").getAsBoolean();
                    boolean sick = !a.has("sick") || a.get("sick").getAsBoolean();
                    PaperCard pc = StaticData.instance().getCommonCards().getUniqueByName(a.get("name").getAsString());
                    if (pc == null) return "Forge has no card named \"" + a.get("name").getAsString() + "\".";
                    game.getAction().invoke(() -> {
                        for (int i = 0; i < count; i++) {
                            Card c = Card.fromPaperCard(pc, p);
                            c.setGameTimestamp(game.getNextTimestamp());
                            if (zone == ZoneType.Battlefield) {
                                CardUtil.turnToRightFace(pc.getName(), c);
                                // Straight onto the battlefield: no "enters" triggers, like a board setup.
                                game.getAction().moveTo(ZoneType.Battlefield, c, null, AbilityKey.newMap());
                                c.setTapped(tapped);
                                if (c.isCreature()) c.setSickness(sick);
                            } else if (zone == ZoneType.Library) {
                                game.getAction().moveToLibrary(c, 0, null); // on top
                            } else {
                                game.getAction().moveTo(zone, c, null, AbilityKey.newMap());
                            }
                        }
                        game.getAction().checkStateEffects(true);
                    });
                }
                case "setLife" -> {
                    Player p = player(game, a);
                    int life = a.get("life").getAsInt();
                    game.getAction().invoke(() -> { p.setLife(life, null); game.getAction().checkStateEffects(true); });
                }
                case "mana" -> {
                    // Seven of each colour and seven colourless, like Forge's own cheat. Empties at the end of the step.
                    Player p = player(game, a);
                    Card source = new Card(-777777, game);
                    source.setOwner(p);
                    java.util.Map<String, String> produced = new java.util.HashMap<>();
                    produced.put("Produced", "W W W W W W W U U U U U U U B B B B B B B G G G G G G G R R R R R R R 7");
                    var mana = new forge.game.spellability.AbilityManaPart(source, produced);
                    game.getAction().invoke(() -> mana.produceMana(null));
                }
                case "untapAll" -> game.getAction().invoke(() -> {
                    for (Player p : game.getPlayers()) for (Card c : p.getCardsIn(ZoneType.Battlefield)) c.untap();
                });
                case "loadBoard" -> {
                    String text = a.has("text") ? a.get("text").getAsString()
                            : Files.readString(Path.of(a.get("file").getAsString()), StandardCharsets.UTF_8);
                    loadBoard(game, text);
                }
                case "saveBoard" -> {
                    GameState state = new GameState();
                    state.initFromGame(game);
                    JsonObject m = new JsonObject();
                    m.addProperty("type", "devBoard");
                    m.addProperty("text", state.toString());
                    return "@" + m; // sent back as a message, not an error
                }
                default -> { return "Unknown developer tool: " + op; }
            }
        } catch (Exception e) {
            e.printStackTrace();
            return "That didn't work: " + e.getMessage();
        }
        return null;
    }

    /** Replaces the whole game with the board. Players without a library get 30 Wastes so drawing never loses. */
    static void loadBoard(Game game, String text) {
        List<String> lines = new ArrayList<>();
        boolean inMeta = false;
        for (String raw : text.split("\\R")) {
            String line = raw.trim();
            if (line.isEmpty()) continue;
            if (line.startsWith("[")) { inMeta = line.equalsIgnoreCase("[metadata]"); continue; }
            if (!inMeta) lines.add(line);
        }
        int players = game.getPlayers().size();
        for (int i = 0; i < players; i++) {
            String[] names = i == 0 ? new String[] {"p0", "human"} : i == 1 ? new String[] {"p1", "ai"} : new String[] {"p" + i};
            boolean hasLibrary = hasKey(lines, names, "library");
            if (!hasLibrary) lines.add("p" + i + "library=" + String.join(";", java.util.Collections.nCopies(30, "Wastes")));
            // No life line: Forge would read life as -1 and the game ends in a draw at once. Keep the current life.
            if (!hasKey(lines, names, "life")) lines.add("p" + i + "life=" + game.getPlayers().get(i).getLife());
        }
        int highest = highestPlayer(lines);
        if (highest >= players)
            throw new IllegalArgumentException("The board has " + (highest + 1) + " players, the game has " + players + ".");
        GameState state = new GameState();
        state.parse(lines);
        state.applyToGame(game);
    }

    /** Whether the board has a line like "p1life=" for this player (any of its names: p1 / ai). */
    private static boolean hasKey(List<String> lines, String[] names, String key) {
        return lines.stream().anyMatch(l -> {
            String k = l.split("=", 2)[0].toLowerCase();
            for (String n : names) if (k.equals(n + key)) return true;
            return false;
        });
    }

    private static final Pattern PLAYER_KEY = Pattern.compile("^(?:p(\\d)|(human)|(ai))", Pattern.CASE_INSENSITIVE);

    /** The highest player index a board names (p0..p3, human = 0, ai = 1). */
    static int highestPlayer(List<String> lines) {
        int max = 0;
        for (String l : lines) {
            Matcher m = PLAYER_KEY.matcher(l);
            if (!m.find()) continue;
            int i = m.group(1) != null ? Integer.parseInt(m.group(1)) : m.group(3) != null ? 1 : 0;
            max = Math.max(max, i);
        }
        return max;
    }

    private static Player player(Game game, JsonObject a) {
        if (a.has("playerId")) {
            int id = a.get("playerId").getAsInt();
            for (Player p : game.getPlayers()) if (p.getId() == id) return p;
        }
        return game.getPlayers().get(0);
    }
}
