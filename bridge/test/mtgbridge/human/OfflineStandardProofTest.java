package mtgbridge.human;

import com.google.common.collect.HashMultiset;
import com.google.common.eventbus.Subscribe;
import forge.ai.LobbyPlayerAi;
import forge.deck.Deck;
import forge.deck.DeckSection;
import forge.game.Game;
import forge.game.GameType;
import forge.game.Match;
import forge.game.card.Card;
import forge.game.event.GameEventLandPlayed;
import forge.game.event.GameEventSpellAbilityCast;
import forge.game.event.GameEventSpellResolved;
import forge.game.phase.PhaseType;
import forge.game.player.Player;
import forge.game.zone.ZoneType;
import forge.gamemodes.match.input.Input;
import forge.gamemodes.match.input.InputConfirm;
import forge.gamemodes.match.input.InputConfirmMulligan;
import forge.gamemodes.match.input.InputLondonMulligan;
import forge.gamemodes.match.input.InputPassPriority;
import forge.gamemodes.match.input.InputPayMana;
import forge.gui.GuiBase;
import forge.gui.interfaces.IGuiGame;
import forge.localinstance.properties.ForgePreferences.FPref;
import forge.model.FModel;
import forge.player.LobbyPlayerHuman;
import forge.player.PlayerControllerHuman;
import forge.util.MyRandom;
import forge.util.ThreadUtil;
import mtgbridge.DeckText;

import java.lang.reflect.Proxy;
import java.nio.file.Files;
import java.nio.file.Path;
import java.util.ArrayList;
import java.util.Collections;
import java.util.IdentityHashMap;
import java.util.List;
import java.util.Random;
import java.util.Set;
import java.util.concurrent.CountDownLatch;
import java.util.concurrent.TimeUnit;
import java.util.concurrent.atomic.AtomicReference;

/**
 * Invoke with copied Forge assets inside a scratch directory, not a real Forge profile.
 * Arguments: <scratch>/forge-gui <scratch>; CWD, user.home, java.io.tmpdir and Windows AppData must be in scratch.
 * No socket, server, desktop UI, or production game-setting path is involved.
 */
public final class OfflineStandardProofTest {
    private static final String MAIN = "Deck\n44 Mountain\n4 Clockwork Percussionist (DSK) 130\n"
            + "4 Fanatical Firebrand (FDN) 195\n4 Goblin Tomb Raider\n4 Burst Lightning (FDN) 192\n";
    private static final Set<String> CREATURES = Set.of("Clockwork Percussionist", "Fanatical Firebrand", "Goblin Tomb Raider");

    public static void main(String[] args) {
        try {
            run(Path.of(args[0]).toRealPath(), Path.of(args[1]).toRealPath());
        } catch (Throwable e) {
            e.printStackTrace();
            System.exit(1);
        }
        System.exit(0);
    }

