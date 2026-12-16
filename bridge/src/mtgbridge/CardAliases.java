package mtgbridge;

import forge.StaticData;
import java.nio.file.Files;
import java.nio.file.Path;
import java.util.TreeSet;

/** Rebuild content/card-aliases.tsv after a Forge update. Reads editions even before the lazy card DB is populated. */
public final class CardAliases {
    private static final class Lookup {
        static final java.util.Map<String,String> names = new java.util.TreeMap<>(String.CASE_INSENSITIVE_ORDER);
        static {
            for (String row : rows()) {
                String[] fields = row.split("\\t");
                names.put(fields[0], fields[1]);
                names.put(fields[0].split(" // ", 2)[0], fields[1]);
            }
        }
    }

    static String canonical(String name) {
        return Lookup.names.getOrDefault(name, name);
    }

    public static void main(String[] args) throws Exception {
        HeadlessMatch.startEngine(args[0].replace('\\','/') + "/");
        var rows = rows();
        if (rows.isEmpty()) throw new IllegalStateException("No alternate titles found");
        Files.writeString(Path.of(args[1]), String.join("\n", rows) + "\n");
        System.out.println("Exported " + rows.size() + " alternate printings");
    }

    private static TreeSet<String> rows() {
        var rows = new TreeSet<String>();
        for (var edition : StaticData.instance().getEditions()) {
            for (var entry : edition.getAllCardsInSet()) {
                String alias = entry.getFlavorName();
                if (alias == null || alias.isBlank() || entry.name().startsWith("A-")) continue;
                rows.add(alias + "\t" + entry.name() + "\t" + edition.getCode() + "\t" + entry.collectorNumber());
            }
        }
        return rows;
    }
}
