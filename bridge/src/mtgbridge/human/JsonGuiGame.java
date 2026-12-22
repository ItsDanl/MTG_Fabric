package mtgbridge.human;

import com.google.gson.JsonArray;
import com.google.gson.JsonElement;
import com.google.gson.JsonObject;
import forge.LobbyPlayer;
import forge.deck.CardPool;
import forge.game.GameEntityView;
import forge.game.GameView;
import forge.game.card.CardView;
import forge.game.phase.PhaseType;
import forge.game.player.DelayedReveal;
import forge.game.player.IHasIcon;
import forge.game.player.PlayerView;
import forge.game.spellability.SpellAbilityView;
import forge.game.spellability.StackItemView;
import forge.game.staticability.StaticAbility;
import forge.game.staticability.StaticAbilityCantBeCast;
import forge.game.staticability.StaticAbilityMode;
import forge.game.zone.ZoneType;
import forge.gamemodes.match.input.InputLondonMulligan;
import forge.gamemodes.match.input.InputPassPriority;
import forge.gamemodes.match.AbstractGuiGame;
import forge.gamemodes.match.Selection;
import forge.gamemodes.match.YieldController;
import forge.gamemodes.match.YieldUpdate;
import forge.localinstance.properties.ForgePreferences;
import forge.interfaces.IGameController;
import forge.interfaces.IMacroSystem;
import forge.item.PaperCard;
import forge.localinstance.skin.FSkinProp;
import forge.player.PlayerZoneUpdate;
import forge.trackable.TrackableCollection;
import forge.trackable.TrackableObject;
import forge.util.FSerializableFunction;
import forge.util.ITriggerEvent;
import mtgbridge.StateJson;

import java.util.ArrayList;
import java.util.EnumSet;
import java.util.HashSet;
import java.util.LinkedHashMap;
import java.util.List;
import java.util.Map;
import java.util.Set;
import java.util.concurrent.Executors;
import java.util.concurrent.ScheduledExecutorService;
import java.util.concurrent.TimeUnit;
import java.util.concurrent.atomic.AtomicBoolean;

/**
 * OPTION B: one human player's "screen", as seen by Forge's own human controller (PlayerControllerHuman).
 *
 * Forge calls these methods exactly as it would call its desktop window. We translate them to JSON:
 *   - board changes            -> "state"     (snapshot, only this player's hand is visible)
 *   - prompt + OK/Cancel       -> "prompt"
 *   - what can be clicked      -> "selection"
 *   - questions (choose, etc.) -> "request"   (we WAIT for a "reply")
 *   - popups                   -> "message"
 * And the screen's clicks come back as "action"s (see onAction), which we hand to Forge's game controller.
 *
 * Protocol details: docs/PROTOCOL.md (version 2).
 */
public class JsonGuiGame extends AbstractGuiGame {

    private final ClientConnection client;
    private final Set<Integer> myPlayerIds = new HashSet<>();
    // Phases where this player wants to stop and get priority (others are auto-passed, Arena-style).
    private volatile Set<PhaseType> stopsOnMyTurn = EnumSet.of(PhaseType.MAIN1, PhaseType.MAIN2);
    private volatile Set<PhaseType> stopsOnOthersTurns = EnumSet.of(PhaseType.END_OF_TURN);

    // Board updates arrive in bursts; we send at most one snapshot per 40 ms.
    private final ScheduledExecutorService stateSender = Executors.newSingleThreadScheduledExecutor(r -> {
        Thread t = new Thread(r, "state-sender");
        t.setDaemon(true);
        return t;
    });
    private final AtomicBoolean stateQueued = new AtomicBoolean(false);

    /** Every human screen of this match (one match per server process): emotes go to all of them. */
    private static final List<JsonGuiGame> SCREENS = new java.util.concurrent.CopyOnWriteArrayList<>();
    /** The emotes players can send (a fixed set, no free text). */
    private static final Set<String> EMOTES = Set.of("hello", "gg", "nice", "thinking", "oops", "wow");
    /**
     * The player being asked Keep / Mulligan right now, or -1. Forge asks one player at a time; every screen is
     * told who it is (state "mulliganDeciderId") so the others can show "Waiting for X to mulligan" over their
     * own opening hand instead of a blank table.
     */
    private static volatile int mulliganDeciderId = -1;

    private final PublicSeatCosmetics.Roster publicStyles;
    public JsonGuiGame(ClientConnection client) { this(client, new PublicSeatCosmetics.Roster()); }
    JsonGuiGame(ClientConnection client, PublicSeatCosmetics.Roster publicStyles) {
        this.client = client;
        this.publicStyles = publicStyles;
        client.setActionHandler(this::onAction);
        client.setOnReattach(() -> sendState(true)); // a rejoining screen first needs the board, even if unchanged
        SCREENS.add(this);
    }

    // =====================================================================
    //  Board state
    // =====================================================================

    /** Sends a snapshot right now. Called before every prompt/request so the screen is up to date. */
    private void sendStateNow() { sendState(false); }

    /** The last snapshot this screen was sent (its JSON text), to skip sending the same board twice. */
    private String lastStateSent;
    private volatile JsonObject lastState;
    private final Object stateLock = new Object();

    /**
     * Sends a snapshot unless the screen already has exactly this one. Every prompt, selection and request sends
     * the state first, and Forge's update events queue another 40 ms later, so about half the snapshots used to be
     * identical to the previous one; each still cost the screen a frame and a full redraw before the question
     * behind it could be shown. {@code force}: a rejoining screen starts empty and needs it anyway.
     */
    private void sendState(boolean force) { sendState(force, true); }

    /** False: nothing was sent, a card is between two zones ({@code settled} true sends it all the same). */
    private boolean sendState(boolean force, boolean settled) {
        GameView gv = getGameView();
        if (gv == null) return true;
        JsonObject state = StateJson.snapshot(gv, myPlayerIds);
        if (!settled && MovingCards.any(lastState, state)) return false;
        publicStyles.paint(gv, state);
        // This seat's active yield (Forge passes for it until then): "turn", "stack", "marker" or absent.
        if (getGameController() instanceof forge.player.PlayerControllerHuman h) {
            YieldController yc = h.getYieldController();
            String y = yc.autoPassUntilEndOfTurn() ? "turn" : yc.autoPassUntilStackEmpty() ? "stack"
                    : yc.getAutoPassUntilMarker() != null ? "marker" : null;
            if (y != null) state.addProperty("yield", y);
            if (savedInterrupts != null && !yc.autoPassUntilEndOfTurn()) { // Shift+Enter's pass is over
                savedInterrupts.forEach(yc::setPref);
                savedInterrupts = null;
            }
        }
        // Only before the first turn: the opening-hand decisions.
        int decider = mulliganDeciderId;
        if (decider >= 0 && gv.getTurn() == 0) state.addProperty("mulliganDeciderId", decider);
        String text = state.toString();
        synchronized (stateLock) { // the game thread and the 40 ms coalescer both send
            if (force || !text.equals(lastStateSent)) {
                lastStateSent = text;
                lastState = state;
                client.send(state);
            }
        }
        sendNewLogEntries(gv);
        return true;
    }

    /** Forge's yield interrupt preferences (what stops a pass). */
    private static final ForgePreferences.FPref[] INTERRUPTS = {
            ForgePreferences.FPref.YIELD_INTERRUPT_ON_ATTACKERS, ForgePreferences.FPref.YIELD_INTERRUPT_ON_OPPONENT_SPELL,
            ForgePreferences.FPref.YIELD_INTERRUPT_ON_TARGETING, ForgePreferences.FPref.YIELD_INTERRUPT_ON_TRIGGERS,
            ForgePreferences.FPref.YIELD_INTERRUPT_ON_REVEAL, ForgePreferences.FPref.YIELD_INTERRUPT_ON_MASS_REMOVAL };
    /** The player's interrupts while a Shift+Enter pass ignores them (restored when it ends), else null. */
    private volatile java.util.Map<ForgePreferences.FPref, String> savedInterrupts;

