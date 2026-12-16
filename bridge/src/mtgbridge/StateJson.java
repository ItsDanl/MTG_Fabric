package mtgbridge;

import com.google.common.collect.Multiset;
import com.google.gson.JsonArray;
import com.google.gson.JsonObject;
import forge.game.GameEntityView;
import forge.game.GameView;
import forge.game.card.CardView;
import forge.game.card.CardView.CardStateView;
import forge.game.card.CounterType;
import forge.game.combat.CombatView;
import forge.game.combat.Combat;
import forge.game.combat.CombatUtil;
import forge.game.card.Card;
import forge.game.player.PlayerView;
import forge.game.spellability.StackItemView;
import forge.util.collect.FCollection;

import java.util.ArrayList;
import java.util.List;

/**
 * Turns Forge's "view" objects (the read-only picture of a game that Forge
 * itself gives to its UIs) into JSON that Unity can read.
 *
 * Every card gets an "id" that stays the same while it's in the game, so Unity
 * can tell "this is the same Sol Ring that was in my hand" and animate it moving.
 */
public class StateJson {

    /** Snapshot with everything visible (AI vs AI watching / testing). */
    public static JsonObject snapshot(GameView game) {
        return snapshot(game, null);
    }

    /**
     * Builds a full snapshot of the board. See docs/PROTOCOL.md for the shape.
     * @param viewerIds the player ids this screen controls. Cards are included only if Forge lets one of
     *                  them see the card (CardView.canBeShownToAny). null = show everything.
     */
    public static JsonObject snapshot(GameView game, java.util.Set<Integer> viewerIds) {
        List<PlayerView> viewers = null;
        if (viewerIds != null) {
            viewers = new ArrayList<>();
            for (PlayerView p : game.getPlayers()) if (viewerIds.contains(p.getId())) viewers.add(p);
        }
        JsonObject root = new JsonObject();
        root.addProperty("type", "state");
        root.addProperty("turn", game.getTurn());
        root.addProperty("phase", game.getPhase() == null ? "" : game.getPhase().name());
        PlayerView active = game.getPlayerTurn();
        root.addProperty("activePlayerId", active == null ? -1 : active.getId());
        root.addProperty("round", MatchFlow.round(game.getGame(), game.getTurn(), active == null ? -1 : active.getId()));
        // Who Forge is waiting on to act or pass right now (responding to a spell or trigger, or acting in a phase).
        forge.game.player.Player priority = game.getGame() == null ? null : game.getGame().getPhaseHandler().getPriorityPlayer();
        root.addProperty("priorityPlayerId", priority == null ? -1 : priority.getId());
        root.addProperty("gameOver", game.isGameOver());
        root.addProperty("mulligan", game.isMulligan()); // Forge: a player is putting cards on the bottom after a mulligan
        // Day / night (daybound and nightbound cards): only once a card has made it day.
        if (game.getGame() != null && !game.getGame().isNeitherDayNorNight())
            root.addProperty("dayTime", game.getGame().isDay() ? "day" : "night");

        // Collect every commander in the game, so we can report commander damage per player.
        List<CardView> allCommanders = new ArrayList<>();
        for (PlayerView p : game.getPlayers()) {
            if (p.getCommanders() != null) allCommanders.addAll(p.getCommanders());
        }

        JsonArray players = new JsonArray();
        for (PlayerView p : game.getPlayers()) {
            players.add(player(p, allCommanders, viewers));
        }
        root.add("players", players);

        // The stack: spells and abilities waiting to resolve. Top of stack first.
        JsonArray stack = new JsonArray();
        if (game.getStack() != null) {
            for (StackItemView item : game.getStack()) {
                JsonObject s = new JsonObject();
                s.addProperty("id", item.getId());
                s.addProperty("text", item.getText());
                // What kind of thing this is, so the screen can say "cast" / "activated" / "triggered".
                s.addProperty("kind", item.isTrigger() ? "trigger" : item.isAbility() ? "ability" : "spell");
                s.addProperty("sourceCardId", item.getSourceCard() == null ? -1 : item.getSourceCard().getId());
                s.addProperty("controllerId", item.getActivatingPlayer() == null ? -1 : item.getActivatingPlayer().getId());
                // For "always pass for this" / "always yes / no" (Forge's auto-yield keys).
                if (item.isAbility() && item.getKey() != null && !item.getKey().isEmpty()) s.addProperty("yieldKey", item.getKey());
                if (item.isOptionalTrigger()) s.addProperty("optionalTrigger", true);
                CardView source = item.getSourceCard();
                if (source != null && source.getCurrentState() != null && (viewers == null || source.canBeShownToAny(viewers)))
                    s.add("source", card(source)); // the card on the stack, or the permanent whose ability this is
                // Targets, as Forge desktop draws its targeting arrows (TargetingOverlay).
                JsonArray tc = new JsonArray(), tp = new JsonArray(), ts = new JsonArray();
                // Forge leaves these null when an item has no targets of that kind.
                if (item.getTargetCards() != null) for (CardView c : item.getTargetCards()) tc.add(c.getId());
                if (item.getTargetPlayers() != null) for (PlayerView p : item.getTargetPlayers()) tp.add(p.getId());
                if (item.getTargetStackItems() != null) for (StackItemView t : item.getTargetStackItems()) ts.add(t.getId());
                s.add("targetCardIds", tc);
                s.add("targetPlayerIds", tp);
                s.add("targetStackIds", ts);
                MatchFlow.describe(game.getGame(), item, s);
                stack.add(s);
            }
        }
        root.add("stack", stack);
        root.add("combat", combat(game, viewers));
        return root;
    }

