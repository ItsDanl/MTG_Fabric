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

    private final forge.game.Game game;
    private final java.util.Map<Integer, java.util.Deque<Integer>> pending = new java.util.HashMap<>();

    public FxEvents(List<ClientConnection> clients, forge.game.Game game) {
        this.clients = clients;
        this.game = game;
    }

    @Subscribe
    public synchronized void cast(forge.game.event.GameEventSpellAbilityCast e) {
        if (e.sa() != null && e.si() != null)
            pending.computeIfAbsent(e.sa().getId(), ignored -> new java.util.ArrayDeque<>()).push(e.si().getId());
    }

    @Subscribe
    public synchronized void resolved(forge.game.event.GameEventSpellResolved e) {
        if (e.spell() != null) finish(e.spell().getId(), e.hasFizzled() ? "fizzled" : "resolved");
    }

    @Subscribe
    public synchronized void removed(forge.game.event.GameEventSpellRemovedFromStack e) {
        if (e.sa() == null) { pending.clear(); return; }
        var action = game.getStack().getResolvingAbility();
        boolean counter = action != null && action.getApi() == forge.game.ability.ApiType.Counter;
        finish(e.sa().getId(), counter ? "countered" : "removed");
    }

    private void finish(int ability, String outcome) {
        var ids = pending.get(ability);
        if (ids == null || ids.isEmpty()) return;
        JsonObject m = new JsonObject();
        m.addProperty("type", "fx");
        m.addProperty("fx", "stack");
        m.addProperty("stackId", ids.pop());
        m.addProperty("outcome", outcome);
        if (ids.isEmpty()) pending.remove(ability);
        for (ClientConnection c : clients) c.send(m);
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