    /** Forge's game log entries already sent (the log only grows, except when undo truncates it). */
    private int logSent;
    /** Log kinds not forwarded: phases and mana are noise; spells cast come from the stack in the state. */
    private static final Set<forge.game.GameLogEntryType> LOG_SKIP = EnumSet.of(
            forge.game.GameLogEntryType.PHASE, forge.game.GameLogEntryType.MANA, forge.game.GameLogEntryType.STACK_ADD);

    /**
     * Forge's own game log (the one its desktop log panel and network clients show), forwarded as it grows:
     * {"type":"log","entries":[{kind,text,cardId?}],"reset"?}. "reset" = undo shortened the log; this is all of it.
     */
    private synchronized void sendNewLogEntries(GameView gv) {
        forge.game.GameLog log = gv.getGameLog();
        if (log == null) return;
        List<forge.game.GameLogEntry> all = log.getAllEntries();
        boolean reset = all.size() < logSent;
        if (reset) logSent = 0;
        if (all.size() == logSent) return;
        JsonArray entries = new JsonArray();
        for (forge.game.GameLogEntry e : all.subList(logSent, all.size())) {
            if (LOG_SKIP.contains(e.type())) continue;
            JsonObject o = new JsonObject();
            o.addProperty("kind", e.type().name());
            o.addProperty("text", e.message());
            if (e.sourceCard() != null) o.addProperty("cardId", e.sourceCard().getId());
            entries.add(o);
        }
        logSent = all.size();
        if (entries.isEmpty() && !reset) return;
        JsonObject m = new JsonObject();
        m.addProperty("type", "log");
        if (reset) m.addProperty("reset", true);
        m.add("entries", entries);
        client.send(m);
    }

    /** Coalesces many small updates into one snapshot. */
    private void queueState() {
        if (stateQueued.compareAndSet(false, true)) {
            stateSender.schedule(() -> { stateQueued.set(false); sendSettled(8); }, 40, TimeUnit.MILLISECONDS);
        }
    }

    /** The coalescer reads the board while the game thread works on it: it waits (at most 8 x 20 ms) for a card
     *  that has left the battlefield but has not reached its graveyard yet, or the screen could not show it die. */
    private void sendSettled(int tries) {
        if (!sendState(false, tries <= 0))
            stateSender.schedule(() -> sendSettled(tries - 1), 20, TimeUnit.MILLISECONDS);
    }

    @Override public void setGameView(GameView gameView) { super.setGameView(gameView); queueState(); }
    @Override protected void updateCurrentPlayer(PlayerView player) { queueState(); }
    @Override public void updatePhase(boolean saveState) { queueState(); }
    @Override public void updateTurn(PlayerView player) { queueState(); }
    @Override public void updateZones(Iterable<PlayerZoneUpdate> zonesToUpdate) { queueState(); }
    @Override public void updateCards(Iterable<CardView> cards) { queueState(); }
    @Override public void updateLives(Iterable<PlayerView> livesUpdate) { queueState(); }
    @Override public void updateManaPool(Iterable<PlayerView> manaPoolUpdate) { queueState(); }
    @Override public void updateStack() { queueState(); }
    @Override public void refreshField() { queueState(); }
    // Combat changes (attackers, then blocks) go out at once, not coalesced: when the AI declares blocks and damage
    // follows within the 40 ms window, the blocks would otherwise never reach the screen (the client animates who
    // hits whom from them).
    @Override public void showCombat() { sendStateNow(); }
    @Override public void showManaPool(PlayerView player) { queueState(); }
    @Override public void hideManaPool(PlayerView player) { queueState(); }

    @Override
    public void openView(TrackableCollection<PlayerView> myPlayers) {
        myPlayerIds.clear();
        JsonArray ids = new JsonArray();
        for (PlayerView p : myPlayers) { myPlayerIds.add(p.getId()); ids.add(p.getId()); }
        JsonObject m = new JsonObject();
        m.addProperty("type", "openView");
        m.add("myPlayerIds", ids);
        client.send(m);
        sendStateNow();
    }

    @Override public void afterGameEnd() { sendStateNow(); simple("afterGameEnd", null); }
    @Override public void finishGame() { simple("finishGame", null); }

    // =====================================================================
    //  Prompts, buttons, selection highlights
    // =====================================================================

    private InputLondonMulligan freeMulligan;

    @Override
    public void showPromptMessage(PlayerView playerView, String message, CardView card) {
        // London sets its buttons, then calls showPromptMessage on this same input.
        // Finish only that input, never a delayed OK that could confirm a later decision.
        if (freeMulligan != null && getGameController() instanceof forge.player.PlayerControllerHuman h
                && h.getInputQueue().getInput() == freeMulligan) {
            var input = freeMulligan;
            freeMulligan = null;
            input.selectButtonOK();
            return;
        }
        sendStateNow();
        JsonObject m = new JsonObject();
        m.addProperty("type", "prompt");
        m.addProperty("playerId", playerView == null ? -1 : playerView.getId());
        m.addProperty("message", message == null ? "" : message);
        if (card == null) {
            CardView asking = confirmSource();
            if (asking != null && canSee(asking)) card = asking;
        }
        if (card != null) {
            m.addProperty("cardId", card.getId());
            if (!card.isFaceDown() && canSee(card)) m.addProperty("sourceName", card.getCurrentState().getName());
        }
        // Forge's yes/no questions (InputConfirm: optional replacement effects such as dredge, "may" triggers, free
        // casts, optional payments, top-or-bottom...) look like any prompt with two buttons. Marking them lets the
        // client ask them centre-stage with plain wording. InputConfirm is already on the input stack when it
        // shows its message (InputSyncronizedBase.showAndWait pushes it first).
        if (getGameController() instanceof forge.player.PlayerControllerHuman h
                && h.getInputQueue().getInput() instanceof forge.gamemodes.match.input.InputConfirm)
            m.addProperty("question", true);
        if (getGameController() instanceof forge.player.PlayerControllerHuman h
                && h.getInputQueue().getInput() instanceof forge.gamemodes.match.input.InputPayMana)
            m.addProperty("payingMana", true);
        client.send(m);
        passAfterOwnPlay();
    }

    private static boolean untapsCreatures(StackItemView top) {
        return top != null && top.isTrigger() && top.getText() != null
                && top.getText().toLowerCase(java.util.Locale.ROOT).contains("untap all creatures");
    }

    // Forge's AvailableActions deliberately omits mana abilities. Right before its
    // priority scan, interrupt the "no actions" shortcut for this window only.
    // Explicit player yields and normal phase preferences still take precedence.
    @com.google.common.eventbus.Subscribe
    public void beforePriority(forge.game.event.GameEventPlayerPriority event) {
        if (event.priority() == null || !myPlayerIds.contains(event.priority().getId())
                || !(getGameController() instanceof forge.player.PlayerControllerHuman h)
                || !untapsCreatures(h.getGame().getView().peekStack())) return;
        YieldController yields = h.getYieldController();
        if (yields.isYieldActive() || !yields.getBoolPref(ForgePreferences.FPref.YIELD_AUTO_PASS_NO_ACTIONS)) return;
        for (var creature : h.getPlayer().getCreaturesInPlay()) {
            if (creature.isTapped() || creature.isSick() || creature.getManaAbilities().isEmpty()) continue;
            var pref = ForgePreferences.FPref.YIELD_AUTO_PASS_RESPECTS_INTERRUPTS;
            synchronized (yields) {
                String prior = yields.getStringPref(pref);
                try {
                    yields.setPref(pref, "true");
                    yields.applyInterrupt();
                } finally {
                    yields.setPref(pref, prior);
                }
            }
            return;
        }
    }

    /** Arena-style: after you cast a spell or your ability goes on the stack, you pass priority (setPassAfterCast). */
    private volatile boolean passAfterCast = false;
    /** Stack items this screen already passed for (each item once: a later priority with it on top is a real stop). */
    private final Set<Integer> passedOwnStackIds = java.util.concurrent.ConcurrentHashMap.newKeySet();

