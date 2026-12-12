package mtgbridge;

import com.google.gson.JsonArray;
import com.google.gson.JsonElement;
import com.google.gson.JsonObject;
import com.google.gson.JsonParser;
import forge.StaticData;
import forge.card.CardAiHints;
import forge.card.CardRarity;
import forge.card.CardRules;
import forge.card.ColorSet;
import forge.card.MagicColor;
import forge.item.PaperCard;

import java.io.File;
import java.io.OutputStream;
import java.io.PrintStream;
import java.nio.charset.StandardCharsets;
import java.nio.file.Files;
import java.text.Normalizer;
import java.util.ArrayList;
import java.util.Comparator;
import java.util.HashMap;
import java.util.List;
import java.util.Map;

/**
 * Campaign AI allies: "which of my cards should I swap for better ones?" Uses Forge's draft ratings
 * (res/draft/rankings: real pick orders per set, the same data Forge's own draft AI uses) to score cards, then
 * swaps the ally's weakest non-land deck cards for its best unused cards in its own colours.
 * Lands are never swapped (in or out), so the deck's mana and size stay the same.
 *
 * Request file (JSON):  {"colours":"BG","deck":["Llanowar Elves", ...],"pool":["Murder", ...],"maxSwaps":3}
 * Output (one line):    {"ok":true,"swaps":[{"out":"Grizzly Bears","in":"Murder","outScore":31.0,"inScore":78.5}]}
 *
 * Usage: java -cp mtg-bridge.jar mtgbridge.AllyUpgrade &lt;forge-res-folder&gt; &lt;request.json&gt;
 */
public class AllyUpgrade {

    /** A new card must score at least this much more than the one it replaces (no swapping for a coin flip). */
    static final double Margin = 10.0;
    /** Cards Forge's AI can't play well get this much taken off (Forge's draft AI does the same). */
    static final double AiPenalty = 20.0;
    /** Never bring in cards costing more than this (keeps the ally's curve sane). */
    static final int MaxManaValue = 6;

    public static void main(String[] args) {
        if (args.length < 2) {
            System.out.println("Usage: AllyUpgrade <forge-res-folder> <request.json>");
            return;
        }
        PrintStream out = System.out;
        try {
            String res = args[0].endsWith("/") || args[0].endsWith("\\") ? args[0] : args[0] + "/";
            JsonObject request = JsonParser.parseString(Files.readString(new File(args[1]).toPath(), StandardCharsets.UTF_8)).getAsJsonObject();
            System.setOut(new PrintStream(OutputStream.nullOutputStream())); // Forge's loading chatter
            HeadlessMatch.startEngine(res);
            Map<String, Double> ratings = readRatings(new File(res + "draft/rankings"));

            String colours = request.has("colours") ? request.get("colours").getAsString() : "";
            int maxSwaps = request.has("maxSwaps") ? request.get("maxSwaps").getAsInt() : 3;
            List<String> deck = names(request.getAsJsonArray("deck"));
            List<String> pool = names(request.getAsJsonArray("pool"));

            JsonArray swaps = new JsonArray();
            for (String[] s : chooseSwaps(deck, pool, colourSet(colours), maxSwaps, ratings)) {
                JsonObject o = new JsonObject();
                o.addProperty("out", s[0]);
                o.addProperty("in", s[1]);
                o.addProperty("outScore", Double.parseDouble(s[2]));
                o.addProperty("inScore", Double.parseDouble(s[3]));
                swaps.add(o);
            }
            System.setOut(out);
            JsonObject result = new JsonObject();
            result.addProperty("ok", true);
            result.addProperty("rated", ratings.size());
            result.add("swaps", swaps);
            System.out.println(result);
            System.exit(0);
        } catch (Throwable e) {
            System.setOut(out);
            JsonObject failed = new JsonObject();
            failed.addProperty("ok", false);
            failed.addProperty("error", String.valueOf(e));
            System.out.println(failed);
            System.exit(1);
        }
    }

    /** A scored card: its name, Forge's data for it (null if Forge doesn't know it) and its score. */
    record Scored(String name, PaperCard card, double score) {}

