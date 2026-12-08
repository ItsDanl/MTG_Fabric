package mtgbridge;

import com.google.gson.JsonArray;
import com.google.gson.JsonObject;
import com.google.gson.stream.JsonWriter;
import forge.StaticData;
import forge.card.CardEdition;
import forge.card.CardRules;
import forge.card.ColorSet;
import forge.card.ICardFace;
import forge.game.GameFormat;
import forge.item.PaperCard;

import java.io.File;
import java.io.FileOutputStream;
import java.io.OutputStream;
import java.io.OutputStreamWriter;
import java.io.PrintStream;
import java.nio.charset.StandardCharsets;
import java.util.ArrayList;
import java.util.Comparator;
import java.util.Date;
import java.util.LinkedHashMap;
import java.util.List;
import java.util.Map;
import java.util.TreeMap;

/**
 * Writes every card Forge knows to one JSON file, so the deck builder can search instantly and offline: Unity loads
 * the file once and filters it in memory. Every card in it is one Forge can play.
 *
 * <pre>
 * {"version":1, "formats":["Standard",...], "cards":[ {...}, ... ]}
 * card: n name (as Forge decks write it), m mana cost "{2}{G}{G}", v mana value, t type line,
 *       c colours "WUBRG" letters, i colour identity, o rules text, p/h power/toughness, l loyalty, d defense,
 *       k keywords, r rarity of the newest printing (C U R M S L T), s printings "SET:number" newest first,
 *       f legal formats (indexes into "formats"), cmd can be a commander,
 *       back face (two-faced / split / adventure cards): bn name, bt type line, bo rules text
 * </pre>
 * Usage: java -cp mtg-bridge.jar mtgbridge.CardIndex &lt;forge-res-folder&gt; &lt;out.json&gt;
 * Prints one line at the end: {"ok":true,"cards":N,"seconds":S} (or {"ok":false,"error":"..."}).
 */
public class CardIndex {

    /** The formats the builder filters by (names of Forge's format files in res/formats). */
    static final String[] FORMATS = {"Standard", "Pioneer", "Modern", "Legacy", "Vintage", "Pauper", "Historic", "Brawl", "Commander"};