    /**
     * Forge gives the caster priority first after a spell or ability goes on the stack (the rules allow responding to
     * your own spell). Arena passes it for you, so friends don't have to press Resolve after every play. When this
     * player gets priority with their own new item on top, pass once for it, shortly after, and only if Forge is
     * still waiting on that same priority. Full control (Ctrl) turns this off on the client.
     */
    private void passAfterOwnPlay() {
        if (!passAfterCast || !(getGameController() instanceof forge.player.PlayerControllerHuman h)) return;
        Object input = h.getInputQueue().getInput();
        if (!(input instanceof forge.gamemodes.match.input.InputPassPriority)) return;
        GameView gv = getGameView();
        if (gv == null || gv.getStack() == null) return;
        StackItemView top = null;
        for (StackItemView item : gv.getStack()) { top = item; break; } // top of the stack first
        if (top == null) return;
        // Do not skip the window to tap mana creatures before an untap trigger resolves.
        if (untapsCreatures(top)) return;
        PlayerView by = top.getActivatingPlayer();
        if (by == null || !myPlayerIds.contains(by.getId()) || !passedOwnStackIds.add(top.getId())) return;
        // The screen gets a state with the spell on the stack before we pass: otherwise the batched updates could
        // skip it, and the card would go straight from the hand to the graveyard without being shown.
        sendStateNow();
        IDLE_CHECK.schedule(() -> {
            if (passAfterCast && h.getInputQueue().getInput() == input) h.selectButtonOk();
        }, 60, java.util.concurrent.TimeUnit.MILLISECONDS);
    }

    @Override
    public void updateButtons(PlayerView owner, String label1, String label2, boolean enable1, boolean enable2, boolean focus1) {
        // An enabled OK with no cards selected means the initial tuck count was zero.
        // After a paid mulligan OK becomes enabled only when the player has picked cards.
        freeMulligan = null;
        if (enable1 && !enable2 && getGameController() instanceof forge.player.PlayerControllerHuman h
                && h.getInputQueue().getInput() instanceof InputLondonMulligan input
                && input.getSelectedCards().isEmpty()) {
            freeMulligan = input;
            return;
        }
        // A player who is out (conceded or died) in a team game that goes on can still be handed priority on their
        // team's shared turn; nobody would answer, so the game would wait. Pass for them.
        if (owner != null && owner.getHasLost() && enable1) {
            IGameController controller = getGameController();
            if (controller != null) IDLE_CHECK.schedule(controller::selectButtonOk, 50, java.util.concurrent.TimeUnit.MILLISECONDS);
            return;
        }
        trackMulliganDecider(owner, label1, enable1);
        JsonObject m = new JsonObject();
        m.addProperty("type", "buttons");
        m.add("ok", button(label1, enable1));
        m.add("cancel", button(label2, enable2));
        m.addProperty("focusOk", focus1);
        client.send(m);
    }

    /**
     * Forge shows Keep / Mulligan (OK button labelled "Keep") to the player whose turn it is to decide. When it
     * appears, that player becomes the decider; when their buttons change to anything else (they kept, or moved on
     * to putting cards on the bottom), they no longer are. Every screen gets a fresh state either way.
     */
    private void trackMulliganDecider(PlayerView owner, String label1, boolean enable1) {
        boolean asking = enable1 && "Keep".equals(label1);
        int before = mulliganDeciderId;
        if (asking) {
            if (owner != null) mulliganDeciderId = owner.getId();
            else if (!myPlayerIds.isEmpty()) mulliganDeciderId = myPlayerIds.iterator().next();
        }
        else if (!asking && before >= 0 && (owner == null ? myPlayerIds.contains(before) : owner.getId() == before))
            mulliganDeciderId = -1;
        if (mulliganDeciderId != before)
            for (JsonGuiGame screen : SCREENS) screen.queueState();
    }

    private static JsonObject button(String label, boolean enabled) {
        JsonObject b = new JsonObject();
        b.addProperty("label", label == null ? "" : label);
        b.addProperty("enabled", enabled);
        return b;
    }

    /** Forge tells us which cards/players/stack items can be clicked right now. Great for Arena-style highlights. */
    @Override
    public void setSelection(Selection next) {
        super.setSelection(next);
        JsonObject m = new JsonObject();
        m.addProperty("type", "selection");
        m.add("selectableCardIds", ids(next.cards()));
        activationBlocks = activationBlocks();
        JsonArray actionable = new JsonArray();
        for (var c : next.actionable())
            if (!activationBlocks.containsKey(c.getId())) actionable.add(c.getId());
        m.add("actionableCardIds", actionable);
        addByKind(m, next.chosen(), "chosenIds", "chosenPlayerIds", "chosenStackIds");
        addByKind(m, next.targets(), null, "selectablePlayerIds", "selectableStackIds");
        m.addProperty("min", next.min());
        m.addProperty("max", next.max());
        client.send(m);
    }

    private volatile Map<Integer, String> activationBlocks = Map.of();

    // Forge's time-budgeted action hints can include prohibited activations. Reuse
    // Forge's live static-effect predicate, only for our own face-up permanents in
    // priority. Never restrict payment, targeting, or the action sent to Forge.
    private Map<Integer, String> activationBlocks() {
        if (!(getGameController() instanceof forge.player.PlayerControllerHuman h)
                || !(h.getInputQueue().getInput() instanceof InputPassPriority)) return Map.of();
        List<StaticAbility> prohibitions = new ArrayList<>();
        for (var source : h.getGame().getCardsIn(ZoneType.STATIC_ABILITIES_SOURCE_ZONES)) {
            for (var rule : source.getStaticAbilities()) {
                if (rule.checkConditions(StaticAbilityMode.CantBeActivated)) prohibitions.add(rule);
            }
        }
        if (prohibitions.isEmpty()) return Map.of();
        Map<Integer, String> result = new LinkedHashMap<>();
        for (var c : h.getPlayer().getCardsIn(ZoneType.Battlefield)) {
            if (c.isFaceDown()) continue;
            for (var rule : prohibitions) {
                boolean found = false, blocked = true;
                for (var ability : c.getSpellAbilities()) {
                    if (!ability.isActivatedAbility()) continue;
                    found = true;
                    if (!StaticAbilityCantBeCast.applyCantBeActivatedAbility(rule, ability, c, h.getPlayer())) {
                        blocked = false;
                        break;
                    }
                }
                if (found && blocked) {
                    var source = rule.getHostCard();
                    String label = source != null && source.isInPlay() && !source.isFaceDown()
                            ? source.getName() : "A continuous effect";
                    result.put(c.getId(), label + " prevents you from activating " + c.getName() + ".");
                    break;
                }
            }
        }
        return result;
    }

    /** Forge mixes cards, players and stack items in one list; the protocol keeps them apart (ids can collide). */
    private static void addByKind(JsonObject m, List<TrackableObject> objects, String cardsKey, String playersKey, String stackKey) {
        JsonArray cards = new JsonArray(), players = new JsonArray(), stack = new JsonArray();
        for (TrackableObject t : objects) {
            if (t instanceof CardView) cards.add(t.getId());
            else if (t instanceof PlayerView) players.add(t.getId());
            else if (t instanceof StackItemView) stack.add(t.getId());
        }
        if (cardsKey != null) m.add(cardsKey, cards);
        m.add(playersKey, players);
        m.add(stackKey, stack);
    }

    @Override public void flashIncorrectAction() { simple("flashIncorrectAction", null); }
    @Override public void alertUser() { simple("alertUser", null); }
    @Override public void message(String message, String title) { simple("message", message, title); }
    @Override public void showErrorDialog(String message, String title) { simple("error", message, title); }

    // =====================================================================
    //  Questions: send a "request" and WAIT for the player's "reply"
    // =====================================================================