    /** One entry per attacker, read the same way Forge desktop draws its combat arrows (TargetingOverlay). */
    private static JsonArray combat(GameView view, List<PlayerView> viewers) {
        CombatView combat = view.getCombat();
        JsonArray arr = new JsonArray();
        if (combat == null) return arr;
        Combat live = view.getGame() == null ? null : view.getGame().getCombat();
        var choices = new java.util.HashMap<Integer, JsonArray>();
        if (live != null && viewers != null && view.getPhase() == forge.game.phase.PhaseType.COMBAT_DECLARE_BLOCKERS) {
            var attacks = live.getAttackers();
            for (Card attack : attacks) choices.put(attack.getId(), new JsonArray());
            for (var viewer : viewers) {
                var player = view.getGame().getPlayer(viewer);
                if (player == null || viewer.getHasLost()) continue;
                for (Card blocker : player.getCreaturesInPlay()) {
                    Combat preview = live;
                    // For a single blocker dragging onto a different attacker means moving it.
                    // Evaluate that choice on detached assignments, never mutate the real combat.
                    if (live.isBlocking(blocker) && forge.game.card.BlockCapacity.of(blocker.getView()) == 1) {
                        preview = new Combat(live, new forge.game.IEntityMap() {
                            public forge.game.Game getGame() { return view.getGame(); }
                            public forge.game.GameObject map(forge.game.GameObject object) { return object; }
                        });
                        preview.undoBlockingAssignment(blocker);
                    }
                    for (Card attack : attacks) {
                        if (CombatUtil.canBlock(attack, blocker, preview))
                            choices.get(attack.getId()).add(blocker.getId());
                    }
                }
            }
        }
        for (CardView attacker : combat.getAttackers()) {
            JsonObject a = new JsonObject();
            a.addProperty("attackerId", attacker.getId());
            GameEntityView defender = combat.getDefender(attacker);
            if (defender instanceof PlayerView player && player.getHasLost()) continue;
            if (defender != null) {
                a.addProperty("defenderId", defender.getId());
                a.addProperty("defenderIsPlayer", defender instanceof PlayerView);
            }
            JsonArray blockers = new JsonArray();
            FCollection<CardView> planned = combat.getPlannedBlockers(attacker); // includes blocks being declared
            if (planned != null) for (CardView b : planned) blockers.add(b.getId());
            a.add("blockerIds", blockers);
            if (choices.containsKey(attacker.getId())) a.add("legalBlockerIds", choices.get(attacker.getId()));
            arr.add(a);
        }
        return arr;
    }