    private static void run(Path assets, Path scratch) throws Exception {
        require(assets.startsWith(scratch) && Files.isDirectory(assets.resolve("res")) &&
                !Files.exists(assets.resolve("forge.profile.properties")), "Use isolated assets without a Forge profile override.");
        require(Path.of("").toRealPath().startsWith(scratch), "Working directory must be inside scratch.");
        for (String key : List.of("user.home", "java.io.tmpdir"))
            require(Path.of(System.getProperty(key)).toRealPath().startsWith(scratch), key + " must be isolated.");
        if (System.getProperty("os.name").startsWith("Windows")) {
            for (String key : List.of("APPDATA", "LOCALAPPDATA"))
                require(Path.of(System.getenv(key)).toRealPath().startsWith(scratch), key + " must be isolated.");
        }
        require(Files.isRegularFile(assets.resolve("res/formats/Sanctioned/Standard.txt")), "Pinned Standard catalog missing.");
        GuiBase.setInterface(new HeadlessGuiBase(assets.toString().replace('\\', '/')));
        FModel.initialize(null, prefs -> {
            prefs.setPref(FPref.PLAYER_NAME, "Offline Standard Proof");
            prefs.setPref(FPref.MULLIGAN_RULE, "London");
            prefs.setPref(FPref.FILTERED_HANDS, false);
            prefs.setPref(FPref.LOAD_CARD_SCRIPTS_LAZILY, true);
            return null;
        });

        Path files = Files.createTempDirectory(scratch, "offline-standard-");
        var catalog = FModel.getFormats().getFormat("Standard");
        var first = read(files, "Scripted human", MAIN + "\nSideboard\n1 Giant Growth\n", false);
        var second = read(files, "AI opponent", MAIN, false);
        require(first.has(DeckSection.Sideboard) && first.get(DeckSection.Sideboard).countAll() == 1,
                "Sideboard must survive parsing.");
        var bad = read(files, "Nonstandard", "Deck\n59 Mountain\n1 Sol Ring (C21) 263\n", false);
        rejects(() -> GameSetup.prepareOfflineStandard(catalog, first, bad), "Sol Ring");
        rejects(() -> GameSetup.prepareOfflineStandard(null, first, second), "catalog");

        Path server = Files.writeString(files.resolve("unsupported.json"),
                "{\"mode\":\"Standard\",\"seats\":[{},{}]}");
        rejects(() -> GameSetup.fromJson(server.toFile()), "not supported by the match server");
        var commander = read(files, "Commander control", "Commander\n1 Omnath, Locus of Mana\nDeck\n99 Forest\n", true);
        GameSetup old = GameSetup.fromArgs(List.of("one", "two"), 1);
        var oldSeat = old.register(old.seats.get(0), commander);
        require(old.rules().getGameType() == GameType.Commander && old.rules().hasCommander()
                && oldSeat.getStartingLife() == 40 && oldSeat.getCommanders().size() == 1, "Commander setup changed.");

        var setup = GameSetup.prepareOfflineStandard(catalog, first, second);
        var rules = setup.rules();
        require(rules.getGameType() == GameType.Constructed && rules.getGamesPerMatch() == 1 && !rules.hasCommander(),
                "Wrong Standard match rules.");
        Deck registered = setup.players().get(0).getDeck();
        Deck registeredAi = setup.players().get(1).getDeck();
        require(HashMultiset.create(registered.getMain().toFlatList()).equals(HashMultiset.create(first.getMain().toFlatList()))
                && registered.has(DeckSection.Sideboard)
                && HashMultiset.create(registered.get(DeckSection.Sideboard).toFlatList())
                .equals(HashMultiset.create(first.get(DeckSection.Sideboard).toFlatList())), "Forge registration changed the parsed list.");
        require(HashMultiset.create(registeredAi.getMain().toFlatList()).equals(HashMultiset.create(second.getMain().toFlatList())),
                "Forge registration changed the opponent list.");
        setup.players().get(0).setPlayer(new LobbyPlayerHuman("Scripted human"));
        setup.players().get(1).setPlayer(new LobbyPlayerAi("AI opponent", null));
        Match match = new Match(rules, setup.players(), "Offline Standard proof");
        Game game = match.createGame();
        Player human = game.getRegisteredPlayers().get(0);
        require(human.getRegisteredPlayer().getDeck() == registered
                && game.getRegisteredPlayers().get(1).getRegisteredPlayer().getDeck() == registeredAi,
                "Match did not receive both checked registered decks.");
        var controller = (PlayerControllerHuman) human.getController();
        var script = new Script(game, human, controller);
        controller.setGui(gui(game, human, controller, script));
        game.getView().updateObjLookup();
        game.subscribeToEvents(script);
        var failure = new AtomicReference<Throwable>();
        var finished = new CountDownLatch(1);
        ThreadUtil.invokeInGameThread(() -> {
            MyRandom.setRandom(new Random(6_031L));
            try {
                match.startGame(game, script::checkOpening);
            } catch (Throwable e) {
                failure.set(e);
            } finally {
                finished.countDown();
            }
        });

        long end = System.nanoTime() + TimeUnit.SECONDS.toNanos(35);
        while (finished.getCount() > 0 && System.nanoTime() < end) {
            GuiBase.getInterface().invokeInEdtAndWait(script::act);
            finished.await(15, TimeUnit.MILLISECONDS);
        }
        if (failure.get() != null) throw new AssertionError("Forge game failed", failure.get());
        require(finished.getCount() == 0, "Headless duel timed out: " + script.status());
        require(script.checkedOpening && script.land && script.cast && script.resolved && script.conceded, script.status());
        require(match.isMatchOver() && match.getOutcomes().size() == 1 && !game.getOutcome().isDraw()
                && "AI opponent".equals(game.getOutcome().getWinningLobbyPlayer().getName()), "Unexpected Forge game outcome.");
        System.out.println("PASS isolated Standard, two seats at 20, no commanders, one game");
        System.out.println("PASS pinned catalog rejects a rotated deck; Standard JSON disabled; Commander still 40 with a commander");
        System.out.println("PASS native human seven-card opener, one London mulligan to six, Mountain, creature cast and resolve, human concession");
    }

    private static IGuiGame gui(Game game, Player human, PlayerControllerHuman controller, Script script) {
        return (IGuiGame) Proxy.newProxyInstance(IGuiGame.class.getClassLoader(), new Class<?>[] { IGuiGame.class },
                (proxy, method, args) -> switch (method.getName()) {
                    case "showPromptMessage" -> { script.presented = controller.getInputQueue().getInput(); yield null; }
                    case "awaitInput" -> { ((CountDownLatch) args[0]).await(); yield null; }
                    case "getGameView" -> game.getView();
                    case "getCurrentPlayer" -> human.getView();
                    case "getGameController" -> controller;
                    case "getAbilityToPlay" -> ((List<?>) args[1]).get(0);
                    case "hasLocalPlayers", "isLocalPlayer" -> true;
                    case "isGuiPlayerTurn" -> game.getPhaseHandler().isPlayerTurn(human);
                    case "hashCode" -> System.identityHashCode(proxy);
                    case "equals" -> proxy == args[0];
                    case "toString" -> "Offline proof display";
                    default -> method.getReturnType() == boolean.class ? false : null;
                });
    }