    @Override
    public boolean showConfirmDialog(String message, String title, String yesButtonText, String noButtonText, boolean defaultYes) {
        List<String> options = List.of(yesButtonText == null ? "Yes" : yesButtonText, noButtonText == null ? "No" : noButtonText);
        int i = askOption("confirm", title, message, null, options, defaultYes ? 0 : 1);
        return i == 0;
    }

    @Override
    public boolean confirm(CardView c, String question, boolean defaultIsYes, List<String> options) {
        List<String> opts = (options == null || options.size() < 2) ? List.of("Yes", "No") : options;
        int i = askOption("confirm", null, question, c, opts, defaultIsYes ? 0 : 1);
        return i == 0;
    }

    @Override
    public int showOptionDialog(String message, String title, FSkinProp icon, List<String> options, int defaultOption) {
        return askOption("option", title, message, null, options, defaultOption);
    }

    /**
     * Forge's number questions (X costs, "choose a number"). AbstractGuiGame turns them into a list "0…9, Other…";
     * here they are one "number" request with the bounds, so the client can show a stepper. Same answer rules:
     * a number in [min, max], or null (cancel) where Forge allows it.
     */
    @Override
    public Integer getInteger(String message, int min, int max, boolean sortDesc) {
        return askInteger(message, min, max);
    }

    @Override
    public Integer getInteger(String message, int min, int max, int cutoff) {
        return askInteger(message, min, max);
    }

    /**
     * For Forge's "Choose X for <card>": the largest X this player can pay for now, from Forge's own mana estimate
     * (ComputerUtilMana: lands, rocks, creatures, the pool) minus the spell's fixed cost. -1 if not an X cost.
     */
    private int affordableX(String message) {
        String prefix = "Choose X for ";
        if (message == null || !message.startsWith(prefix)) return -1;
        if (!(getGameController() instanceof forge.player.PlayerControllerHuman h)) return -1;
        forge.game.player.Player p = h.getPlayer();
        String name = message.substring(prefix.length()).trim();
        for (forge.game.card.Card c : p.getGame().getCardsInGame()) {
            if (c.getController() != p || !c.getName().equals(name)) continue;
            forge.card.mana.ManaCost cost = c.getManaCost();
            if (cost == null || cost.countX() == 0) continue;
            // checkPlayable = true: only sources that can make mana now. With false, lands already tapped (often the
            // very lands that filled the pool) counted again, so X was offered far above what could be paid: X=300
            // offered with 274 mana floating, and then the payment could never finish.
            int available = forge.ai.ComputerUtilMana.getAvailableManaEstimate(p, true);
            return Math.max(0, (available - cost.getCMC()) / cost.countX());
        }
        return -1;
    }

    private Integer askInteger(String message, int min, int max) {
        if (max <= min) return min; // Forge does the same: nothing to choose
        JsonObject r = new JsonObject();
        r.addProperty("kind", "number");
        r.addProperty("title", message);
        r.addProperty("stepper", true);
        r.addProperty("min", min);
        r.addProperty("max", max == Integer.MAX_VALUE ? -1 : max); // -1 = no upper bound
        int affordable = affordableX(message);
        if (affordable >= min) r.addProperty("affordable", Math.min(affordable, max)); // Arena caps X at what you can pay
        r.addProperty("initial", String.valueOf(min));
        JsonObject reply = ask(r);
        if (reply == null || !reply.has("value") || reply.get("value").isJsonNull()) return null;
        try {
            int v = Integer.parseInt(reply.get("value").getAsString().trim());
            return Math.max(min, Math.min(max, v));
        } catch (NumberFormatException e) {
            return null;
        }
    }

    @Override
    public String showInputDialog(String message, String title, FSkinProp icon, String initialInput, List<String> inputOptions, boolean isNumeric) {
        if (inputOptions != null && !inputOptions.isEmpty()) {
            int i = askOption("option", title, message, null, inputOptions, 0);
            return i < 0 ? null : inputOptions.get(i);
        }
        JsonObject r = new JsonObject();
        r.addProperty("kind", isNumeric ? "number" : "text");
        r.addProperty("title", title);
        r.addProperty("message", message);
        r.addProperty("initial", initialInput);
        JsonObject reply = ask(r);
        if (reply == null || !reply.has("value") || reply.get("value").isJsonNull()) return null;
        return reply.get("value").getAsString();
    }

    @Override
    public <T> List<T> getChoices(String message, int min, int max, List<T> choices, List<T> selected, FSerializableFunction<T, String> display) {
        List<Integer> picked = askChoose("choose", message, min, max, choices, display);
        if (picked == null) return min <= 0 ? new ArrayList<>() : new ArrayList<>(choices.subList(0, Math.min(min, choices.size())));
        List<T> result = new ArrayList<>();
        for (int i : picked) if (i >= 0 && i < choices.size()) result.add(choices.get(i));
        return result;
    }

    /**
     * Forge's reveal / look-at (e.g. "reveal until you reveal an Elf"). AbstractGuiGame turns it into a choose with
     * nothing to pick, which looked like a library browser; it is its own kind so the client shows a reveal. The
     * card being resolved (top of the stack) is sent as what the reveal is about. Blocks until seen, like Forge.
     */
    @Override
    public <T> void reveal(String message, List<T> items) {
        JsonObject r = new JsonObject();
        r.addProperty("kind", "reveal");
        r.addProperty("message", message);
        GameView gv = getGameView();
        StackItemView top = gv == null || gv.getStack() == null || gv.getStack().isEmpty() ? null : gv.getStack().iterator().next();
        CardView source = top == null ? null : top.getSourceCard();
        if (source != null && canSee(source)) {
            r.addProperty("title", source.getCurrentState().getName());
            r.addProperty("cardId", source.getId());
        } else {
            r.addProperty("title", message);
        }
        JsonArray opts = new JsonArray();
        for (int i = 0; i < items.size(); i++) {
            JsonObject o = describe(items.get(i), null);
            o.addProperty("index", i);
            opts.add(o);
        }
        r.add("options", opts);
        ask(r);
    }

    @Override
    public <T> OrderResult<T> order(String title, String top, int remainingObjectsMin, int remainingObjectsMax, List<T> sourceChoices,
                                    List<T> destChoices, CardView referenceCard, boolean sideboardingMode, boolean showRememberCheckbox) {
        // Forge pre-populates the destination (and empties the source) when
        // revisiting a saved trigger/replacement order. Preserve duplicate views.
        List<T> choices = new ArrayList<>();
        if (destChoices != null) choices.addAll(destChoices);
        if (sourceChoices != null) choices.addAll(sourceChoices);
        int count = choices.size();
        if (count < 2 && remainingObjectsMin == 0 && remainingObjectsMax == 0)
            return new OrderResult<>(choices, false);
        // Forge uses order for exert/enlist, allowing any number of cards to
        // remain in the source. The order dialog would append every unpicked card.
        boolean optional = !sideboardingMode && !showRememberCheckbox
                && (destChoices == null || destChoices.isEmpty())
                && remainingObjectsMin == 0 && remainingObjectsMax == count;
        JsonObject request = choiceRequest(optional ? "choose" : "order", title, optional ? 0 : count, count, choices, null);
        if (showRememberCheckbox) request.addProperty("canRemember", true);
        JsonObject reply = ask(request);
        List<Integer> order = indices(reply, "indices");
        if ((!optional && order.size() != count) || new HashSet<>(order).size() != order.size()
                || order.stream().anyMatch(i -> i < 0 || i >= count))
            return new OrderResult<>(optional ? new ArrayList<>() : choices, false);
        List<T> result = new ArrayList<>();
        for (int i : order) result.add(choices.get(i));
        boolean remember = showRememberCheckbox && reply != null && reply.has("remember")
                && reply.get("remember").isJsonPrimitive() && reply.getAsJsonPrimitive("remember").isBoolean()
                && reply.get("remember").getAsBoolean();
        return new OrderResult<>(result, remember);
    }

