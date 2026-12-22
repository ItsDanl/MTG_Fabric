package mtgbridge.human;

import com.google.gson.JsonObject;
import com.google.gson.JsonParser;

/** Pure offline checks for snapshots taken while a card moves between zones. */
public final class MovingCardsTest {
    private static JsonObject board(String battlefield, String graveyard, int hand, String stack) {
        return JsonParser.parseString("{'players':[{'battlefield':[" + battlefield + "],'graveyard':[" + graveyard
                + "],'exile':[],'hand':[],'command':[],'handCount':" + hand + ",'libraryCount':30}],'stack':[" + stack + "]}")
                .getAsJsonObject();
    }

    private static void check(boolean expected, JsonObject now, String label) {
        if (MovingCards.any(board("{'id':1,'token':false},{'id':2,'token':true}", "", 3, ""), now) != expected)
            throw new AssertionError(label);
    }

    public static void main(String[] ignored) {
        if (MovingCards.any(null, board("", "", 0, ""))) throw new AssertionError("first snapshot");
        check(true, board("{'id':2,'token':true}", "", 3, ""), "off the battlefield, nowhere yet");
        check(false, board("{'id':2,'token':true}", "{'id':1,'token':false}", 3, ""), "died");
        check(false, board("{'id':1,'token':false}", "", 3, ""), "a token is simply gone");
        check(false, board("{'id':2,'token':true}", "", 4, ""), "bounced to a hidden hand");
        check(false, board("{'id':2,'token':true}", "", 3, "{'sourceCardId':1}"), "its own ability is on the stack");
        System.out.println("MovingCardsTest: OK");
    }
}
