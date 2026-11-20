package mtgbridge;

import forge.CardStorageReader;
import forge.StaticData;
import forge.card.CardDb;
import forge.card.CardEdition;
import forge.card.CardRarity;
import forge.card.CardRules;
import forge.item.PaperCard;
import forge.util.FileUtil;

import java.io.File;
import java.io.FileInputStream;
import java.io.InputStreamReader;
import java.nio.charset.Charset;
import java.util.List;

/**
 * Loads OUR custom cards (boss emblems, relic effects, fun custom cards) from content/custom_cards/.
 * Same approach as Forge's Adventure mode (forge.adventure.util.Config.loadResources):
 * read each script with Forge's card reader and add it to the card database.
 *
 * Files must use Forge's card-script format. Lines starting with '#' are comments.
 */
public class CustomContent {

    /** Loads every .txt card script in the folder. Returns how many were loaded. */
    public static int loadCustomCards(String folder) {
        File[] files = new File(folder).listFiles((dir, name) -> name.endsWith(".txt"));
        if (files == null) return 0;
        CardRules.Reader reader = new CardRules.Reader();
        int loaded = 0;
        for (File file : files) {
            try (FileInputStream in = new FileInputStream(file)) {
                reader.reset();
                List<String> lines = FileUtil.readAllLines(
                        new InputStreamReader(in, Charset.forName(CardStorageReader.DEFAULT_CHARSET_NAME)), true);
                lines.removeIf(l -> l.trim().startsWith("#")); // allow comments in our scripts
                CardRules rules = reader.readCard(lines, file.getName().replace(".txt", ""));
                rules.setCustom();
                PaperCard card = new PaperCard(rules, CardEdition.UNKNOWN_CODE, CardRarity.Special);
                CardDb db = rules.isVariant() ? StaticData.instance().getVariantCards() : StaticData.instance().getCommonCards();
                db.addCard(card);
                loaded++;
            } catch (Exception e) {
                System.out.println("Could not load custom card " + file.getName() + ": " + e);
            }
        }
        System.out.println("Custom cards loaded: " + loaded + " from " + folder);
        return loaded;
    }
}