    @Override
    public GameEntityView chooseSingleEntityForEffect(String title, List<? extends GameEntityView> optionList, DelayedReveal delayedReveal, boolean isOptional) {
        if (optionList == null || optionList.isEmpty()) return null;
        List<Integer> picked = askChoose("chooseEntity", title, isOptional ? 0 : 1, 1, optionList, null);
        if (picked == null || picked.isEmpty()) return isOptional ? null : optionList.get(0);
        return optionList.get(picked.get(0));
    }

    @Override
    public List<GameEntityView> chooseEntitiesForEffect(String title, List<? extends GameEntityView> optionList, int min, int max, DelayedReveal delayedReveal) {
        List<GameEntityView> result = new ArrayList<>();
        if (optionList == null || optionList.isEmpty()) return result;
        List<Integer> picked = askChoose("chooseEntity", title, min, max, optionList, null);
        if (picked == null) { for (int i = 0; i < Math.min(min, optionList.size()); i++) result.add(optionList.get(i)); return result; }
        for (int i : picked) if (i >= 0 && i < optionList.size()) result.add(optionList.get(i));
        return result;
    }

    /**
     * Scry and similar: {@code cards} is the whole zone (e.g. the library), {@code manipulable} the cards the player
     * may move. Only the movable cards are sent ("arrange"); the reply puts each on top or bottom, in order.
     * The result is the whole zone: top cards, the untouched rest in its order, then bottom cards.
     */
    @Override
    public List<CardView> manipulateCardList(String title, Iterable<CardView> cards, Iterable<CardView> manipulable, boolean toTop, boolean toBottom, boolean toAnywhere) {
        List<CardView> all = new ArrayList<>();
        cards.forEach(all::add);
        List<CardView> movable = new ArrayList<>();
        manipulable.forEach(movable::add);

        JsonObject r = new JsonObject();
        r.addProperty("kind", "arrange");
        r.addProperty("title", title);
        r.addProperty("topOK", toTop || toAnywhere);
        r.addProperty("bottomOK", toBottom || toAnywhere);
        JsonArray opts = new JsonArray();
        for (int i = 0; i < movable.size(); i++) {
            JsonObject o = describe(movable.get(i), null);
            o.addProperty("index", i);
            opts.add(o);
        }
        r.add("options", opts);
        JsonObject reply = ask(r);

        List<Integer> top = indices(reply, "top"), bottom = indices(reply, "bottom");
        Set<Integer> placed = new HashSet<>(top);
        placed.addAll(bottom);
        boolean valid = top.size() + bottom.size() == movable.size() && placed.size() == movable.size()
                && placed.stream().allMatch(i -> i >= 0 && i < movable.size())
                && (toTop || toAnywhere || top.isEmpty()) && (toBottom || toAnywhere || bottom.isEmpty());
        if (!valid) return all; // no usable answer: leave everything where it is

        List<CardView> result = new ArrayList<>();
        for (int i : top) result.add(movable.get(i));
        for (CardView c : all) if (!movable.contains(c)) result.add(c);
        for (int i : bottom) result.add(movable.get(i));
        return result;
    }

    private static List<Integer> indices(JsonObject reply, String key) {
        List<Integer> out = new ArrayList<>();
        if (reply != null && reply.has(key) && reply.get(key).isJsonArray())
            for (JsonElement e : reply.getAsJsonArray(key)) out.add(e.getAsInt());
        return out;
    }

    @Override
    public SpellAbilityView getAbilityToPlay(CardView hostCard, List<SpellAbilityView> abilities, ITriggerEvent triggerEvent) {
        if (abilities == null || abilities.isEmpty()) return null;
        if (abilities.size() == 1) return abilities.get(0); // only one thing this card can do: just do it (Arena-style)
        List<Integer> picked = askChoose("chooseAbility", "Choose an ability", 0, 1, abilities, null);
        if (picked == null || picked.isEmpty()) return null;
        return abilities.get(picked.get(0));
    }

    /**
     * Combat damage assignment (e.g. one attacker blocked by several creatures).
     * v2: ask the screen; if it replies with nothing usable, assign lethal damage in order (Forge's usual default).
     */
    @Override
    public Map<CardView, Integer> assignCombatDamage(CardView attacker, List<CardView> blockers, int damage, GameEntityView defender, boolean overrideOrder, boolean maySkip) {
        // Same rules as Forge desktop's VAssignCombatDamage: the defender can be assigned damage only with trample
        // (or a "divide as you choose" override); blockers in order unless overridden; deathtouch makes 1 lethal.
        boolean deathtouch = attacker.getCurrentState().hasDeathtouch();
        boolean defenderAllowed = defender != null && (attacker.getCurrentState().hasTrample() || overrideOrder);
        List<Integer> lethal = new ArrayList<>();
        for (CardView b : blockers) lethal.add(deathtouch ? Math.min(1, Math.max(0, b.getLethalDamage())) : Math.max(0, b.getLethalDamage()));

        JsonObject r = new JsonObject();
        r.addProperty("kind", "assignCombatDamage");
        r.addProperty("attackerId", attacker.getId());
        r.addProperty("damage", damage);
        r.addProperty("ordered", !overrideOrder);
        r.addProperty("defenderId", defenderAllowed ? defender.getId() : -1);
        r.addProperty("defenderIsPlayer", defender instanceof PlayerView);
        JsonArray targets = new JsonArray();
        for (int i = 0; i < blockers.size(); i++) {
            JsonObject t = new JsonObject();
            t.addProperty("cardId", blockers.get(i).getId());
            t.addProperty("lethal", lethal.get(i));
            targets.add(t);
        }
        r.add("targets", targets);
        r.add("blockerIds", ids(blockers));
        JsonObject reply = ask(r);

        if (reply != null && reply.has("assignments") && reply.get("assignments").isJsonObject()) {
            JsonObject a = reply.getAsJsonObject("assignments");
            int[] amounts = new int[blockers.size()];
            int toDefender = 0, total = 0;
            boolean known = true;
            for (Map.Entry<String, JsonElement> e : a.entrySet()) {
                int id = Integer.parseInt(e.getKey()), amount = e.getValue().getAsInt();
                if (amount < 0) known = false;
                total += amount;
                if (id == -1) { toDefender = amount; continue; } // -1 = the defending player/planeswalker
                int index = -1;
                for (int i = 0; i < blockers.size(); i++) if (blockers.get(i).getId() == id) index = i;
                if (index < 0) known = false; else amounts[index] = amount;
            }
            boolean valid = known && total == damage && (toDefender == 0 || defenderAllowed);
            for (int i = 0; valid && i < blockers.size(); i++) {
                boolean earlierLethal = true;
                for (int j = 0; j < i; j++) earlierLethal &= amounts[j] >= lethal.get(j);
                if (!overrideOrder && amounts[i] > 0 && !earlierLethal) valid = false;
            }
            if (valid && toDefender > 0)
                for (int i = 0; i < blockers.size(); i++) valid &= amounts[i] >= lethal.get(i);
            if (valid) {
                Map<CardView, Integer> result = new LinkedHashMap<>();
                for (int i = 0; i < blockers.size(); i++) if (amounts[i] > 0) result.put(blockers.get(i), amounts[i]);
                if (toDefender > 0) result.put(null, toDefender);
                return result;
            }
        }

        // Default: lethal damage to each blocker in order, the rest to the defender (if allowed) or the last blocker.
        Map<CardView, Integer> result = new LinkedHashMap<>();
        int left = damage;
        for (int i = 0; i < blockers.size() && left > 0; i++) {
            int give = Math.min(left, Math.max(lethal.get(i), 1));
            result.put(blockers.get(i), give);
            left -= give;
        }
        if (left > 0) {
            if (defenderAllowed) result.put(null, left);
            else if (!blockers.isEmpty()) result.merge(blockers.get(blockers.size() - 1), left, Integer::sum);
        }
        return result;
    }