    private static JsonObject player(PlayerView p, List<CardView> allCommanders, List<PlayerView> viewers) {
        JsonObject o = new JsonObject();
        o.addProperty("id", p.getId());
        o.addProperty("name", p.getName());
        o.addProperty("life", p.getLife());
        if (p.getHasLost()) o.addProperty("lost", true); // out of the game (team games go on without them)
        o.addProperty("libraryCount", sizeOf(p.getLibrary()));
        // This turn's limits, as Forge's player panel shows them.
        o.addProperty("handLimit", p.getMaxHandString());   // "7", or "unlimited"
        o.addProperty("landsPlayed", p.getNumLandThisTurn());
        o.addProperty("landLimit", p.getMaxLandString());   // "1", or "unlimited"
        o.addProperty("drawnThisTurn", p.getNumDrawnThisTurn());

        // Commander damage this player has TAKEN from each commander (only non-zero entries).
        JsonArray cmdDamage = new JsonArray();
        for (CardView cmd : allCommanders) {
            int dmg = p.getCommanderDamage(cmd);
            if (dmg > 0) {
                JsonObject d = new JsonObject();
                d.addProperty("commanderId", cmd.getId());
                d.addProperty("damage", dmg);
                cmdDamage.add(d);
            }
        }
        o.add("commanderDamageTaken", cmdDamage);

        JsonArray commanderIds = new JsonArray();
        JsonObject commanderCasts = new JsonObject(); // times cast from the command zone (tax = 2 per cast)
        if (p.getCommanders() != null) for (CardView c : p.getCommanders()) {
            commanderIds.add(c.getId());
            commanderCasts.addProperty(String.valueOf(c.getId()), p.getCommanderCast(c));
        }
        o.add("commanderIds", commanderIds);
        o.add("commanderCasts", commanderCasts);
        JsonArray opponents = new JsonArray(); // team-aware (Forge's own rule); everyone else is an ally
        if (p.getOpponents() != null) for (PlayerView op : p.getOpponents()) opponents.add(op.getId());
        o.add("opponentIds", opponents);
        o.add("counters", counters(p.getCounters()));

        o.addProperty("handCount", sizeOf(p.getHand()));
        o.add("hand", cards(p.getHand(), viewers));
        // Usually empty; holds library cards Forge lets the viewer see (searches, "look at the top N").
        o.add("library", viewers == null ? new JsonArray() : cards(p.getLibrary(), viewers));
        // The top card, when the viewer may see it ("play with the top card of your library revealed", "you may look
        // at the top card of your library any time", Future Sight...): the table shows it face up on the library.
        if (viewers != null && p.getLibrary() != null) {
            for (CardView top : p.getLibrary()) {
                if (top.canBeShownToAny(viewers) && top.getName() != null && !top.getName().isEmpty())
                    o.addProperty("libraryTopId", top.getId());
                break; // only the top card (Forge keeps the library top first)
            }
        }

        // Mana pool (floating mana), e.g. {"G": 2, "C": 1}. Needed for manual mana tapping.
        // Forge keys the pool by ManaAtom codes (colorless = ManaAtom.COLORLESS), not MagicColor's (colorless = 0):
        // reading it with MagicColor's codes hid colorless floating mana (Sol Ring, Wastes...) from the table.
        JsonObject pool = new JsonObject();
        for (byte color : forge.card.mana.ManaAtom.MANATYPES) {
            int n = p.getMana(color);
            if (n > 0) pool.addProperty(color == forge.card.mana.ManaAtom.COLORLESS ? "C" : forge.card.MagicColor.toShortString(color), n);
        }
        o.add("manaPool", pool);
        o.add("battlefield", cards(p.getBattlefield(), viewers));
        o.add("graveyard", cards(p.getGraveyard(), viewers));
        o.add("exile", cards(p.getExile(), viewers));
        o.add("command", cards(p.getCommand(), viewers));
        return o;
    }

    private static JsonArray cards(Iterable<CardView> list, List<PlayerView> viewers) {
        JsonArray arr = new JsonArray();
        if (list == null) return arr;
        for (CardView c : list) {
            if (viewers != null && !c.canBeShownToAny(viewers)) continue;
            // While Forge is in the middle of moving a card between zones, its view can be
            // briefly empty (no name, no owner). Skip it; it appears complete in the next snapshot.
            if (!c.isFaceDown() && (c.getCurrentState() == null || c.getCurrentState().getName() == null
                    || c.getCurrentState().getName().isEmpty())) {
                continue;
            }
            arr.add(card(c, viewers));
        }
        return arr;
    }

    static JsonObject card(CardView c) { return card(c, null); }

