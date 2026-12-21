package mtgbridge.human;

import com.google.gson.JsonArray;
import com.google.gson.JsonObject;
import com.google.gson.JsonParser;

/** Pure offline checks: no sockets, Forge game, profiles, or file access. */
public final class PublicSeatCosmeticsTest {
    private static int checks;
    static void check(boolean ok, String label) {
        checks++;
        if (!ok) throw new AssertionError(label);
    }
    static JsonObject obj(String json) { return JsonParser.parseString(json).getAsJsonObject(); }
    static JsonObject envelope(JsonObject style) {
        JsonObject env = new JsonObject(); env.add("cosmetics", style); return env;
    }
    static JsonObject row(int id) { JsonObject r = new JsonObject(); r.addProperty("id", id); return r; }

    public static void main(String[] ignored) {
        check(PublicSeatCosmetics.from(null) == null, "absent envelope");
        for (String q : new String[]{"{}", "{'cosmetics':null}", "{'cosmetics':[]}", "{'cosmetics':12}", "{'cosmetics':true}", "{'cosmetics':'bad'}"})
            check(PublicSeatCosmetics.from(obj(q)) == null, "absent/wrong optional shape");
        for (String mat : new String[]{"stone","astral"}) for (String icon : new String[]{"plain","owl"})
            for (String sleeve : new String[]{"compass","tideweave","emberglass","moonveil"}) {
                JsonObject original = obj("{'owner':92,'path':'private','image':'private'}");
                original.addProperty("mat",mat); original.addProperty("icon",icon); original.addProperty("sleeve",sleeve);
                var style = PublicSeatCosmetics.from(envelope(original));
                JsonObject out = new JsonObject(); PublicSeatCosmetics.emit(out,style);
                original.addProperty("sleeve","changed");
                JsonObject v = out.getAsJsonObject("cosmetics");
                check(v.size()==3 && out.size()==1 && !v.has("owner") && !v.has("path") && !v.has("image"),"exact public schema");
                check(v.get("mat").getAsString().equals(mat) && v.get("icon").getAsString().equals(icon)
                        && v.get("sleeve").getAsString().equals(sleeve),"known choices and copy isolation");
            }
        for (String v : new String[]{"[]","3","{}","false","null","'Unknown'","'URI/data/secret'"}) {
            var style = PublicSeatCosmetics.from(obj("{'cosmetics':{'mat':"+v+",'icon':"+v+",'sleeve':"+v+"}}"));
            check(style.mat().equals("stone") && style.icon().equals("plain") && style.sleeve().equals("compass"),"fallback");
        }
        var style = PublicSeatCosmetics.from(obj("{'cosmetics':{'sleeve':'moonveil','id':99}}"));
        JsonArray rows = new JsonArray(); JsonObject b = row(99), a = row(4); rows.add(b);rows.add(a);
        PublicSeatCosmetics.paintAt(rows,4,style);
        check(a.has("cosmetics") && !b.has("cosmetics") && rows.size()==2, "registered ID only despite claimed owner");
        a.remove("cosmetics"); rows.add(row(4)); PublicSeatCosmetics.paintAt(rows,4,style);
        check(!a.has("cosmetics") && !b.has("cosmetics") && !rows.get(2).getAsJsonObject().has("cosmetics"),"duplicate fails closed");
        JsonArray invalid = JsonParser.parseString("[{'id':'4'},{'id':4.3},{'id':4294967300},null,{'id':null}]").getAsJsonArray();
        String prior=invalid.toString(); PublicSeatCosmetics.paintAt(invalid,4,style);
        check(invalid.toString().equals(prior), "no truncation, overflow or string coercion");
        prior=rows.toString();PublicSeatCosmetics.paintAt(rows,-1,style);PublicSeatCosmetics.paintAt(rows,99,null);PublicSeatCosmetics.paintAt(rows,11,style);
        check(rows.toString().equals(prior), "absent owner, empty style or negative id ignored");
        JsonObject seat=obj("{'name':'accepted','deckText':'old','cosmetics':{'sleeve':'tideweave'}}");
        PublicSeatCosmetics.useSubmittedDeck(seat,obj("{'deckText':'second','owner':99,'cosmetics':{'sleeve':'moonveil','file':'not-relayed'}}"));
        check(seat.get("deckText").getAsString().equals("second") && !seat.has("owner") && seat.get("name").getAsString().equals("accepted"),"latest deck bound to existing owner");
        check(seat.getAsJsonObject("cosmetics").size()==3 && !seat.get("cosmetics").toString().contains("not-relayed"),"last accepted style sanitized");
        PublicSeatCosmetics.useSubmittedDeck(seat,obj("{'deckText':'third'}"));
        check(seat.get("deckText").getAsString().equals("third") && !seat.has("cosmetics"),"legacy replacement clears stale style");
        System.out.println("PublicSeatCosmeticsTest: "+checks+" checks passed.");
    }
}