    /** Dividing an amount (e.g. "deal 5 damage divided as you choose"). Default: spread evenly. */
    @Override
    public Map<Object, Integer> assignGenericAmount(CardView effectSource, Map<Object, Integer> target, int amount, boolean atLeastOne, String amountLabel) {
        Map<Object, Integer> result = new LinkedHashMap<>();
        List<Object> keys = new ArrayList<>(target.keySet());
        if (keys.isEmpty()) return result;
        JsonObject r = new JsonObject();
        r.addProperty("kind", "assignAmount");
        r.addProperty("amount", amount);
        r.addProperty("label", amountLabel);
        JsonArray opts = new JsonArray();
        for (Object k : keys) opts.add(describe(k, null));
        r.add("options", opts);
        JsonObject reply = ask(r);
        if (reply != null && reply.has("amounts") && reply.get("amounts").isJsonArray()
                && reply.getAsJsonArray("amounts").size() == keys.size()) {
            int total = 0;
            for (int i = 0; i < keys.size(); i++) {
                int a = reply.getAsJsonArray("amounts").get(i).getAsInt();
                total += a;
                result.put(keys.get(i), a);
            }
            if (total == amount) return result;
            result.clear();
        }
        for (int i = 0; i < amount; i++) result.merge(keys.get(i % keys.size()), 1, Integer::sum);
        return result;
    }

    /** Sideboarding between games of a match: not supported yet, keep the deck as it is. */
    @Override public List<PaperCard> sideboard(CardPool sideboard, CardPool main, String message) { return null; }

    // =====================================================================
    //  Auto-pass (which phases stop for this player)
    // =====================================================================

    @Override
    public boolean isUiSetToSkipPhase(PlayerView playerTurn, PhaseType phase) {
        boolean myTurn = playerTurn != null && myPlayerIds.contains(playerTurn.getId());
        if ((myTurn ? stopsOnMyTurn : stopsOnOthersTurns).contains(phase)) return false;
        // Smart stops (Arena): Forge skips every step that isn't a set stop, whatever you could do there, and few
        // stops are set by default. So in the two combat steps where answers happen - after attackers are declared,
        // after blockers are declared - stop whenever you're in the fight (attacking, or being attacked) and Forge's
        // own scan says you can act. No card is special-cased: flash creatures, tricks, removal, activated abilities
        // and free casts (Qasali Ambusher) all count. With nothing to do, the step still passes.
        boolean combatStep = phase == PhaseType.COMBAT_DECLARE_ATTACKERS || phase == PhaseType.COMBAT_DECLARE_BLOCKERS;
        return !(combatStep && inCombat() && canAct());
    }

    /** One of my players attacks, or is attacked (they or a permanent they control). */
    private boolean inCombat() {
        GameView gv = getGameView();
        if (gv == null || gv.getCombat() == null) return false;
        for (CardView attacker : gv.getCombat().getAttackers()) {
            PlayerView attacking = attacker.getController();
            if (attacking != null && myPlayerIds.contains(attacking.getId())) return true;
            GameEntityView defender = gv.getCombat().getDefender(attacker);
            if (defender instanceof PlayerView && myPlayerIds.contains(defender.getId())) return true;
            if (defender instanceof CardView) {
                PlayerView controller = ((CardView) defender).getController();
                if (controller != null && myPlayerIds.contains(controller.getId())) return true;
            }
        }
        return false;
    }

    /**
     * One of my players can act now: Forge's own scan of hand, battlefield and flashback (the one that lights cards
     * up as playable), refreshed right before Forge asks whether to skip this step.
     */
    private boolean canAct() {
        GameView gv = getGameView();
        if (gv == null || gv.getPlayers() == null) return false;
        for (PlayerView p : gv.getPlayers())
            if (myPlayerIds.contains(p.getId()) && p.hasAvailableActions()) return true;
        return false;
    }

    // =====================================================================
    //  Things we don't need (yet)
    // =====================================================================
    @Override public void setPanelSelection(CardView hostCard) {}
    @Override public void setCard(CardView card) {}
    @Override public void setPlayerAvatar(LobbyPlayer player, IHasIcon ihi) {}
    @Override public void applyYieldUpdate(YieldUpdate update) {}
    @Override public void applyMacroState(IMacroSystem.State state) {}
    // =====================================================================
    //  Pacing (Arena-style): time to read what others play before it resolves
    // =====================================================================

    private final Set<Integer> pacedStackIds = new HashSet<>();
    private final Set<Integer> pacedAttackers = new HashSet<>();
    private String lastPaceKey = "";
    private long lastPaceAt;
    private int burst;
    private volatile int readTimeMs = 1600;

    /**
     * Forge calls this on the game thread when this player passes priority automatically (nothing to do, or a
     * skipped phase), right before the game goes on. Pausing here holds the game while a new spell or ability from
     * another player sits on the stack, or new attackers are shown, so the player can read it. A quick succession
     * (triggers, combos) gets shorter pauses.
     */
    @Override
    public void awaitNextInput() {
        // Forge's own first: shortly after an input ends it greys the buttons and shows "Waiting for...",
        // so a finished decision (e.g. "Keep") doesn't stay on screen. The next input cancels it.
        super.awaitNextInput();
        GameView gv = getGameView();
        if (gv == null || readTimeMs <= 0) return;
        boolean pause = false;
        if (gv.getStack() != null)
            for (StackItemView item : gv.getStack()) {
                PlayerView by = item.getActivatingPlayer();
                if (pacedStackIds.add(item.getId()) && (by == null || !myPlayerIds.contains(by.getId()))) pause = true;
            }
        if (gv.getCombat() != null)
            for (CardView attacker : gv.getCombat().getAttackers())
                if (pacedAttackers.add(attacker.getId()) && attacker.getController() != null
                        && !myPlayerIds.contains(attacker.getController().getId())) pause = true;
        if (gv.getCombat() == null) pacedAttackers.clear(); // a creature can attack again next turn
        if (!pause) return;
        // Consecutive plays in the same turn and phase (a combo, a chain of triggers) speed up.
        long now = System.currentTimeMillis();
        String key = gv.getTurn() + ":" + gv.getPhase();
        burst = key.equals(lastPaceKey) && now - lastPaceAt < 4000 ? burst + 1 : 0;
        lastPaceKey = key;
        lastPaceAt = now;
        sendStateNow();
        long ms = Math.max(350, readTimeMs - 350L * burst);
        System.out.println("[pace] " + ms + " ms, turn " + gv.getTurn() + " " + gv.getPhase() + ", stack " + (gv.getStack() == null ? 0 : gv.getStack().size()));
        try {
            Thread.sleep(ms);
        } catch (InterruptedException e) {
            Thread.currentThread().interrupt();
        }
    }
    @Override public void updateAutoPassPrompt() {}

    // =====================================================================
    //  Actions from the player's screen
    // =====================================================================

    /** Actions that can finish what Forge was asking (its buttons may be over after them). */
    private static final java.util.Set<String> ANSWERS =
            java.util.Set.of("ok", "cancel", "selectCard", "selectPlayer", "selectStackItem", "alphaStrike", "useMana");
    private static final java.util.concurrent.ScheduledExecutorService IDLE_CHECK =
            java.util.concurrent.Executors.newSingleThreadScheduledExecutor(r -> { Thread t = new Thread(r, "idle-buttons"); t.setDaemon(true); return t; });

    /**
     * Forge clears finished buttons only for some inputs (InputBase.allowAwaitNextInput) and its idle lock input never
     * does, so after e.g. "Play" or "Keep" the client kept stale buttons while Forge auto-passed on. Shortly after an
     * answer: if Forge is not waiting on this player any more, the buttons and prompt are cleared. Checked when the
     * timer fires, so a question that arrived meanwhile is left alone.
     */
    private void clearWhenIdle(IGameController controller) {
        if (!(controller instanceof forge.player.PlayerControllerHuman human)) return;
        IDLE_CHECK.schedule(() -> {
            if (human.getInputQueue().getInput() != null) return;
            updateButtons(null, "", "", false, false, false);
            showPromptMessage(null, "");
        }, 300, java.util.concurrent.TimeUnit.MILLISECONDS);
    }