    /** @param viewers who will see it: a face-down card they may look at (their own morph, a card exiled face down
     *                 "you may look at", foretold) carries its real face as its back, so hovering it shows what it is. */
    static JsonObject card(CardView c, List<PlayerView> viewers) {
        JsonObject o = new JsonObject();
        o.addProperty("id", c.getId());
        CardStateView state = c.getCurrentState();
        boolean hidden = c.isFaceDown();
        o.addProperty("name", hidden ? "Face-down card" : state.getName());
        o.addProperty("faceDown", hidden);
        if (!hidden) {
            o.addProperty("setCode", state.getSetCode());
            String number = collectorNumber(state);
            if (number != null) o.addProperty("number", number); // the exact printing (its art)
            o.addProperty("manaCost", state.getManaCost() == null ? "" : state.getManaCost().toString());
            o.addProperty("typeLine", state.getType() == null ? "" : state.getType().toString());
            o.addProperty("text", state.getOracleText());
            if (state.getType() != null && state.getType().isCreature()) {
                o.addProperty("power", state.getPower());
                o.addProperty("toughness", state.getToughness());
                // Printed values, so the screen can colour changed power/toughness (up green, down red), as Arena does.
                int[] printed = c.isToken() ? null : printedPowerToughness(state.getName());
                if (printed != null) {
                    o.addProperty("basePower", printed[0]);
                    o.addProperty("baseToughness", printed[1]);
                }
            }
        }
        // The other side of a double-faced, modal, adventure or split card (what Forge calls its alternate state),
        // so the screen can show both sides. Only for cards whose face is visible anyway.
        boolean peek = hidden && viewers != null && c.canFaceDownBeShownToAny(viewers);
        if ((!hidden || peek) && c.hasAlternateState()) {
            CardStateView alt = c.getAlternateState();
            if (alt != null && alt.getName() != null && !alt.getName().isEmpty() && (hidden || !alt.getName().equals(state.getName()))) {
                if (peek) o.addProperty("peek", true); // only this viewer's snapshot: the real card is its back
                JsonObject back = new JsonObject();
                back.addProperty("id", c.getId());
                back.addProperty("name", alt.getName());
                back.addProperty("setCode", alt.getSetCode());
                String backNumber = collectorNumber(alt);
                if (backNumber != null) back.addProperty("number", backNumber);
                back.addProperty("manaCost", alt.getManaCost() == null ? "" : alt.getManaCost().toString());
                back.addProperty("typeLine", alt.getType() == null ? "" : alt.getType().toString());
                back.addProperty("text", alt.getOracleText());
                if (alt.getType() != null && alt.getType().isCreature()) {
                    back.addProperty("power", alt.getPower());
                    back.addProperty("toughness", alt.getToughness());
                }
                o.add("back", back);
            }
        }
        if (!hidden && state.getType() != null && state.getType().isCreature())
            o.addProperty("blockCapacity", forge.game.card.BlockCapacity.of(c));
        o.addProperty("tapped", c.isTapped());
        o.addProperty("summoningSick", c.isSick());
        o.addProperty("token", c.isToken());
        o.addProperty("commander", c.isCommander());
        o.addProperty("damage", c.getDamage());
        o.addProperty("controllerId", c.getController() == null ? -1 : c.getController().getId());
        o.addProperty("ownerId", c.getOwner() == null ? -1 : c.getOwner().getId());
        if (c.getAttachedTo() != null) o.addProperty("attachedToId", c.getAttachedTo().getId());
        if (c.getCounters() != null && !c.getCounters().isEmpty()) o.add("counters", counters(c.getCounters()));
        if (!hidden && state.getKeywords() != null) {
            JsonArray kw = new JsonArray();
            for (forge.game.keyword.Keyword k : SHOWN_KEYWORDS) if (state.hasKeyword(k)) kw.add(k.toString());
            if (state.hasWard()) kw.add("Ward");
            if (state.hasAnnihilator()) kw.add("Annihilator");
            if (!kw.isEmpty()) o.add("keywords", kw);
            // Every keyword with Forge's reminder text, parameters filled in (e.g. "Ward {2}"), for the hover panel.
            JsonArray rem = new JsonArray();
            java.util.Set<String> seen = new java.util.HashSet<>();
            for (forge.game.keyword.KeywordView k : state.getKeywords()) {
                if (k.title() == null || k.reminderText() == null || k.reminderText().isBlank() || !seen.add(k.title())) continue;
                JsonObject r = new JsonObject();
                r.addProperty("title", k.title());
                r.addProperty("text", k.reminderText());
                rem.add(r);
            }
            if (!rem.isEmpty()) o.add("reminders", rem);
        }
        return o;
    }

