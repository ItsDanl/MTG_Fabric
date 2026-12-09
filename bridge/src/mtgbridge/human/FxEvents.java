package mtgbridge.human;

import com.google.common.eventbus.Subscribe;
import com.google.gson.JsonArray;
import com.google.gson.JsonObject;
import forge.game.event.GameEventFlipCoin;
import forge.game.event.GameEventRollDice;

import java.util.List;

/**
 * Coin flips and dice rolls, from Forge's game events to every screen: {"type":"fx","fx":"coin","player":id,
 * "heads":bool} and {"type":"fx","fx":"dice","sides":n,"results":[...]}. The screens animate them (with sound); the
 * game thread waits a moment after each so the result is seen before it takes effect. Back-to-back rolls (a card
 * that flips until it loses) wait less, so a long streak doesn't drag.
 */
public final class FxEvents {
    private final List<ClientConnection> clients;
    private long lastAt;
    private int burst;

    public FxEvents(List<ClientConnection> clients) {
        this.clients = clients;
    }

    @Subscribe
    public void coin(GameEventFlipCoin e) {
        if (e.startingToss()) return; // who goes first: Forge's own, not a card's flip
        JsonObject m = new JsonObject();
        m.addProperty("type", "fx");
        m.addProperty("fx", "coin");
        m.addProperty("heads", e.heads());
        if (e.flipper() != null) m.addProperty("player", e.flipper().getId());
        send(m, 1500);
    }

    @Subscribe
    public void dice(GameEventRollDice e) {
        JsonObject m = new JsonObject();
        m.addProperty("type", "fx");
        m.addProperty("fx", "dice");
        m.addProperty("sides", e.sides());
        JsonArray results = new JsonArray();
        if (e.results() != null) for (Integer r : e.results()) results.add(r);
        m.add("results", results);
        send(m, 1600);
    }

    private void send(JsonObject m, long pauseMs) {
        for (ClientConnection c : clients) c.send(m);
        long now = System.currentTimeMillis();
        burst = now - lastAt < 2500 ? burst + 1 : 0;
        lastAt = now;
        try {
            Thread.sleep(burst >= 3 ? 350 : pauseMs);
        } catch (InterruptedException ex) {
            Thread.currentThread().interrupt();
        }
    }
}