    private void onAction(JsonObject a) {
        String action = a.get("action").getAsString();
        IGameController controller = getGameController();
        if (controller == null && !action.equals("setPhaseStops")) {
            System.out.println("Action before the game started, ignored");
            return;
        }
        if (ANSWERS.contains(action)) clearWhenIdle(controller);
        switch (action) {
            case "ok" -> controller.selectButtonOk();          // OK / pass priority / keep hand / confirm attackers
            case "cancel" -> controller.selectButtonCancel();  // Cancel / mulligan / no blocks
            case "selectCard" -> {
                CardView card = findCard(a.get("cardId").getAsInt());
                if (card == null) { simple("error", "No card with id " + a.get("cardId"), "Bad action"); return; }
                String reason = activationBlocks.get(card.getId());
                if (reason != null && controller instanceof forge.player.PlayerControllerHuman h
                        && h.getInputQueue().getInput() instanceof InputPassPriority)
                    message(reason, "Activation prevented");
                controller.selectCard(card, null, null);
            }
            case "selectPlayer" -> {
                PlayerView p = findPlayer(a.get("playerId").getAsInt());
                if (p != null) controller.selectPlayer(p, null);
            }
            case "selectStackItem" -> {
                GameView gv = getGameView();
                for (StackItemView s : gv.getStack()) if (s.getId() == a.get("stackId").getAsInt()) controller.selectStackItem(s);
            }
            case "useMana" -> {
                String symbol = a.get("color").getAsString();
                if (!symbol.matches("[WUBRGC]")) return;
                // Colorless is 0 for a card's color, but bit 5 in the mana pool.
                byte mana = forge.card.mana.ManaAtom.fromName(symbol);
                if (controller instanceof forge.player.PlayerControllerHuman h
                        && h.getInputQueue().getInput() instanceof forge.gamemodes.match.input.InputPayMana input) {
                    int before = h.getPlayer().getManaPool().getAmountOfColor(mana);
                    controller.useMana(mana);
                    if (h.getInputQueue().getInput() == input && h.getPlayer().getManaPool().getAmountOfColor(mana) == before)
                        simple("message", "Check the remaining symbols and the source's spending restrictions.", "Cannot spend {" + symbol + "} here");
                } else simple("message", "Choose a spell or ability first.", "No mana payment pending");
            }
            case "undo" -> controller.undoLastAction();
            case "alphaStrike" -> controller.alphaStrike();
            case "concede" -> controller.concede();
            case "reorderHand" -> {
                CardView card = findCard(a.get("cardId").getAsInt());
                if (card != null) {
                    controller.reorderHand(card, a.get("index").getAsInt());
                    sendStateNow(); // a reorder raises no game event, so nothing else would show it
                }
            }
            case "setAutoPass" -> {
                // Per-player override (setYieldPref alone only refreshes; Forge's dialog stores the global pref).
                String value = String.valueOf(a.get("enabled").getAsBoolean());
                controller.getYieldController().setPref(ForgePreferences.FPref.YIELD_AUTO_PASS_NO_ACTIONS, value);
                controller.setYieldPref(ForgePreferences.FPref.YIELD_AUTO_PASS_NO_ACTIONS, value);
            }
            case "passUntilEndOfTurn" -> {
                // Arena's Shift+Enter: pass even if opponents act. Forge's interrupts are switched off for this pass
                // only; sendStateNow restores them once the end-of-turn pass is over.
                if (a.has("ignoreInterrupts") && a.get("ignoreInterrupts").getAsBoolean()
                        && controller instanceof forge.player.PlayerControllerHuman h && savedInterrupts == null) {
                    YieldController yc = h.getYieldController();
                    var saved = new java.util.EnumMap<ForgePreferences.FPref, String>(ForgePreferences.FPref.class);
                    for (ForgePreferences.FPref p : INTERRUPTS) {
                        saved.put(p, yc.getStringPref(p));
                        yc.setPref(p, "false");
                    }
                    // Same as Forge's "End Turn" button without its undo step; the yield is active before the saved
                    // prefs are published, so a state sent in between can't restore them too early.
                    YieldController.endTurn(controller, findPlayer(myPlayerIds.iterator().next()));
                    savedInterrupts = saved;
                } else {
                    // Same as Forge's "End Turn" button without its undo step: yield until end of turn, then pass.
                    YieldController.endTurn(controller, findPlayer(myPlayerIds.iterator().next()));
                }
                controller.selectButtonOk();
            }
            case "passUntilStackEmpty" -> {
                // Forge's "yield until the stack resolves" (its STACK_YIELD suggestion), keeping the interrupts.
                if (controller instanceof forge.player.PlayerControllerHuman h) h.getYieldController().setAutoPassUntilStackEmpty(true, true);
                controller.selectButtonOk();
            }
            case "cancelYield" -> {
                // Same as Cancel on Forge's lock prompt: ends an end-of-turn / stack / marker yield.
                if (controller instanceof forge.player.PlayerControllerHuman h) h.getYieldController().clearActiveYieldAndDispatch();
                sendStateNow();
            }
            case "setYieldOptions" -> {
                // Forge's yield options (desktop: Game > Yield options): what stops a yield, and the auto-yield lists.
                if (controller instanceof forge.player.PlayerControllerHuman h) {
                    YieldController yc = h.getYieldController();
                    JsonObject on = a.has("interrupts") ? a.getAsJsonObject("interrupts") : new JsonObject();
                    for (var e : java.util.Map.of(
                            "attackers", ForgePreferences.FPref.YIELD_INTERRUPT_ON_ATTACKERS,
                            "opponentSpell", ForgePreferences.FPref.YIELD_INTERRUPT_ON_OPPONENT_SPELL,
                            "targeting", ForgePreferences.FPref.YIELD_INTERRUPT_ON_TARGETING,
                            "triggers", ForgePreferences.FPref.YIELD_INTERRUPT_ON_TRIGGERS,
                            "reveal", ForgePreferences.FPref.YIELD_INTERRUPT_ON_REVEAL,
                            "massRemoval", ForgePreferences.FPref.YIELD_INTERRUPT_ON_MASS_REMOVAL).entrySet())
                        if (on.has(e.getKey())) yc.setPref(e.getValue(), String.valueOf(on.get(e.getKey()).getAsBoolean()));
                    if (a.has("disableAutoYields")) {
                        boolean off = a.get("disableAutoYields").getAsBoolean();
                        yc.setDisableAutoYields(off);
                        yc.setDisableAutoTriggers(off);
                    }
                    if (a.has("clearAutoYields") && a.get("clearAutoYields").getAsBoolean()) yc.clearAutoYields();
                }
            }
            case "autoYield" -> {
                // Forge desktop's stack menu: always pass for this ability, and for an optional trigger of yours
                // always answer yes / no. "off" asks again.
                String mode = a.get("mode").getAsString();
                StackItemView si = null;
                if (getGameView() != null && getGameView().getStack() != null)
                    for (StackItemView it : getGameView().getStack()) if (it.getId() == a.get("stackId").getAsInt()) si = it;
                if (si != null && si.isAbility() && !si.getKey().isEmpty()) {
                    boolean scope = controller.getYieldController().isAbilityScope();
                    String key = si.getKey();
                    boolean optional = si.isOptionalTrigger();
                    switch (mode) {
                        case "yes" -> { if (optional) controller.setTriggerDecision(key, forge.player.AutoYieldStore.TriggerDecision.ACCEPT, scope); controller.setShouldAutoYield(key, true, scope); }
                        case "no" -> { if (optional) controller.setTriggerDecision(key, forge.player.AutoYieldStore.TriggerDecision.DECLINE, scope); controller.setShouldAutoYield(key, true, scope); }
                        case "off" -> { controller.setShouldAutoYield(key, false, scope); if (optional) controller.setTriggerDecision(key, forge.player.AutoYieldStore.TriggerDecision.ASK, scope); }
                        default -> controller.setShouldAutoYield(key, true, scope);
                    }
                }
            }
            case "emote" -> {
                String emote = a.has("emote") ? a.get("emote").getAsString() : "";
                if (!EMOTES.contains(emote) || myPlayerIds.isEmpty()) return;
                JsonObject m = new JsonObject();
                m.addProperty("type", "emote");
                m.addProperty("playerId", myPlayerIds.iterator().next());
                m.addProperty("emote", emote);
                for (JsonGuiGame screen : SCREENS) screen.client.send(m);
            }
            case "setPassAfterCast" -> passAfterCast = a.get("enabled").getAsBoolean();
            case "setPacing" -> readTimeMs = Math.max(0, a.get("readTimeMs").getAsInt()); // 0 = no pauses
            case "setPhaseStops" -> {
                stopsOnMyTurn = phases(a.getAsJsonArray("myTurn"));
                stopsOnOthersTurns = phases(a.getAsJsonArray("othersTurns"));
            }
            case "dev" -> {
                // Test table only (DevTools.enabled). Runs on its own thread like every action; Forge applies it.
                String r = DevTools.handle(controller instanceof forge.player.PlayerControllerHuman h ? h.getGame() : null, a);
                if (r != null && r.startsWith("@")) client.send(com.google.gson.JsonParser.parseString(r.substring(1)).getAsJsonObject());
                else if (r != null) simple("error", r, "Developer tools");
                sendStateNow();
            }
            default -> simple("error", "Unknown action: " + action, "Bad action");
        }
    }