    /** The printing's collector number, from Forge's image key "c:Name|SET|artIndex" and its card database. */
    private static String collectorNumber(CardStateView state) {
        String key = state.getImageKey(null);
        if (key == null || !key.startsWith(forge.ImageKeys.CARD_PREFIX)) return null;
        String[] parts = key.substring(forge.ImageKeys.CARD_PREFIX.length()).split("\\|");
        if (parts.length < 3) return null;
        try {
            forge.item.PaperCard pc = forge.StaticData.instance().getCommonCards()
                    .getCard(parts[0], parts[1], Integer.parseInt(parts[2].replaceAll("\\D.*", "")));
            String n = pc == null ? null : pc.getCollectorNumber();
            return n == null || n.isEmpty() || n.equals(forge.item.IPaperCard.NO_COLLECTOR_NUMBER) ? null : n;
        } catch (NumberFormatException e) {
            return null;
        }
    }

    /** Keywords the client shows as effects/icons (current, including granted ones). */
    private static final forge.game.keyword.Keyword[] SHOWN_KEYWORDS = {
            forge.game.keyword.Keyword.FLYING, forge.game.keyword.Keyword.REACH, forge.game.keyword.Keyword.DEATHTOUCH,
            forge.game.keyword.Keyword.LIFELINK, forge.game.keyword.Keyword.HEXPROOF, forge.game.keyword.Keyword.SHROUD,
            forge.game.keyword.Keyword.INDESTRUCTIBLE, forge.game.keyword.Keyword.MENACE, forge.game.keyword.Keyword.HASTE,
            forge.game.keyword.Keyword.TRAMPLE, forge.game.keyword.Keyword.VIGILANCE, forge.game.keyword.Keyword.FIRST_STRIKE,
            forge.game.keyword.Keyword.DOUBLE_STRIKE, forge.game.keyword.Keyword.DEFENDER, forge.game.keyword.Keyword.INFECT,
    };

    /** A creature face's printed power and toughness, or null (unknown card, or "*" like Tarmogoyf). */
    static int[] printedPowerToughness(String name) {
        if (name == null || name.isEmpty()) return null;
        forge.card.CardRules rules = forge.StaticData.instance().getCommonCards().getRules(name, true);
        if (rules == null) return null;
        for (forge.card.ICardFace face : new forge.card.ICardFace[] {rules.getMainPart(), rules.getOtherPart()}) {
            if (face == null || !name.equals(face.getName())) continue;
            String p = face.getPower(), t = face.getToughness();
            if (p == null || t == null || p.contains("*") || t.contains("*")) return null;
            return new int[] {face.getIntPower(), face.getIntToughness()};
        }
        return null;
    }

    /** Forge's plain-language reminder text per keyword, sent once so the client can explain keywords on hover. */
    public static JsonObject glossary() {
        JsonObject g = new JsonObject();
        g.addProperty("type", "glossary");
        JsonObject kw = new JsonObject();
        for (forge.game.keyword.Keyword k : forge.game.keyword.Keyword.values())
            if (k.getReminderText() != null && !k.getReminderText().isBlank()) kw.addProperty(k.toString(), k.getReminderText());
        g.add("keywords", kw);
        // Forge's own short label and colour per counter type (keyed like the "counters" maps: getName()).
        JsonObject counters = new JsonObject();
        for (forge.game.card.CounterEnumType t : forge.game.card.CounterEnumType.values()) {
            JsonObject c = new JsonObject();
            c.addProperty("label", t.getCounterOnCardDisplayName());
            c.addProperty("color", String.format("#%02X%02X%02X", t.getRed(), t.getGreen(), t.getBlue()));
            counters.add(t.getName(), c);
        }
        g.add("counters", counters);
        return g;
    }

    /** Counter name → amount, e.g. {"P1P1": 2} on a card or {"POISON": 3} on a player. */
    private static JsonObject counters(Multiset<CounterType> counters) {
        JsonObject o = new JsonObject();
        if (counters != null) for (var entry : counters.entrySet()) o.addProperty(entry.getElement().getName(), entry.getCount());
        return o;
    }

    private static int sizeOf(Iterable<?> it) {
        if (it == null) return 0;
        int n = 0;
        for (Object ignored : it) n++;
        return n;
    }
}