    public static final class Script {
        final Game game;
        final Player human;
        final PlayerControllerHuman controller;
        final Set<Input> acted = Collections.newSetFromMap(new IdentityHashMap<>());
        boolean mulliganed, conceded;
        volatile Input presented;
        volatile boolean checkedOpening, land, cast, resolved;
        volatile int selectedId = -1;

        Script(Game game, Player human, PlayerControllerHuman controller) {
            this.game = game;
            this.human = human;
            this.controller = controller;
        }

        void checkOpening() {
            for (Player p : game.getRegisteredPlayers()) {
                require(p.getLife() == 20 && p.getCardsIn(ZoneType.Command).isEmpty(),
                        "Bad starting seat state for " + p.getName());
                require(p.getCardsIn(ZoneType.Hand).size() + p.getCardsIn(ZoneType.Library).size() == 60,
                        "Main deck size changed or sideboard cards entered the game.");
            }
            require(mulliganed && human.getCardsIn(ZoneType.Hand).size() == 6,
                    "Standard must not inherit the Commander free mulligan.");
            checkedOpening = true;
        }


        @Subscribe public void played(GameEventLandPlayed event) {
            if (event.player().getId() == human.getView().getId()) land = true;
        }

        @Subscribe public void cast(GameEventSpellAbilityCast event) {
            if (event.sa().getHostCard().getId() == selectedId) cast = true;
        }

        @Subscribe public void resolved(GameEventSpellResolved event) {
            if (!event.hasFizzled() && event.spell().getHostCard().getId() == selectedId) resolved = true;
        }

        void act() {
            if (game.isGameOver()) return;
            Input input = controller.getInputQueue().getInput();
            if (input == null || input != presented || !acted.add(input)) return;
            if (input instanceof InputConfirmMulligan) {
                if (mulliganed) controller.selectButtonOk();
                else {
                    require(human.getCardsIn(ZoneType.Hand).size() == 7, "Expected seven cards before the first mulligan, found " + human.getCardsIn(ZoneType.Hand).size()
                        + " with " + human.getCardsIn(ZoneType.Library).size() + " in library, setting " + human.getRegisteredPlayer().getStartingHand() + " player " + human.getStartingHandSize() + " actual " + human.getZone(ZoneType.Hand).size());
                    mulliganed = true;
                    controller.selectButtonCancel();
                }
            } else if (input instanceof InputLondonMulligan) {
                controller.selectButtonCancel(); // Forge's native Auto action bottoms the required card
            } else if (input instanceof InputPassPriority) {
                if (resolved) {
                    conceded = true;
                    controller.concede();
                    return;
                }
                var phase = game.getPhaseHandler();
                if (phase.isPlayerTurn(human) && (phase.getPhase() == PhaseType.MAIN1 || phase.getPhase() == PhaseType.MAIN2)) {
                    Card next = !land ? inHand(true) : selectedId < 0 ? inHand(false) : null;
                    if (next != null) {
                        if (land) selectedId = next.getId();
                        require(controller.selectCard(next.getView(), null, null), "Forge rejected click on " + next.getName());
                        return;
                    }
                }
                controller.selectButtonOk();
            } else if (input instanceof InputPayMana || input instanceof InputConfirm) {
                controller.selectButtonOk();
            } else throw new AssertionError("Unexpected human prompt " + input.getClass().getName() + "; " + status());
        }

        Card inHand(boolean land) {
            for (Card card : human.getCardsIn(ZoneType.Hand))
                if (land ? card.getName().equals("Mountain") : CREATURES.contains(card.getName())) return card;
            return null;
        }

        String status() {
            return "opening=" + checkedOpening + ", land=" + land + ", cast=" + cast + ", resolution=" + resolved
                    + ", concession=" + conceded + ", input=" + controller.getInputQueue().printInputStack();
        }
    }

    private static Deck read(Path folder, String name, String text, boolean commander) throws Exception {
        Path file = Files.writeString(folder.resolve(name + ".txt"), text);
        var problems = new ArrayList<String>();
        Deck deck = DeckText.read(file.toFile(), problems, commander);
        require(deck != null && problems.isEmpty(), name + ": " + problems);
        return deck;
    }

    @FunctionalInterface private interface Step { void run() throws Exception; }

    private static void rejects(Step action, String message) throws Exception {
        try {
            action.run();
        } catch (IllegalArgumentException expected) {
            require(expected.getMessage().contains(message), expected.getMessage());
            return;
        }
        throw new AssertionError("Unexpected acceptance: " + message);
    }

    private static void require(boolean condition, String message) {
        if (!condition) throw new AssertionError(message);
    }
}