    private static Set<PhaseType> phases(JsonArray arr) {
        Set<PhaseType> s = EnumSet.noneOf(PhaseType.class);
        if (arr != null) for (JsonElement e : arr) s.add(PhaseType.valueOf(e.getAsString()));
        return s;
    }

    private CardView findCard(int id) {
        GameView gv = getGameView();
        if (gv == null) return null;
        for (PlayerView p : gv.getPlayers()) {
            for (Iterable<CardView> zone : List.of(nz(p.getHand()), nz(p.getBattlefield()), nz(p.getGraveyard()),
                    nz(p.getExile()), nz(p.getCommand()), nz(p.getLibrary()), nz(p.getFlashback()))) {
                for (CardView c : zone) if (c.getId() == id) return c;
            }
        }
        for (StackItemView s : gv.getStack()) if (s.getSourceCard() != null && s.getSourceCard().getId() == id) return s.getSourceCard();
        return null;
    }

    private static <T> Iterable<T> nz(Iterable<T> it) { return it == null ? List.of() : it; }

    private PlayerView findPlayer(int id) {
        GameView gv = getGameView();
        if (gv == null) return null;
        for (PlayerView p : gv.getPlayers()) if (p.getId() == id) return p;
        return null;
    }

    // =====================================================================
    //  Helpers
    // =====================================================================

    /**
     * Forge's yes/no "may" questions (InputConfirm) keep the ability that asks, but often pass the screen no card: the
     * card of that ability, so the client shows the question's real source instead of guessing one. Null if none.
     */
    private CardView confirmSource() {
        if (!(getGameController() instanceof forge.player.PlayerControllerHuman h)
                || !(h.getInputQueue().getInput() instanceof forge.gamemodes.match.input.InputConfirm input)) return null;
        try {
            java.lang.reflect.Field field = forge.gamemodes.match.input.InputConfirm.class.getDeclaredField("sa");
            field.setAccessible(true);
            Object sa = field.get(input);
            return sa instanceof forge.game.spellability.SpellAbility ability && ability.getHostCard() != null
                    ? CardView.get(ability.getHostCard()) : null;
        } catch (ReflectiveOperationException | RuntimeException e) {
            return null; // no source rather than a wrong one
        }
    }

    private JsonObject ask(JsonObject request) {
        sendStateNow();
        return client.request(request);
    }

    /** Asks the player to pick one of several text options. Returns the index (or the default if no answer). */
    private int askOption(String kind, String title, String message, CardView card, List<String> options, int defaultOption) {
        JsonObject r = new JsonObject();
        r.addProperty("kind", kind);
        r.addProperty("title", title);
        r.addProperty("message", message);
        if (card != null) r.addProperty("cardId", card.getId());
        JsonArray opts = new JsonArray();
        for (int i = 0; i < options.size(); i++) {
            JsonObject o = new JsonObject();
            o.addProperty("index", i);
            o.addProperty("label", options.get(i));
            opts.add(o);
        }
        r.add("options", opts);
        r.addProperty("default", defaultOption);
        JsonObject reply = ask(r);
        if (reply == null || !reply.has("index")) return defaultOption;
        int i = reply.get("index").getAsInt();
        return (i >= 0 && i < options.size()) ? i : defaultOption;
    }

    /** Asks the player to pick between min and max items (or to order them). Returns chosen indices, or null. */
    private <T> List<Integer> askChoose(String kind, String title, int min, int max, List<T> choices, FSerializableFunction<T, String> display) {
        JsonObject reply = ask(choiceRequest(kind, title, min, max, choices, display));
        if (reply == null || !reply.has("indices")) return null;
        List<Integer> result = indices(reply, "indices");
        if (result.size() < Math.max(min, 0) || (max >= 0 && result.size() > max)) return null;
        return result;
    }

    private <T> JsonObject choiceRequest(String kind, String title, int min, int max, List<T> choices, FSerializableFunction<T, String> display) {
        JsonObject r = new JsonObject();
        r.addProperty("kind", kind);
        r.addProperty("title", title);
        r.addProperty("min", min);
        r.addProperty("max", max);
        JsonArray opts = new JsonArray();
        for (int i = 0; i < choices.size(); i++) {
            JsonObject o = describe(choices.get(i), display);
            o.addProperty("index", i);
            opts.add(o);
        }
        r.add("options", opts);
        return r;
    }

    /** Turns any choice Forge offers (a card, a player, an ability, plain text...) into JSON. */
    @SuppressWarnings({"unchecked", "rawtypes"})
    private JsonObject describe(Object o, FSerializableFunction display) {
        JsonObject j = new JsonObject();
        boolean hidden = o instanceof CardView card && !canSee(card);
        if (o instanceof CardView c) {
            j.addProperty("kind", "card");
            j.addProperty("cardId", c.getId());
            j.addProperty("label", hidden ? "Hidden card" : c.isFaceDown() ? "Face-down card" : c.getCurrentState().getName());
        } else if (o instanceof PlayerView p) {
            j.addProperty("kind", "player");
            j.addProperty("playerId", p.getId());
            j.addProperty("label", p.getName());
        } else if (o instanceof SpellAbilityView sa) {
            j.addProperty("kind", "ability");
            j.addProperty("label", sa.toString());
            if (sa.getHostCard() != null) j.addProperty("cardId", sa.getHostCard().getId());
        } else if (o instanceof StackItemView s) {
            j.addProperty("kind", "stackItem");
            j.addProperty("stackId", s.getId());
            j.addProperty("label", s.getText());
        } else {
            j.addProperty("kind", "text");
            j.addProperty("label", String.valueOf(o));
        }
        if (display != null && !hidden) {
            try { j.addProperty("label", String.valueOf(display.apply(o))); } catch (Exception ignored) {}
        }
        return j;
    }

    /** Forge's own visibility rule, as in the state snapshots: may one of this screen's players see the card? */
    private boolean canSee(CardView c) {
        GameView gv = getGameView();
        if (gv == null) return false;
        List<PlayerView> viewers = new ArrayList<>();
        for (PlayerView p : gv.getPlayers()) if (myPlayerIds.contains(p.getId())) viewers.add(p);
        return c.canBeShownToAny(viewers);
    }

    private static JsonArray ids(Iterable<? extends TrackableObject> objects) {
        JsonArray arr = new JsonArray();
        if (objects != null) for (TrackableObject t : objects) if (t != null) arr.add(t.getId());
        return arr;
    }

    private void simple(String type, String message) { simple(type, message, null); }

    private void simple(String type, String message, String title) {
        JsonObject m = new JsonObject();
        m.addProperty("type", type);
        if (message != null) m.addProperty("message", message);
        if (title != null) m.addProperty("title", title);
        client.send(m);
    }
}
