package mtgbridge;

import com.google.gson.JsonArray;
import com.google.gson.JsonObject;
import forge.StaticData;
import forge.card.CardEdition;
import forge.item.PaperCard;
import forge.item.SealedTemplate;
import forge.item.generation.BoosterGenerator;

import java.io.OutputStream;
import java.io.PrintStream;
import java.util.ArrayList;
import java.util.Collections;
import java.util.List;
import java.util.Random;

/**
 * Opens booster packs with Forge's own generator (each set's real slots: mostly commons, a rare or mythic...),
 * for the Campaign's reward after a won fight. Any set Forge has a booster for, chosen at random per pack.
 * Every pack is exactly 15 cards: topped up with the set's commons (or trimmed) when its template differs.
 *
 * <pre>
 * {"ok":true,"packs":[{"set":"DMU","name":"Dominaria United","cards":[{"name":"...","set":"DMU","number":"123","rarity":"C"}, ...]}, ...]}
 * </pre>
 * Usage: java -cp mtg-bridge.jar mtgbridge.BoosterPacks &lt;forge-res-folder&gt; &lt;how many packs&gt; [seed]
 */
public class BoosterPacks {

    static final int PackSize = 15;

    public static void main(String[] args) {
        if (args.length < 2) {
            System.out.println("Usage: BoosterPacks <forge-res-folder> <count> [seed]");
            return;
        }
        PrintStream out = System.out;
        try {
            String res = args[0].endsWith("/") || args[0].endsWith("\\") ? args[0] : args[0] + "/";
            int count = Math.max(1, Math.min(32, Integer.parseInt(args[1])));
            Random rng = args.length > 2 ? new Random(Long.parseLong(args[2])) : new Random();
            System.setOut(new PrintStream(OutputStream.nullOutputStream())); // Forge's loading chatter
            HeadlessMatch.startEngine(res);
            StaticData.instance().ensureAllCardsLoaded(); // packs can hold any card of the set

            List<SealedTemplate> templates = new ArrayList<>();
            for (SealedTemplate t : StaticData.instance().getBoosters())
                if (t != null && StaticData.instance().getEditions().get(t.getEdition()) != null) templates.add(t);
            Collections.sort(templates, (a, b) -> a.getEdition().compareTo(b.getEdition())); // a seed gives the same packs

            JsonArray packs = new JsonArray();
            int tries = 0;
            while (packs.size() < count && tries++ < count * 20 && !templates.isEmpty()) {
                SealedTemplate template = templates.get(rng.nextInt(templates.size()));
                JsonObject pack = open(template, rng);
                if (pack != null) packs.add(pack);
            }
            System.setOut(out);
            JsonObject result = new JsonObject();
            result.addProperty("ok", packs.size() == count);
            result.add("packs", packs);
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

    /** One pack of this set, exactly 15 cards, or null if Forge can't make one. */
    static JsonObject open(SealedTemplate template, Random rng) {
        List<PaperCard> cards;
        try {
            cards = new ArrayList<>(BoosterGenerator.getBoosterPack(template));
        } catch (Exception e) {
            return null; // a set whose booster data Forge can't use: try another
        }
        cards.removeIf(c -> c == null || c.getRules() == null);
        if (cards.size() < 8) return null; // not a real booster (e.g. a promo template)
        CardEdition edition = StaticData.instance().getEditions().get(template.getEdition());
        if (cards.size() > PackSize) cards = new ArrayList<>(cards.subList(0, PackSize));
        if (cards.size() < PackSize) {
            List<PaperCard> commons = StaticData.instance().getCommonCards().getAllCards(edition).stream()
                    .filter(c -> c.getRarity() == forge.card.CardRarity.Common && !c.getRules().getType().isBasicLand())
                    .toList();
            for (int i = cards.size(); i < PackSize && !commons.isEmpty(); i++) cards.add(0, commons.get(rng.nextInt(commons.size())));
        }
        JsonObject pack = new JsonObject();
        pack.addProperty("set", edition.getCode());
        pack.addProperty("name", edition.getName());
        JsonArray list = new JsonArray();
        for (PaperCard c : cards) {
            JsonObject o = new JsonObject();
            o.addProperty("name", c.getName());
            o.addProperty("set", c.getEdition());
            o.addProperty("number", c.getCollectorNumber());
            o.addProperty("rarity", c.getRarity() == null ? "C" : c.getRarity().toString());
            if (c.isFoil()) o.addProperty("foil", true);
            list.add(o);
        }
        pack.add("cards", list);
        return pack;
    }
}