    public static void main(String[] args) {
        if (args.length < 2) {
            System.out.println("Usage: CardIndex <forge-res-folder> <out.json>");
            return;
        }
        PrintStream out = System.out;
        long t0 = System.currentTimeMillis();
        try {
            String res = args[0].endsWith("/") || args[0].endsWith("\\") ? args[0] : args[0] + "/";
            System.setOut(new PrintStream(OutputStream.nullOutputStream())); // Forge's loading chatter
            HeadlessMatch.startEngine(res);
            CustomContent.loadCustomCards("content/custom_cards");
            StaticData.instance().ensureAllCardsLoaded(); // the engine loads cards lazily; the index needs all of them

            File userFormats = new File(System.getProperty("java.io.tmpdir"), "mtg-bridge-user-formats");
            GameFormat.Collection all = new GameFormat.Collection(new GameFormat.Reader(new File(res + "formats"), userFormats, false));
            List<GameFormat> formats = new ArrayList<>();
            for (String name : FORMATS) formats.add(all.getFormat(name)); // null if Forge has no such file

            int count = write(new File(args[1]), formats);
            System.setOut(out);
            JsonObject done = new JsonObject();
            done.addProperty("ok", true);
            done.addProperty("cards", count);
            done.addProperty("seconds", (System.currentTimeMillis() - t0) / 1000.0);
            System.out.println(done);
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

    /** Writes the index (to a temporary file first, so a half-written index is never left behind). */
    static int write(File target, List<GameFormat> formats) throws Exception {
        // Every printing, grouped by card name; names sorted so the file is stable from run to run.
        Map<String, List<PaperCard>> byName = new TreeMap<>(String.CASE_INSENSITIVE_ORDER);
        for (PaperCard pc : StaticData.instance().getCommonCards().getAllCards()) {
            CardRules rules = pc.getRules();
            if (rules == null || rules.isUnsupported() || rules.isVariant()) continue;
            byName.computeIfAbsent(pc.getName(), k -> new ArrayList<>()).add(pc);
        }
        CardEdition.Collection editions = StaticData.instance().getEditions();
        Comparator<PaperCard> newestFirst = Comparator.comparing((PaperCard pc) -> {
            CardEdition e = editions.get(pc.getEdition());
            return e == null || e.getDate() == null ? new Date(0) : e.getDate();
        }).reversed();

        File tmp = new File(target.getPath() + ".tmp");
        if (target.getParentFile() != null) target.getParentFile().mkdirs();
        int count = 0;
        try (JsonWriter w = new JsonWriter(new OutputStreamWriter(new FileOutputStream(tmp), StandardCharsets.UTF_8))) {
            w.beginObject();
            w.name("version").value(1);
            w.name("formats").beginArray();
            for (String f : FORMATS) w.value(f);
            w.endArray();
            w.name("cards").beginArray();
            for (Map.Entry<String, List<PaperCard>> entry : byName.entrySet()) {
                List<PaperCard> prints = entry.getValue();
                prints.sort(newestFirst);
                writeCard(w, entry.getKey(), prints, formats);
                count++;
            }
            w.endArray();
            w.endObject();
        }
        if (target.exists() && !target.delete()) throw new IllegalStateException("Could not replace " + target);
        if (!tmp.renameTo(target)) throw new IllegalStateException("Could not write " + target);
        return count;
    }

    static void writeCard(JsonWriter w, String name, List<PaperCard> prints, List<GameFormat> formats) throws Exception {
        PaperCard newest = prints.get(0);
        CardRules r = newest.getRules();
        w.beginObject();
        w.name("n").value(name);
        if (r.getManaCost() != null && !r.getManaCost().isNoCost()) w.name("m").value(r.getManaCost().toString());
        w.name("v").value(r.getManaCost() == null ? 0 : r.getManaCost().getCMC());
        w.name("t").value(r.getType().toString());
        w.name("c").value(Letters(r.getColor()));
        w.name("i").value(Letters(r.getColorIdentity()));
        String text = r.getOracleText();
        if (text != null && !text.isEmpty()) w.name("o").value(text.replace("\\n", "\n"));
        if (r.getPower() != null) w.name("p").value(r.getPower());
        if (r.getToughness() != null) w.name("h").value(r.getToughness());
        if (r.getInitialLoyalty() != null && !r.getInitialLoyalty().isEmpty()) w.name("l").value(r.getInitialLoyalty());
        if (r.getDefense() != null && !r.getDefense().isEmpty()) w.name("d").value(r.getDefense());
        List<String> keywords = new ArrayList<>();
        for (String k : r.getMainPart().getKeywords()) {
            String word = k.split(":")[0].trim(); // "Protection:..." → "Protection"
            if (!word.isEmpty() && !keywords.contains(word)) keywords.add(word);
        }
        if (!keywords.isEmpty()) {
            w.name("k").beginArray();
            for (String k : keywords) w.value(k);
            w.endArray();
        }
        if (newest.getRarity() != null) w.name("r").value(newest.getRarity().toString());
        w.name("s").beginArray();
        Map<String, Boolean> seen = new LinkedHashMap<>();
        for (PaperCard pc : prints) {
            String key = pc.getEdition() + ":" + pc.getCollectorNumber();
            if (seen.put(key, true) == null) w.value(key);
        }
        w.endArray();
        w.name("f").beginArray();
        for (int i = 0; i < formats.size(); i++) {
            GameFormat f = formats.get(i);
            if (f != null && Legal(f, prints)) w.value(i);
        }
        w.endArray();
        if (r.canBeCommander()) w.name("cmd").value(true);
        ICardFace back = r.getOtherPart();
        if (back != null) {
            w.name("bn").value(back.getName());
            if (back.getType() != null) w.name("bt").value(back.getType().toString());
            if (back.getOracleText() != null) w.name("bo").value(back.getOracleText().replace("\\n", "\n"));
        }
        w.endObject();
    }

    /** Legal in a format if any printing is (set allowed, not banned). */
    static boolean Legal(GameFormat format, List<PaperCard> prints) {
        if (!format.getFilterRules().test(prints.get(0))) return false;
        for (PaperCard pc : prints) if (format.getFilterPrinted().test(pc)) return true;
        return false;
    }

    /** A colour set as letters in WUBRG order, e.g. "UG"; "" for colourless. */
    static String Letters(ColorSet c) {
        if (c == null) return "";
        StringBuilder sb = new StringBuilder();
        if (c.hasWhite()) sb.append('W');
        if (c.hasBlue()) sb.append('U');
        if (c.hasBlack()) sb.append('B');
        if (c.hasRed()) sb.append('R');
        if (c.hasGreen()) sb.append('G');
        return sb.toString();
    }
}