    /**
     * The swaps, each {out, in, outScore, inScore}: the weakest deck card goes out for the best pool card, then the
     * next weakest for the next best, while the new card is clearly better.
     */
    static List<String[]> chooseSwaps(List<String> deck, List<String> pool, ColorSet colours, int maxSwaps, Map<String, Double> ratings) {
        // Deck cards that may go out: known, not lands. Weakest first.
        List<Scored> outs = new ArrayList<>();
        for (String name : deck) {
            PaperCard pc = find(name);
            if (pc == null || pc.getRules().getType().isLand()) continue; // unknown or a land: keep it
            outs.add(new Scored(name, pc, score(pc, ratings)));
        }
        outs.sort(Comparator.comparingDouble(Scored::score));

        // Pool cards that may come in: known, not lands, in the ally's colours, not too costly, playable by Forge's AI. Best first.
        List<Scored> ins = new ArrayList<>();
        for (String name : pool) {
            PaperCard pc = find(name);
            if (pc == null) continue;
            CardRules rules = pc.getRules();
            if (rules.getType().isLand() || CardAiHints.isRemovedFromAiDecks(rules)) continue;
            if (!rules.getColorIdentity().hasNoColorsExcept(colours)) continue;
            if (rules.getManaCost().getCMC() > MaxManaValue) continue;
            ins.add(new Scored(name, pc, score(pc, ratings)));
        }
        ins.sort(Comparator.comparingDouble(Scored::score).reversed());

        List<String[]> swaps = new ArrayList<>();
        for (int i = 0; i < Math.min(maxSwaps, Math.min(outs.size(), ins.size())); i++) {
            Scored o = outs.get(i), n = ins.get(i);
            if (n.score() < o.score() + Margin) break; // the rest are even closer: stop
            swaps.add(new String[] { o.name(), n.name(), String.valueOf(round(o.score())), String.valueOf(round(n.score())) });
        }
        return swaps;
    }

    /**
     * 0 to 100, higher is better: from Forge's draft ratings when any set rates the card (its best rating), else a
     * guess from its rarity. Cards Forge's AI plays badly lose <see cref="AiPenalty"/>.
     */
    static double score(PaperCard pc, Map<String, Double> ratings) {
        Double rank = ratings.get(key(pc.getName()));
        double s;
        if (rank != null) s = 100 - 100 * rank;
        else {
            CardRarity r = pc.getRarity();
            if (r == CardRarity.MythicRare) s = 60;
            else if (r == CardRarity.Rare) s = 55;
            else if (r == CardRarity.Uncommon) s = 40;
            else if (r == CardRarity.Common) s = 25;
            else s = 30;
        }
        if (CardAiHints.isRemovedFromAiDecks(pc.getRules())) s -= AiPenalty;
        return s;
    }

    static PaperCard find(String name) {
        try {
            return StaticData.instance().getCommonCards().getCard(name);
        } catch (Exception e) {
            return null;
        }
    }

    /** "BG" → black and green. */
    static ColorSet colourSet(String colours) {
        byte mask = 0;
        for (char c : colours.toUpperCase().toCharArray()) mask |= MagicColor.fromName(c);
        return ColorSet.fromMask(mask);
    }

    /**
     * Reads Forge's draft rankings: lines like "#12|Murder|C|M20", one file per set or cube. As in Forge's
     * ReadDraftRankings, a rank is scaled within its file and set (0 = first pick, 1 = last). A card rated in several
     * sets keeps its best rating.
     */
    static Map<String, Double> readRatings(File folder) throws Exception {
        Map<String, Double> best = new HashMap<>();
        File[] files = folder.listFiles();
        if (files == null) return best;
        for (File f : files) {
            if (f.isDirectory()) continue;
            Map<String, Integer> maxRank = new HashMap<>();
            List<String[]> entries = new ArrayList<>(); // edition, name, rank
            for (String line : Files.readAllLines(f.toPath(), StandardCharsets.UTF_8)) {
                if (line.isEmpty()) break; // Forge stops at the first blank line too
                if (!line.startsWith("#")) continue;
                String[] s = line.split("\\|");
                if (s.length < 4) continue;
                try {
                    int rank = Integer.parseInt(s[0].trim().substring(1));
                    String edition = s[3].trim();
                    maxRank.merge(edition, rank, Math::max);
                    entries.add(new String[] { edition, s[1].trim(), String.valueOf(rank) });
                } catch (NumberFormatException ignored) {
                    // a comment line ("# ...")
                }
            }
            for (String[] e : entries) {
                double scaled = Integer.parseInt(e[2]) / (double) maxRank.get(e[0]);
                best.merge(key(e[1]), scaled, Math::min);
            }
        }
        return best;
    }

    /** Names compared without accents and with split cards' " // " as a space (as Forge does). */
    static String key(String name) {
        String plain = Normalizer.normalize(name, Normalizer.Form.NFD).replaceAll("\\p{M}", "");
        return plain.replace(" // ", " ").toLowerCase();
    }

    static List<String> names(JsonArray array) {
        List<String> list = new ArrayList<>();
        if (array != null) for (JsonElement e : array) list.add(e.getAsString());
        return list;
    }

    static double round(double d) { return Math.round(d * 10) / 10.0; }
}
