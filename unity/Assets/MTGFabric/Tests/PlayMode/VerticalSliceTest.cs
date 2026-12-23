using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
using MTGFabric.App;
using MTGFabric.Game;
using MTGFabric.Protocol;
using MTGFabric.UI;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace MTGFabric.Tests
{
    /// <summary>
    /// End-to-end test of the first vertical slice, with the REAL Forge server (no fake data):
    ///   Unity starts Forge → Forge starts a game → Unity renders the real state →
    ///   the test clicks real UI objects (OK button, a land in the hand, then a spell) exactly like a mouse would →
    ///   Forge processes the actions → the updated board is rendered.
    /// Needs the bridge jar and vendor/forge (see docs/HANDOFF.md). Takes about 1–2 minutes.
    /// Screenshots go to the folder in the MTGFABRIC_SCREENSHOTS environment variable (if set).
    /// </summary>
    public class VerticalSliceTest
    {
        const float StartupTimeout = 120f;

        GameSession Session => FabricApp.Instance?.Session;

        /// <summary>A test that ends mid-game leaves a game to rejoin (and its engine running): give it up.</summary>
        [TearDown]
        public void ForgetLeftGame()
        {
            FabricApp.Instance?.ShowMenu();
            FabricApp.Instance?.ForgetLeftGame();
        }
        PlayerState Me => Session?.Me;

        [UnityTest, Timeout(360000)]
        public IEnumerator PlaysALandAndCastsASpellThroughTheUi()
        {
            // 1) Unity starts the Java server and a game.
            float t0 = Time.realtimeSinceStartup;
            yield return StartFreshGame("green-omnath", "eldrazi-kozilek");
            Debug.Log($"[slice] first state after {Time.realtimeSinceStartup - t0:F1}s");
            Assert.IsNotNull(GameObject.Find("Table"), "table UI exists");
            yield return Screenshot("01-first-state");

            // 2) Get through the coin toss / mulligan / any pre-game questions by pressing the real buttons,
            //    until it's our main phase with a playable land in hand. Then click the land.
            bool openingShot = false;
            int landId = -1;
            float deadline = Time.realtimeSinceStartup + 150;
            while (landId < 0 && Time.realtimeSinceStartup < deadline)
            {
                Assert.IsNull(Session.FatalError, "fatal: " + Session.FatalError);
                if (!openingShot && Session.Buttons.ok.enabled && Session.Buttons.ok.label == "Keep")
                {
                    openingShot = true;
                    yield return new WaitForSecondsRealtime(1f); // the hand fans in
                    yield return Screenshot("01b-opening-hand");
                }
                if (AnswerOpenDialog()) { yield return new WaitForSecondsRealtime(0.4f); continue; }

                var land = Me?.hand.FirstOrDefault(c => c.IsLand && Session.HighlightFor(c.id) == CardHighlight.Playable);
                if (land != null && Session.State.activePlayerId == Me.id && Session.State.phase.StartsWith("MAIN"))
                {
                    landId = land.id;
                    Debug.Log($"[slice] clicking land {land.name} ({land.id}) in hand");
                    yield return Screenshot("02-before-land");
                    yield return new WaitForSecondsRealtime(0.5f); // clicks just after a view closes are ignored (TableScreen.Tick)
                    ClickCardWidget(landId);
                    break;
                }
                Proceed();
                yield return new WaitForSecondsRealtime(0.4f);
            }
            Assert.GreaterOrEqual(landId, 0, "never got a playable land in our main phase");

            // 3) Forge must move the land to the battlefield, and the UI must render it there.
            yield return WaitUntil(() => Me.battlefield.Any(c => c.id == landId), 15, "Forge did not put the land onto the battlefield");
            yield return null;
            yield return WaitUntil(() => FindCardWidget("My Board", landId) != null, 5, "land not rendered on my battlefield");
            Debug.Log("[slice] land is on the battlefield (state + UI)");

            // 4) Cast a spell if one is playable this turn or a later one: click it, then pay with "Auto" (OK).
            int spellId = -1;
            deadline = Time.realtimeSinceStartup + 120;
            while (Time.realtimeSinceStartup < deadline && Session.GameOver == null)
            {
                Assert.IsNull(Session.FatalError, "fatal: " + Session.FatalError);
                if (AnswerOpenDialog()) { yield return new WaitForSecondsRealtime(0.4f); continue; }
                bool myMain = Session.State.activePlayerId == Me.id && Session.State.phase.StartsWith("MAIN") && Session.State.stack.Count == 0;
                if (spellId < 0 && myMain)
                {
                    var spell = Me.hand.FirstOrDefault(c => !c.IsLand && Session.HighlightFor(c.id) == CardHighlight.Playable);
                    var land2 = Me.hand.FirstOrDefault(c => c.IsLand && Session.HighlightFor(c.id) == CardHighlight.Playable);
                    if (land2 != null) { ClickCardWidget(land2.id); yield return new WaitForSecondsRealtime(0.6f); continue; }
                    if (spell != null)
                    {
                        spellId = spell.id;
                        Debug.Log($"[slice] casting {spell.name} ({spell.id})");
                        ClickCardWidget(spellId);
                        yield return new WaitForSecondsRealtime(0.8f);
                        yield return Screenshot("03-paying");
                        continue;
                    }
                }
                if (spellId >= 0 && Me.battlefield.Any(c => c.id == spellId)) break;
                if (spellId >= 0 && Me.graveyard.Any(c => c.id == spellId)) break; // an instant/sorcery resolved
                Proceed(); // targets, Auto-pay, or pass
                yield return new WaitForSecondsRealtime(0.4f);
            }
            Assert.GreaterOrEqual(spellId, 0, "never had a castable spell");
            Assert.IsTrue(Me.battlefield.Any(c => c.id == spellId) || Me.graveyard.Any(c => c.id == spellId),
                "the spell did not resolve");
            yield return null;
            Debug.Log("[slice] spell resolved");
            yield return Screenshot("04-after-spell");
        }

        /// <summary>
        /// Sakura-Tribe Elder: Forge asks the player to click a basic land in their library.
        /// The library cards must reach the client and be pickable from the card picker popup.
        /// </summary>
        [UnityTest, Timeout(420000)]
        public IEnumerator SearchesTheLibraryThroughTheCardPicker()
        {
            yield return StartFreshGame("test-library-search", "eldrazi-kozilek");

            int picked = -1;
            float deadline = Time.realtimeSinceStartup + 300;
            while (picked < 0 && Time.realtimeSinceStartup < deadline)
            {
                Assert.IsNull(Session.FatalError, "fatal: " + Session.FatalError);
                var picker = GameObject.Find("Card Picker");
                if (picker != null && picker.activeInHierarchy)
                {
                    Assert.IsTrue(Me.library.Any(c => Session.HighlightFor(c.id) == CardHighlight.Selectable),
                        "picker is open but no selectable library card was sent");
                    // Identical cards are piled: the pile's widget is the card a click picks.
                    var widget = picker.GetComponentsInChildren<CardWidget>().First(w => Me.library.Any(c => c.id == w.CardId)); // not the "about" card
                    picked = widget.CardId;
                    yield return Screenshot("05-library-search");
                    ClickCardWidget(picked);
                    break;
                }
                if (AnswerOpenDialog()) { yield return new WaitForSecondsRealtime(0.4f); continue; }

                bool myMain = Session.State.activePlayerId == Me.id && Session.State.phase.StartsWith("MAIN") && Session.State.stack.Count == 0;
                var playable = Me.hand.Concat(Me.battlefield).FirstOrDefault(c => Session.HighlightFor(c.id) == CardHighlight.Playable
                    && (c.IsLand || c.name == "Sakura-Tribe Elder"));
                if (myMain && playable != null) { ClickCardWidget(playable.id); yield return new WaitForSecondsRealtime(0.6f); continue; }
                Proceed();
                yield return new WaitForSecondsRealtime(0.4f);
            }
            Assert.GreaterOrEqual(picked, 0, "Forge never asked to search the library");

            // Forge may need OK to confirm the pick; then the land arrives tapped.
            yield return WaitUntil(() =>
            {
                if (Session.Buttons.ok.enabled && Session.PendingRequest == null && Me.library.Any(c => c.id == picked)) ClickButton("OK");
                return Me.battlefield.Any(c => c.id == picked);
            }, 20, "the chosen land did not enter the battlefield");
            // A snapshot can fall between Forge putting the land down and tapping it: the next one shows it tapped.
            yield return WaitUntil(() => Me.battlefield.First(c => c.id == picked).tapped, 5, "Sakura-Tribe Elder puts the land onto the battlefield tapped");
            yield return null;
            Assert.IsFalse(GameObject.Find("Card Picker")?.activeInHierarchy ?? false, "picker closes when Forge stops asking");
            Assert.IsEmpty(Me.library, "library cards are hidden again after the search");

            // The sacrificed Elder is in the graveyard: open it from the player bar, then close it.
            var elder = Me.graveyard.FirstOrDefault(c => c.name == "Sakura-Tribe Elder");
            Assert.IsNotNull(elder, "Sakura-Tribe Elder should be in the graveyard");
            GameObject.Find("Hand/Piles/Graveyard").GetComponentInChildren<CardWidget>().OnPointerClick(new UnityEngine.EventSystems.PointerEventData(null));
            yield return null;
            Assert.IsNotNull(FindCardWidget("Card Picker", elder.id), "graveyard popup shows the Elder");
            yield return Screenshot("08-graveyard");
            GameObject.Find("Button Close").GetComponent<Button>().onClick.Invoke();
            yield return null;
            Assert.IsFalse(GameObject.Find("Card Picker")?.activeInHierarchy ?? false, "graveyard popup closes");
        }

        /// <summary>
        /// Attack and block by clicking creatures, as Forge's click-based combat input expects.
        /// The declared combat must come back in state.combat and show on the cards.
        /// Blocking depends on the AI choosing to attack; if it never does, that part is inconclusive.
        /// </summary>
        [UnityTest, Timeout(480000)]
        public IEnumerator AttacksAndBlocksThroughTheUi()
        {
            // Start with two ready attackers and a must-attack opponent. Random hands
            // could lose before drawing a second creature, without testing combat at all.
            yield return LoadScenario("20-combat-cycle");

            bool attacked = false, blocked = false;
            float deadline = Time.realtimeSinceStartup + 360;
            while (!(attacked && blocked) && Time.realtimeSinceStartup < deadline && Session.GameOver == null)
            {
                Assert.IsNull(Session.FatalError, "fatal: " + Session.FatalError);
                if (AnswerOpenDialog()) { yield return new WaitForSecondsRealtime(0.4f); continue; }
                string prompt = Session.Prompt?.message ?? "";
                var sel = Session.Selection;

                // Attack with one creature only when another stays home to block.
                if (!attacked && prompt.StartsWith("Select creatures to attack"))
                {
                    var candidates = Me.battlefield.Where(c => sel.actionableCardIds.Contains(c.id) && !sel.chosenIds.Contains(c.id)).ToList();
                    var attacker = candidates.Count >= 2 ? candidates[0] : null;
                    if (attacker != null)
                    {
                        ClickCardWidget(attacker.id);
                        yield return WaitUntil(() => Session.CombatOf(attacker.id)?.attackerId == attacker.id, 10, "attack not declared in Forge");
                        yield return null;
                        Assert.IsTrue(HasCombatStrip(attacker.id), "attacker not marked on the table");
                        yield return Screenshot("06-attacking");
                        attacked = true;
                        ClickButton("OK");
                        yield return new WaitForSecondsRealtime(0.6f);
                        continue;
                    }
                }
                if (!blocked && prompt.StartsWith("Select creatures to block"))
                {
                    var blocker = Me.battlefield.FirstOrDefault(c => sel.actionableCardIds.Contains(c.id) && Session.CombatOf(c.id) == null);
                    if (blocker != null)
                    {
                        DragCardOnto(blocker.id, Session.State.combat.Select(a => a.attackerId).First(id => FindCardWidget("Table", id) != null)); // Arena-style drag to block
                        yield return WaitUntil(() => Session.CombatOf(blocker.id)?.blockerIds.Contains(blocker.id) == true, 10, "block not declared in Forge");
                        yield return null;
                        Assert.IsTrue(HasCombatStrip(blocker.id), "blocker not marked on the table");
                        yield return Screenshot("07-blocking");
                        blocked = true;
                        ClickButton("OK");
                        yield return new WaitForSecondsRealtime(0.6f);
                        continue;
                    }
                }

                bool myMain = Session.State.activePlayerId == Me.id && Session.State.phase.StartsWith("MAIN") && Session.State.stack.Count == 0;
                var fromHand = Me.hand.FirstOrDefault(c => Session.HighlightFor(c.id) == CardHighlight.Playable);
                if (myMain && fromHand != null) { ClickCardWidget(fromHand.id); yield return new WaitForSecondsRealtime(0.6f); continue; }
                Proceed();
                yield return new WaitForSecondsRealtime(0.4f);
            }
            Assert.IsTrue(attacked, "never got to declare an attack");
            if (!blocked) Assert.Inconclusive("the AI never attacked, so blocking was not exercised");
        }

        /// <summary>Drag a hand card to the right end: Forge reorders the hand. Full control: Forge stops in upkeep.</summary>
        [UnityTest, Timeout(300000)]
        public IEnumerator ReordersTheHandAndUsesFullControl()
        {
            yield return StartFreshGame("green-omnath", "eldrazi-kozilek");
            yield return WaitUntil(() => { Proceed(); return Me.hand.Count >= 3; }, 60, "no hand dealt");
            yield return null;

            int moved = Me.hand[0].id;
            var go = FindCardWidget("Table", moved);
            int lastId = Me.hand[Me.hand.Count - 1].id;
            var last = FindCardWidget("Table", lastId);
            Vector2 start = RectTransformUtility.WorldToScreenPoint(null, go.transform.position);
            Vector2 end = RectTransformUtility.WorldToScreenPoint(null, last.transform.position) + new Vector2(40, 0);
            var data = new PointerEventData(EventSystem.current) { button = PointerEventData.InputButton.Left, position = start };
            ExecuteEvents.Execute(go, data, ExecuteEvents.beginDragHandler);
            data.position = end;
            ExecuteEvents.Execute(go, data, ExecuteEvents.dragHandler);
            ExecuteEvents.Execute(go, data, ExecuteEvents.endDragHandler);
            // After the card that was last when dropped (a card drawn meanwhile may come after it).
            yield return WaitUntil(() => Me.hand.FindIndex(c => c.id == moved) > Me.hand.FindIndex(c => c.id == lastId), 10,
                "Forge did not move the card to the end of the hand");

            Session.SetFullControl(true);
            yield return WaitUntil(() =>
            {
                if (Session.State.phase == "UPKEEP" && Session.Prompt?.message?.StartsWith("Priority") == true) return true;
                Proceed();
                return false;
            }, 120, "full control never stopped in an upkeep");
            yield return Screenshot("10-full-control");
            Session.SetFullControl(false);

            // Pass to end of turn: Forge reports the yield in the state; cancelling it (if still running) clears it.
            bool sawYield = false;
            System.Action watch = () => sawYield |= Session.State?.yield == "turn";
            Session.Changed += watch;
            int turn = Session.State.turn;
            Session.PassUntilEndOfTurn();
            yield return WaitUntil(() => sawYield || Session.State.turn != turn, 30, "the end-of-turn yield did nothing");
            Session.Changed -= watch;
            Assert.IsTrue(sawYield, "the state never reported the end-of-turn yield");
            if (Session.State.yield != null)
            {
                Session.CancelYield();
                yield return WaitUntil(() => Session.State.yield == null, 10, "the yield was not cancelled");
            }

            // Emotes go through the server to every screen, including the sender's: a bubble by the portrait.
            Session.SendEmote("gg");
            yield return WaitUntil(() => GameObject.Find("Emote Bubble") != null, 10, "the emote never came back as a bubble");
            yield return Screenshot("12-emote");

            // The in-game pages: gear menu, Yield options, How to play.
            ClickButton("Settings");
            yield return new WaitForSecondsRealtime(0.4f);
            yield return Screenshot("13-gear-menu");
            ClickButton("Yield Options");
            yield return new WaitForSecondsRealtime(0.5f);
            Assert.IsNotNull(GameObject.Find("Yield Options"), "Yield options page opens");
            yield return Screenshot("14-yield-options");
            ClickButton("Button Done");
            yield return null;
            ClickButton("Help");
            yield return new WaitForSecondsRealtime(0.5f);
            yield return Screenshot("15-how-to-play");
            // Close it by clicking the page itself (the "?" button is the other object called Help).
            UnityEngine.Object.FindObjectsByType<Button>(FindObjectsSortMode.None)
                .First(b => b.name == "Help" && b.GetComponentInChildren<TMPro.TextMeshProUGUI>()?.text != "?").onClick.Invoke();
        }

        /// <summary>Changing the player portrait selects the commander Forge deals and survives returning to Play.</summary>
        [UnityTest, Timeout(300000)]
        public IEnumerator StartsAGameFromTheMenu()
        {
            yield return WaitUntil(() => FabricApp.Instance != null && FabricApp.Instance.IsReady, 10, "FabricApp did not start");
            void Click(string name)
            {
                var button = GameObject.Find(name)?.GetComponent<Button>();
                Assert.IsTrue(button != null && button.IsInteractable(), "Expected active button " + name);
                button.onClick.Invoke();
            }

            void AssertPortrait(string deck)
            {
                var labels = GameObject.Find("Seat You").GetComponentsInChildren<TMPro.TextMeshProUGUI>();
                Assert.IsTrue(labels.Any(t => t.text.Contains(MTGFabric.Cards.DeckLibrary.SpokenName(deck))), "Expected player portrait for " + deck);
                Assert.AreEqual(deck, Path.GetFileNameWithoutExtension(PlayerPrefs.GetString("MyDeck")));
            }

            string previous = PlayerPrefs.GetString("MyDeck", null);
            bool hadDevMode = PlayerPrefs.HasKey("devMode"), devMode = Preferences.DevMode;
            try
            {
                Preferences.DevMode = true; // expose the repo decks
                FabricApp.Instance.ShowMenu();
                yield return null;
                Click("Audience Single Player");
                Click("Mode Commander");
                yield return null;
                // Force a change even when Omnath was already the saved deck.
                foreach (string deck in new[] { "eldrazi-kozilek", "green-omnath" })
                {
                    Click("Seat You");
                    yield return null;
                    Click("Choose " + deck);
                    yield return null;
                    AssertPortrait(deck);
                }
                yield return Screenshot("00-menu");
                Click("Start game");
                yield return WaitUntil(() => Me != null && Me.command.Count > 0,
                    StartupTimeout, () => "No player commander from Forge. " + FabricApp.Instance.Server?.Tail);
                Assert.IsTrue(Me.command.Any(c => Me.commanderIds.Contains(c.id) && c.name == "Omnath, Locus of Mana"),
                    "Expected Omnath as the local player's commander");
                FabricApp.Instance.ShowMenu();
                yield return null;
                Click("Audience Single Player");
                Click("Mode Commander");
                yield return null;
                AssertPortrait("green-omnath");
            }
            finally
            {
                if (previous == null) PlayerPrefs.DeleteKey("MyDeck");
                else PlayerPrefs.SetString("MyDeck", previous);
                if (hadDevMode) Preferences.DevMode = devMode;
                else PlayerPrefs.DeleteKey("devMode");
            }
        }

        /// <summary>Cast the commander from the command zone; Forge counts the cast and the player bar shows the tax.</summary>
        [UnityTest, Timeout(420000)]
        public IEnumerator CastsTheCommanderAndShowsTax()
        {
            yield return StartFreshGame("test-library-search", "eldrazi-kozilek");
            // The first snapshot can come before Forge has set up the commanders.
            yield return WaitUntil(() => Me.commanderIds.Count > 0, 30, "no commander");
            int commander = Me.commanderIds[0];
            bool cast = false;
            float deadline = Time.realtimeSinceStartup + 240;
            while (!Me.battlefield.Any(c => c.id == commander) && Time.realtimeSinceStartup < deadline)
            {
                Assert.IsNull(Session.FatalError, "fatal: " + Session.FatalError);
                Assert.IsNull(Session.GameOver, "game ended before the commander resolved");
                if (AnswerOpenDialog()) { yield return new WaitForSecondsRealtime(0.4f); continue; }
                bool myMain = Session.State.activePlayerId == Me.id && Session.State.phase.StartsWith("MAIN") && Session.State.stack.Count == 0;
                if (myMain && !cast && Session.HighlightFor(commander) == CardHighlight.Playable)
                {
                    ClickCardWidget(commander);
                    cast = true;
                    yield return new WaitForSecondsRealtime(0.6f);
                    continue;
                }
                var land = Me.hand.FirstOrDefault(c => c.IsLand && Session.HighlightFor(c.id) == CardHighlight.Playable);
                if (myMain && land != null) { ClickCardWidget(land.id); yield return new WaitForSecondsRealtime(0.6f); continue; }
                Proceed(); // targets, Auto-pay, or pass
                yield return new WaitForSecondsRealtime(0.4f);
            }
            Assert.IsTrue(Me.battlefield.Any(c => c.id == commander), "the commander never resolved");
            Assert.AreEqual(1, Me.commanderCasts[commander.ToString()], "Forge counts one cast from the command zone");
            yield return null;
            // What the player sees, whatever the markup around it: the crown followed by the +2 tax.
            var badge = GameObject.Find("Player " + Me.id).GetComponent<TMPro.TextMeshProUGUI>();
            badge.ForceMeshUpdate();
            StringAssert.Contains(Icons.Crown + " +2", badge.GetParsedText());

            // Concede (Forge's own): the game ends and the Victory / Defeat screen shows.
            Session.Concede();
            yield return WaitUntil(() => Session.GameOver != null, 30, "conceding did not end the game");
            // Victory / Defeat comes after the table's deliberate pause; the engine closing meanwhile is not an error.
            yield return WaitUntil(() => GameObject.Find("Game Over") != null, 10, "the game-over screen shows");
            Assert.IsNull(Session.FatalError, "the game end is not reported as a lost connection");
            yield return Screenshot("11-game-over");
        }

        /// <summary>Starts a new game (decks from bridge/test-decks, yours first) so each test is independent.</summary>
        /// <summary>
        /// Decision gallery: plays the test-decisions deck (scry, X costs, divided damage, modes, piles, searches...)
        /// for a few minutes, answering everything, and saves one screenshot per kind of question Forge asks, so
        /// every decision view can be checked for a consistent look. Run on request only (Explicit).
        /// </summary>
        [UnityTest, Explicit, Timeout(600000)]
        public IEnumerator DecisionGallery() => Gallery("test-decisions", 360, 4);

        /// <summary>The same for the "divide damage" view (Electrolyze, Rolling Thunder), which the mixed deck rarely reaches.</summary>
        [UnityTest, Explicit, Timeout(600000)]
        public IEnumerator DivideGallery() => Gallery("test-divide", 420, 1);

        IEnumerator Gallery(string deck, float seconds, int minKinds)
        {
            yield return StartFreshGame(deck, "green-omnath");
            var seen = new System.Collections.Generic.HashSet<string>();
            float until = Time.realtimeSinceStartup + seconds;
            var skip = new System.Collections.Generic.HashSet<(int turn, int card)>(); // casts we couldn't pay for
            string lastPrompt = null;
            float promptSince = Time.realtimeSinceStartup;
            while (Time.realtimeSinceStartup < until && Session.GameOver == null)
            {
                Assert.IsNull(Session.FatalError, "fatal: " + Session.FatalError);
                // Stuck on the same prompt (e.g. a spell we can't pay for): cancel it, as a player would.
                string promptNow = Session.Prompt?.message + "|" + Session.Buttons.ok.enabled + "|" + Session.PendingRequest?.requestId;
                if (promptNow != lastPrompt) { lastPrompt = promptNow; promptSince = Time.realtimeSinceStartup; }
                else if (Time.realtimeSinceStartup - promptSince > 6 && Session.PendingRequest == null && Session.Buttons.cancel.enabled)
                {
                    Debug.Log("[gallery] stuck, cancel: " + Session.Prompt?.message);
                    if (Session.Prompt?.cardId != null) skip.Add((Session.State.turn, Session.Prompt.cardId.Value)); // not again this turn
                    Session.PressCancel();
                    promptSince = Time.realtimeSinceStartup;
                }
                var r = Session.PendingRequest;
                var picker = GameObject.Find("Card Picker");
                string key = r != null ? r.kind + " " + Slug(r.title)
                    : picker != null && picker.activeInHierarchy ? "pick " + Slug(Session.Prompt?.message)
                    : Session.Selection.max > 0 ? "target " + Slug(Session.Prompt?.message) : null;
                if (key != null && seen.Add(key) && seen.Count <= 40)
                {
                    yield return new WaitForSecondsRealtime(0.6f); // entrance animation
                    yield return Screenshot("g" + seen.Count.ToString("00") + "-" + key);
                }
                if (picker != null && picker.activeInHierarchy)
                {
                    var w = picker.GetComponentsInChildren<CardWidget>()
                        .FirstOrDefault(x => Session.Selection.selectableCardIds.Contains(x.CardId) && !Session.Selection.chosenIds.Contains(x.CardId));
                    if (w != null && Session.Selection.chosenIds.Count < Math.Max(1, Session.Selection.min))
                    {
                        var data = new PointerEventData(EventSystem.current) { button = PointerEventData.InputButton.Left };
                        ExecuteEvents.Execute(w.gameObject, data, ExecuteEvents.pointerClickHandler);
                    }
                    else if (Session.Buttons.ok.enabled) Session.PressOk();
                    else if (Session.Buttons.cancel.enabled) Session.PressCancel();
                    yield return new WaitForSecondsRealtime(0.4f);
                    continue;
                }
                // Distributing damage: two targets, then OK (with as many targets as damage Forge splits 1 each by itself).
                var sel = Session.Selection;
                if ((Session.Prompt?.message ?? "").Contains("distribute damage") && sel.chosenIds.Count + sel.chosenPlayerIds.Count >= 2
                    && Session.Buttons.ok.enabled && r == null)
                {
                    Session.PressOk();
                    yield return new WaitForSecondsRealtime(0.4f);
                    continue;
                }
                // X costs: as much as we can pay (X = 0 never reaches the "divide the damage" question).
                if (r != null && r.kind == "number" && r.stepper && r.affordable > 0)
                {
                    Session.Reply(ProtocolParser.ReplyValue(r.requestId, r.affordable.Value.ToString()));
                    yield return new WaitForSecondsRealtime(0.4f);
                    continue;
                }
                if (AnswerOpenDialog()) { yield return new WaitForSecondsRealtime(0.4f); continue; }

                bool myMain = Session.State.activePlayerId == Me.id && Session.State.phase.StartsWith("MAIN") && Session.State.stack.Count == 0
                              && Session.Prompt?.message?.StartsWith("Priority") == true;
                var playable = Me.hand.Concat(Me.command).Concat(Me.battlefield)
                    .Where(c => Session.HighlightFor(c.id) == CardHighlight.Playable && !skip.Contains((Session.State.turn, c.id)))
                    .OrderBy(c => c.IsLand ? 0 : 1).FirstOrDefault();
                if (myMain && playable != null && FindCardWidget("Table", playable.id) != null)
                {
                    ClickCardWidget(playable.id);
                    yield return new WaitForSecondsRealtime(0.6f);
                    continue;
                }
                Proceed();
                yield return new WaitForSecondsRealtime(0.3f);
            }
            Debug.Log("[gallery] kinds seen: " + string.Join(" | ", seen));
            Assert.GreaterOrEqual(seen.Count, minKinds, "too few kinds of decisions came up: " + string.Join(" | ", seen));
        }

        static string Slug(string s)
        {
            s = System.Text.RegularExpressions.Regex.Replace(s ?? "", @"[^A-Za-z0-9]+", "-").Trim('-');
            return s.Length > 28 ? s.Substring(0, 28) : s;
        }

        IEnumerator LoadScenario(string name)
        {
            yield return WaitUntil(() => FabricApp.Instance != null && FabricApp.Instance.IsReady, 10, "App startup");
            string root = MTGFabric.Engine.ForgeServerSettings.FindRoot(Application.dataPath);
            FabricApp.Instance.StartGame(MTGFabric.Engine.GameSetup.TestTable(
                Path.Combine(root, "bridge/test-decks/green-omnath.txt"),
                Path.Combine(root, "bridge/test-decks/eldrazi-kozilek.txt"),
                Path.Combine(root, "content/devtests/" + name + ".txt")));
            // DevPanel handles Play and Keep. GameView reports turn 1 for a loaded puzzle.
            yield return WaitUntil(() => Me != null && Me.battlefield.Count > 0 && Session.State.turn > 0,
                StartupTimeout, "Scenario startup");
            yield return new WaitForSecondsRealtime(1.4f);
        }

        /// <summary>
        /// Pinned reference (D70, explicit, windowed): pin Soul Warden in its details, then Essence Warden's details
        /// show it beside them; unpinning removes it.
        /// </summary>
        [UnityTest, Explicit, Timeout(150000)]
        public IEnumerator PinACardToCompare()
        {
            if (!string.IsNullOrEmpty(Environment.GetEnvironmentVariable("MTGFABRIC_SCREENSHOTS")))
                yield return SetGameViewSize(1920, 1080);
            yield return LoadScenario("29-long-stack");
            yield return WaitUntil(() => Session.Prompt?.message.StartsWith("Priority:") == true, 8, "Priority");
            void Details(string name) => MTGFabric.UI.CardWidget.RequestDetails(Me.battlefield.First(c => c.name == name));
            void Press(string label)
            {
                var b = GameObject.Find("Card Details").GetComponentsInChildren<Button>()
                    .First(x => x.GetComponentInChildren<TMPro.TMP_Text>()?.text == label);
                b.onClick.Invoke();
            }
            Transform Pinned() => GameObject.Find("Card Details")?.GetComponentsInChildren<Transform>().FirstOrDefault(t => t.name == "Pinned");
            Details("Soul Warden");
            yield return WaitUntil(() => GameObject.Find("Card Details") != null, 5, "details");
            Press("Pin to compare");
            yield return null;
            Details("Essence Warden");
            yield return WaitUntil(() => GameObject.Find("Card Details") != null, 5, "details again");
            yield return new WaitForSecondsRealtime(0.6f);
            yield return Screenshot("d70-compare");
            Assert.IsNotNull(Pinned(), "the pinned card shows");
            MTGFabric.UI.CardDetails.Close();
            yield return null;
            Details("Soul Warden");
            yield return WaitUntil(() => GameObject.Find("Card Details") != null, 5, "pinned details");
            Press("Unpin");
            yield return null;
            Details("Essence Warden");
            yield return WaitUntil(() => GameObject.Find("Card Details") != null, 5, "details after unpin");
            Assert.IsNull(Pinned(), "unpinned");
            MTGFabric.UI.CardDetails.Close();
        }

        /// <summary>
        /// Stack look check (explicit, windowed): Grizzly Bears enters under Soul Warden, Essence Warden and Ajani's
        /// Pridemate (you order the triggers), and the AI, holding Murder, may answer. Screenshots along the way.
        /// </summary>
        [UnityTest, Explicit, Timeout(240000)]
        public IEnumerator TriggerPileAndAnOpponentsAnswer()
        {
            if (!string.IsNullOrEmpty(Environment.GetEnvironmentVariable("MTGFABRIC_SCREENSHOTS")))
                yield return SetGameViewSize(1920, 1080);
            yield return LoadScenario("04-trigger-pile");
            yield return WaitUntil(() => Session.Prompt?.message.StartsWith("Priority:") == true, 8, "Priority");
            var opponent = Session.Opponents.First();
            var bears = Me.hand.First(c => c.name == "Grizzly Bears");
            ClickCardWidget(bears.id);
            var shot = new System.Collections.Generic.HashSet<string>();
            float end = Time.realtimeSinceStartup + 40;
            float quietSince = -1;
            while (Time.realtimeSinceStartup < end)
            {
                yield return new WaitForSecondsRealtime(0.25f);
                Assert.IsNull(Session.FatalError);
                var dialog = GameObject.Find("Request Dialog");
                if (dialog != null && dialog.activeInHierarchy)
                {
                    if (shot.Add("dialog")) { yield return new WaitForSecondsRealtime(0.5f); yield return Screenshot("04-order-triggers"); }
                    AnswerOpenDialog();
                    continue;
                }
                var stack = Session.State.stack;
                if (stack.Count >= 2 && shot.Add("pile")) { yield return new WaitForSecondsRealtime(0.6f); yield return Screenshot("04-trigger-pile"); }
                if (stack.Count > 0 && stack[0].controllerId == opponent.id && shot.Add("answer"))
                { yield return new WaitForSecondsRealtime(0.8f); yield return Screenshot("04-opponent-answer"); }
                if (stack.Count == 0 && Me.battlefield.Any(c => c.name == "Grizzly Bears") || stack.Count == 0 && shot.Contains("answer"))
                {
                    if (quietSince < 0) quietSince = Time.realtimeSinceStartup;
                    if (Time.realtimeSinceStartup - quietSince > 3) break;
                    continue;
                }
                quietSince = -1;
                if (Session.PendingRequest == null && Session.Buttons.ok.enabled) Session.PressOk(); // pay, then pass
            }
            yield return Screenshot("04-after");
            Debug.Log("[slice] trigger pile shots: " + string.Join(",", shot) + "; life " + Me.life);
        }

        /// <summary>
        /// Stack look check (explicit, windowed): twelve Warden triggers in the compact pile ("+N deeper", ×N), then a
        /// Lightning Bolt countered by your own Counterspell (its target in the pile, the COUNTERED verdict).
        /// </summary>
        [UnityTest, Explicit, Timeout(240000)]
        public IEnumerator LongStackAndCounterspell()
        {
            if (!string.IsNullOrEmpty(Environment.GetEnvironmentVariable("MTGFABRIC_SCREENSHOTS")))
                yield return SetGameViewSize(1920, 1080);
            yield return LoadScenario("29-long-stack");
            yield return WaitUntil(() => Session.Prompt?.message.StartsWith("Priority:") == true, 8, "Priority");
            var opponent = Session.Opponents.First();
            Session.SetPassAfterCast(false); // keep priority after casting: the Counterspell answers our own bolt

            // Casts a card from the hand: picks its target with pick(), pays with OK, until it is on the stack and the
            // priority question is back.
            IEnumerator Cast(string name, System.Func<bool> pick)
            {
                var card = Me.hand.First(c => c.name == name);
                ClickCardWidget(card.id);
                float until = Time.realtimeSinceStartup + 12;
                while (Time.realtimeSinceStartup < until)
                {
                    yield return new WaitForSecondsRealtime(0.3f);
                    bool onStack = Session.State.stack.Any(i => i.sourceCardId == card.id);
                    if (onStack && Session.Prompt?.message.StartsWith("Priority:") == true) yield break;
                    var sel = Session.Selection;
                    Debug.Log($"[slice] cast {name}: onStack={onStack} prompt='{Session.Prompt?.message}' ok='{Session.Buttons.ok.label}' players={sel.selectablePlayerIds.Count} stack={sel.selectableStackIds.Count}");
                    if ((sel.selectablePlayerIds.Count > 0 || sel.selectableStackIds.Count > 0) && pick()) continue;
                    if (AnswerOpenDialog()) continue;
                    string ok = Session.Buttons.ok.label ?? "";
                    if (!onStack && Session.Buttons.ok.enabled && Session.PendingRequest == null && !ok.StartsWith("OK") && ok.Length > 0) Session.PressOk(); // pay
                }
                Assert.Fail(name + " never reached the stack");
            }

            yield return Cast("Lightning Bolt", () => Session.ClickPlayer(opponent.id));
            int bolt = Session.State.stack[0].id;
            yield return Cast("Counterspell", () => Session.ClickStackItem(bolt));
            yield return new WaitForSecondsRealtime(1.0f);
            yield return Screenshot("29-counterspell-target");
            Session.PressOk(); // pass: Counterspell resolves
            yield return WaitUntil(() => Session.State.stack.All(i => i.id != bolt) || Session.Outcome(bolt) != null, 10, "bolt countered");
            yield return new WaitForSecondsRealtime(0.35f);
            yield return Screenshot("29-countered");
            Assert.AreEqual(40, Session.FindPlayer(opponent.id).life, "the countered bolt dealt no damage");
            yield return WaitUntil(() => Session.State.stack.Count == 0 && Session.Prompt?.message.StartsWith("Priority:") == true, 10, "Priority after the counter");
            // Raise the Alarm: two Soldiers enter, six Wardens trigger twice each. Your own triggers pass on their
            // own (the default yield options), so the pile is caught while it is still tall.
            MTGFabric.Game.Latency.Reset();
            var alarm = Me.hand.First(c => c.name == "Raise the Alarm");
            ClickCardWidget(alarm.id);
            float deadline = Time.realtimeSinceStartup + 20;
            int tallest = 0;
            while (Time.realtimeSinceStartup < deadline && Session.State.stack.Count < 6)
            {
                if (!AnswerOpenDialog() && Session.Buttons.ok.enabled && Session.PendingRequest == null) Session.PressOk(); // pay, pass
                yield return null;
            }
            tallest = Session.State.stack.Count;
            yield return new WaitForSecondsRealtime(0.6f);
            yield return Screenshot("29-long-stack");
            Assert.GreaterOrEqual(tallest, 6, "the Warden triggers");
            ClickButton("Stack details");
            yield return new WaitForSecondsRealtime(0.4f);
            yield return Screenshot("29-stack-details");
            ClickButton("Stack details");
            // Then the pile drains: how long the table took to show it, and what each redraw cost.
            yield return WaitUntil(() => Session.State.stack.Count == 0, 30, "the pile drains");
            yield return new WaitForSecondsRealtime(1f);
            Debug.Log("[feel] long stack: " + MTGFabric.Game.Latency.Summary());
            Debug.Log("[feel] long stack redraw parts: " + MTGFabric.Game.Latency.Sections());
            Debug.Log("[feel] long stack hold reasons: " + MTGFabric.Game.Latency.Reasons());

        }

        [UnityTest, Timeout(150000)]
        public IEnumerator SagittarsCanBlockTwice()
        {
            yield return LoadScenario("18-extra-block");
            yield return WaitUntil(() => Session.Prompt?.message.StartsWith("Select creatures to block") == true, 8, "Block prompt");
            var archer = Me.battlefield.Single(c => c.name == "Selesnya Sagittars");
            Assert.AreEqual(2, archer.blockCapacity);
            int Blocks() => Session.State.combat.Count(a => a.blockerIds.Contains(archer.id));
            var targets = Session.State.combat.Select(a => a.attackerId).ToArray();
            yield return new WaitForSecondsRealtime(1.5f);
            var bears = Me.battlefield.Single(c => c.name == "Grizzly Bears");
            int angel = targets.Single(id => Session.FindCard(id).name == "Serra Angel");
            var ground = targets.Where(id => id != angel).ToArray();
            var blocker = FindCardWidget("My Board", archer.id);
            var handler = blocker.GetComponent<BattlefieldDrag>();
            Assert.IsNotNull(handler);
            Assert.IsTrue(Session.State.combat.All(a => a.legalBlockerIds.Contains(archer.id)), "Reach can block the flyer");
            Assert.IsFalse(Session.State.combat.Single(a => a.attackerId == angel).legalBlockerIds.Contains(bears.id));
            DragCardOnto(archer.id, targets[0]);
            yield return WaitUntil(() => Blocks() == 1, 5, "First block");
            ClickCardWidget(archer.id);
            ClickCardWidget(targets[1]);
            yield return WaitUntil(() => Blocks() == 2, 5, "Second block");
            yield return null;
            Assert.AreSame(handler, FindCardWidget("My Board", archer.id).GetComponent<BattlefieldDrag>());
            DragCardOnto(archer.id, targets[0]);
            yield return WaitUntil(() => Blocks() == 1, 5, "Dragging to an existing assignment toggles just that pair");
            DragCardOnto(bears.id, ground[0]);
            yield return WaitUntil(() => Session.State.combat.Any(a => a.attackerId == ground[0] && a.blockerIds.Contains(bears.id)), 5, "Ground block");
            DragCardOnto(bears.id, ground[1]);
            yield return WaitUntil(() => Session.State.combat.Any(a => a.attackerId == ground[1] && a.blockerIds.Contains(bears.id)), 5, "Reassign an ordinary blocker");
            Assert.AreEqual(1, Blocks(), "Changing another assignment must not remove the Sagittars");
            ClickButton("Cancel");
            yield return WaitUntil(() => Session.State.combat.All(a => a.blockerIds.Count == 0), 5, "Clear all assignments");

            // Three unblocked attackers are lethal. Forge exits before the last animated
            // swing is done. The result must survive the server closing its socket.
            float end = Time.realtimeSinceStartup + 20;
            while (Session.GameOver == null && Time.realtimeSinceStartup < end)
            {
                Assert.IsNull(Session.FatalError);
                if (Session.Buttons.ok.enabled) Session.PressOk();
                yield return new WaitForSecondsRealtime(0.35f);
            }
            Assert.IsNotNull(Session.GameOver);
            Assert.AreEqual("Test opponent", Session.GameOver.winner);
            yield return WaitUntil(() => GameObject.Find("Game Over") != null, 8, "Combat result panel");
            Assert.IsNull(Session.FatalError);
        }

        static CombatMark MarkOf(int cardId)
        {
            var mark = FindCardWidget("Table", cardId).GetComponentInChildren<EdgeMark>();
            return mark == null ? CombatMark.None : (CombatMark)typeof(EdgeMark).GetField("mark", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(mark);
        }

        /// <summary>Each step of attacking and blocking, by the marks alone (and a picture of each).</summary>
        [UnityTest, Timeout(200000)]
        public IEnumerator CombatReadsFromTheMarks()
        {
            if (!string.IsNullOrEmpty(Environment.GetEnvironmentVariable("MTGFABRIC_SCREENSHOTS"))) yield return SetGameViewSize(3440, 1440);
            yield return LoadScenario("01-big-block");
            yield return WaitUntil(() => Session.Prompt?.message.StartsWith("Select creatures to block") == true, 8, "Block prompt");
            yield return new WaitForSecondsRealtime(4f);
            int Id(string name) => Session.State.players.SelectMany(p => p.battlefield).First(c => c.name == name).id;
            int angel = Id("Serra Angel"), lions = Id("Savannah Lions"), knight = Id("White Knight"), bears = Id("Grizzly Bears"), courser = Id("Centaur Courser"), elves = Id("Llanowar Elves");
            Assert.AreEqual(CombatMark.Attacking, MarkOf(lions));
            Assert.AreEqual(CombatMark.CanBlock, MarkOf(bears));
            yield return Screenshot("block-1-choose");
            ClickCardWidget(bears);
            yield return new WaitForSecondsRealtime(0.6f);
            yield return Screenshot("block-2-held");
            ClickCardWidget(lions);
            yield return WaitUntil(() => Session.State.combat.Any(a => a.attackerId == lions && a.blockerIds.Contains(bears)), 5, "First block");
            yield return new WaitForSecondsRealtime(1f);
            Assert.AreEqual(CombatMark.Blocked, MarkOf(lions));
            Assert.AreEqual(CombatMark.Blocking, MarkOf(bears));
            Assert.AreEqual(CombatMark.Attacking, MarkOf(angel));
            yield return Screenshot("block-3-one");
            foreach (int id in new[] { courser, elves })
            {
                ClickCardWidget(id);
                ClickCardWidget(knight);
                yield return WaitUntil(() => Session.State.combat.Any(a => a.attackerId == knight && a.blockerIds.Contains(id)), 5, "Double block");
            }
            yield return new WaitForSecondsRealtime(1f);
            yield return Screenshot("block-4-three");
            ClickButton("Cancel");
            yield return WaitUntil(() => Session.State.combat.All(a => a.blockerIds.Count == 0), 5, "Take back");
            yield return new WaitForSecondsRealtime(1f);
            Assert.AreEqual(CombatMark.CanBlock, MarkOf(bears));
            yield return Screenshot("block-5-taken-back");
        }

        [UnityTest, Timeout(200000)]
        public IEnumerator AttackMarks([Values(2, 4)] int seats)
        {
            if (!string.IsNullOrEmpty(Environment.GetEnvironmentVariable("MTGFABRIC_SCREENSHOTS"))) yield return SetGameViewSize(3440, 1440);
            yield return WaitUntil(() => FabricApp.Instance != null && FabricApp.Instance.IsReady, 10, "App startup");
            string root = MTGFabric.Engine.ForgeServerSettings.FindRoot(Application.dataPath);
            string rival = Path.Combine(root, "bridge/test-decks/eldrazi-kozilek.txt");
            var setup = MTGFabric.Engine.GameSetup.Commander(Path.Combine(root, "bridge/test-decks/green-omnath.txt"), Enumerable.Repeat(rival, seats - 1).ToArray());
            setup.dev = true;
            setup.board = Path.Combine(root, "content/devtests/" + (seats == 2 ? "10-combat-keywords" : "31-four-player-combat") + ".txt");
            FabricApp.Instance.StartGame(setup);
            yield return WaitUntil(() => Me != null && Me.battlefield.Count > 0 && Session.State.turn > 0, StartupTimeout, "Scenario startup");
            bool Asked() => Session.Prompt?.message.StartsWith("Select creatures to attack") == true;
            float end = Time.realtimeSinceStartup + 20;
            PromptMessage passed = null;
            while (!Asked() && Time.realtimeSinceStartup < end)
            {
                if (Session.Prompt != passed && Session.Prompt?.message.StartsWith("Priority:") == true && Session.Buttons.ok.enabled) { passed = Session.Prompt; Session.PressOk(); }
                yield return null;
            }
            Assert.IsTrue(Asked(), "Attack prompt");
            yield return new WaitForSecondsRealtime(4f);
            var mine = Me.battlefield.Where(c => c.IsCreature && !c.tapped).Select(c => c.id).ToArray();
            Assert.IsTrue(mine.All(id => MarkOf(id) == CombatMark.CanAttack), "Everyone can attack");
            yield return Screenshot("attack" + seats + "-1-choose");
            for (int i = 0; i < 3; i++)
            {
                if (seats == 4)
                {
                    Session.ClickPlayer(Session.Opponents.ElementAt(i).id);
                    yield return new WaitForSecondsRealtime(0.4f);
                }
                int id = mine[i];
                ClickCardWidget(id);
                yield return WaitUntil(() => Session.State.combat.Any(a => a.attackerId == id), 5, "Attacker " + i);
            }
            yield return new WaitForSecondsRealtime(1f);
            Assert.AreEqual(CombatMark.Attacking, MarkOf(mine[0]));
            Assert.AreEqual(CombatMark.CanAttack, MarkOf(mine[3]));
            yield return Screenshot("attack" + seats + "-2-chosen");
            Session.PressOk();
            yield return WaitUntil(() => Session.State.phase != "COMBAT_DECLARE_ATTACKERS" || Session.Prompt?.message.StartsWith("Priority:") == true, 10, "Attack declared");
            yield return new WaitForSecondsRealtime(1.2f);
            yield return Screenshot("attack" + seats + "-3-declared");
        }

        [UnityTest, Timeout(150000)]
        public IEnumerator FullControlStopsBetweenCombatDamageSteps()
        {
            yield return LoadScenario("01-big-block");
            yield return WaitUntil(() => Session.Prompt?.message.StartsWith("Select creatures to block") == true, 8, "Block prompt");
            var attackers = Session.State.combat.Select(a => Session.FindCard(a.attackerId)).ToArray();
            int initialLife = Me.life;
            int firstDamage = attackers.Single(c => c.name == "White Knight").power.Value;
            Session.SetFullControl(true);

            // Pass through blockers only. Wait for a fresh Forge prompt after the Knight hits.
            // The table shows a hit by flying a copy of the attacker to its target. Note whose copy has landed.
            var landed = new System.Collections.Generic.List<int>();
            var sourceOf = typeof(CombatCardTravel).GetField("source", BindingFlags.Instance | BindingFlags.NonPublic);
            var hasStruck = typeof(CombatCardTravel).GetField("struck", BindingFlags.Instance | BindingFlags.NonPublic);
            var counted = new System.Collections.Generic.HashSet<CombatCardTravel>();
            void NoteHits()
            {
                foreach (var hit in UnityEngine.Object.FindObjectsByType<CombatCardTravel>(FindObjectsSortMode.None))
                    if ((bool)hasStruck.GetValue(hit) && counted.Add(hit))
                        landed.Add(((RectTransform)sourceOf.GetValue(hit)).GetComponentInParent<CardWidget>().CardId);
            }
            PromptMessage passed = null;
            yield return WaitUntil(() =>
            {
                Assert.IsNull(Session.FatalError);
                NoteHits();
                if (!Session.Buttons.ok.enabled || Session.Prompt == passed) return false;
                if (Session.State.phase != "COMBAT_DECLARE_BLOCKERS") return Session.Prompt.message.StartsWith("Priority:");
                passed = Session.Prompt;
                Session.PressOk();
                return false;
            }, 20, "Priority after first strike");
            Assert.AreEqual("COMBAT_FIRST_STRIKE_DAMAGE", Session.State.phase);
            Assert.AreEqual(initialLife - firstDamage, Me.life);
            CollectionAssert.AreEqual(new[] { attackers.Single(c => c.name == "White Knight").id }, landed, "Only White Knight has struck");

            // A mana update can arrive before Forge returns priority after the tap.
            var beforeTap = Session.Prompt;
            ClickCardWidget(Me.battlefield.First(c => c.name == "Forest").id);
            yield return WaitUntil(() => Me.manaPool.ContainsKey("G") && Session.Prompt != beforeTap
                && Session.Prompt?.message?.StartsWith("Priority:") == true && Session.Buttons.ok.enabled,
                5, "Priority with floating mana between damage steps");
            Assert.AreEqual("COMBAT_FIRST_STRIKE_DAMAGE", Session.State.phase);
            Session.PressOk();
            yield return WaitUntil(() =>
            {
                NoteHits();
                return Session.State.phase == "COMBAT_DAMAGE" && Me.life == initialLife - attackers.Sum(c => c.power.Value);
            }, 12, "Regular damage");
            CollectionAssert.AreEquivalent(attackers.Select(c => c.id), landed, "One portrait strike per attacker");
            Session.SetFullControl(false);

            var marker = GameObject.Find("Phase Damage/Pip/Stop opponents").GetComponent<Button>();
            marker.onClick.Invoke();
            Assert.Contains("COMBAT_FIRST_STRIKE_DAMAGE", Session.OpponentTurnStops.ToList());
            Assert.Contains("COMBAT_DAMAGE", Session.OpponentTurnStops.ToList());
            marker.onClick.Invoke();
            Assert.IsFalse(Session.OpponentTurnStops.Any(p => p == "COMBAT_FIRST_STRIKE_DAMAGE" || p == "COMBAT_DAMAGE"));
        }

        /// <summary>
        /// Two optional triggers from different cards ("Use triggered ability of ...?", Forge passes no card with it): each
        /// question shows its own source, the card Forge's ability belongs to, never your commander or the creature
        /// that triggered it (Dan's report: a popup showed a different card from the ability's source).
        /// </summary>
        [UnityTest, Timeout(150000)]
        public IEnumerator OptionalTriggersShowTheirOwnSource()
        {
            if (!string.IsNullOrEmpty(Environment.GetEnvironmentVariable("MTGFABRIC_SCREENSHOTS")))
                yield return SetGameViewSize(1920, 1080);
            yield return LoadScenario("30-optional-trigger-sources");
            yield return WaitUntil(() => Session.Prompt?.message.StartsWith("Priority:") == true, 8, "Priority");
            var bears = Me.hand.First(c => c.name == "Grizzly Bears");
            var sources = Me.battlefield.Where(c => c.name == "Soul's Attendant" || c.name == "Suture Priest").ToDictionary(c => c.id, c => c.name);
            Assert.AreEqual(2, sources.Count);
            ClickCardWidget(bears.id);
            var asked = new System.Collections.Generic.List<int>();
            float end = Time.realtimeSinceStartup + 40;
            while (asked.Count < 2 && Time.realtimeSinceStartup < end)
            {
                yield return new WaitForSecondsRealtime(0.25f);
                Assert.IsNull(Session.FatalError);
                if (AnswerOpenDialog()) continue; // the order of the two triggers
                var p = Session.Prompt;
                if (p?.question == true && p.message.Contains("triggered ability"))
                {
                    yield return new WaitForSecondsRealtime(0.6f);
                    Assert.IsTrue(p.cardId.HasValue && sources.ContainsKey(p.cardId.Value), $"question source {p.cardId} for: {p.message}");
                    StringAssert.Contains(sources[p.cardId.Value], p.message);
                    Assert.IsFalse(asked.Contains(p.cardId.Value), "the same source asked twice");
                    var about = GameObject.Find("Question")?.transform.Find("About");
                    Assert.IsNotNull(about, "no card beside the question");
                    Assert.IsNotNull(about.Find("Card " + p.cardId.Value), $"shows {about.GetChild(0).name}, not {sources[p.cardId.Value]}");
                    asked.Add(p.cardId.Value);
                    yield return Screenshot("source-question-" + asked.Count);
                    Session.PressOk();
                    yield return WaitUntil(() => Session.Prompt != p, 8, "Answer taken");
                    continue;
                }
                if (Session.PendingRequest == null && Session.Buttons.ok.enabled && !(p?.question ?? false)) Session.PressOk(); // pay, then pass
            }
            CollectionAssert.AreEquivalent(sources.Keys, asked, "both optional triggers asked, each with its own card");
        }

        [UnityTest, Timeout(150000)]
        public IEnumerator DeclineExertForSingleAttacker()
        {
            yield return LoadScenario("23-optional-exert");
            PromptMessage passed = null;
            yield return WaitUntil(() =>
            {
                if (Session.Prompt?.message.StartsWith("Select creatures to attack") == true) return true;
                if (Session.Prompt != passed && Session.Prompt?.message.StartsWith("Priority:") == true && Session.Buttons.ok.enabled)
                {
                    passed = Session.Prompt;
                    Session.PressOk();
                }
                return false;
            }, 12, "Declare attackers");
            int id = Me.battlefield.Single(c => c.name == "Glory-Bound Initiate").id;
            ClickCardWidget(id);
            yield return WaitUntil(() => Session.CombatOf(id)?.attackerId == id
                && GameObject.Find("OK")?.GetComponent<Button>()?.interactable == true, 5, "Confirm attack");
            ClickButton("OK");
            yield return WaitUntil(() => Session.PendingRequest?.kind == "choose", 8, "Optional exert");
            Assert.AreEqual(id, Session.PendingRequest.options.Single().cardId);
            ClickButton("Button Choose none");
            yield return WaitUntil(() => Session.State.phase == "MAIN2", 15, "Finish combat without exerting");
            Assert.AreEqual(37, Session.Opponents.Single().life);
            Assert.AreEqual(40, Me.life, "Unexerted Initiate should not gain life");
        }

        [UnityTest, Timeout(150000)]
        public IEnumerator RememberLandfallOrderThroughTheUi()
        {
            if (!string.IsNullOrEmpty(Environment.GetEnvironmentVariable("MTGFABRIC_SCREENSHOTS")))
                yield return SetGameViewSize(1920, 1080);
            yield return LoadScenario("21-landfall-activation");
            yield return WaitUntil(() => Session.Prompt?.message.StartsWith("Priority:") == true, 8, "Priority");
            ClickCardWidget(Me.hand.Single(c => c.name == "Plains").id);
            yield return WaitUntil(() => Session.PendingRequest?.kind == "order", 8, "Landfall order");
            yield return Screenshot("landfall-order");
            var request = Session.PendingRequest;
            Assert.IsTrue(request.canRemember);
            Assert.AreEqual(2, request.options.Count);
            ClickButton("Button Done and remember");
            yield return WaitUntil(() => Session.State.stack.Count == 2, 8, "Both landfall triggers");
            CollectionAssert.AreEqual(request.options.Select(o => o.cardId.Value),
                Session.State.stack.Select(s => s.sourceCardId));
            yield return Screenshot("landfall-stack");
            // A land can't be played while the stack has the triggers: it shakes, and a line over it says why.
            var forest = Me.hand.Single(c => c.name == "Forest");
            yield return new WaitForSecondsRealtime(0.5f); // clicks just after a dialog closes are ignored (see TableScreen.Tick)
            ClickCardWidget(forest.id);
            yield return new WaitForSecondsRealtime(0.25f);
            yield return Screenshot("not-now");
            Assert.IsNotNull(GameObject.Find("Not Now"), "the reason shows over the card");
            Assert.IsTrue(Me.hand.Any(c => c.id == forest.id), "nothing was played");
            if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable("MTGFABRIC_SCREENSHOTS"))) yield break;
            // Let the first trigger resolve: its creature's +2/+2 shows over it.
            // (Your own triggers may already have resolved on their own.)
            int pumped = Session.State.stack.Count > 0 ? Session.State.stack[0].sourceCardId : Me.battlefield.First(c => c.name == "Steppe Lynx").id;
            if (Session.State.stack.Count > 0) Session.PressOk();
            yield return WaitUntil(() => Me.battlefield.Any(c => c.id == pumped && c.power >= 2 && c.toughness >= 3), 10, "pump");
            yield return new WaitForSecondsRealtime(0.45f);
            yield return Screenshot("landfall-pump");
        }

        [UnityTest, Timeout(150000)]
        public IEnumerator FloatingManaAndIntruderAlarm()
        {
            yield return LoadScenario("19-intruder-alarm");
            yield return WaitUntil(() => Session.Prompt?.message.StartsWith("Priority:") == true, 8, "Priority");
            Assert.AreEqual(1, Me.manaPool["C"]);
            ClickCardWidget(Me.hand.Single(c => c.name == "Grizzly Bears").id);
            yield return WaitUntil(() => Session.Prompt?.payingMana == true, 5, "Payment");
            var pool = GameObject.Find("Mana Pool");
            Assert.IsNotNull(pool);
            // Floating mana pays first, as in Arena: the table spends {C} and {G} itself, without clicks or tapping a mana source.
            yield return WaitUntil(() => Me.manaPool.Count == 0, 5, "Floating mana spent automatically");
            Assert.IsFalse(Me.battlefield.Single(c => c.name == "Llanowar Elves").tapped, "the Elves stay untapped: floating mana paid");
            yield return WaitUntil(() => Session.State.stack.FirstOrDefault()?.source?.name == "Intruder Alarm"
                && Session.Prompt?.message.StartsWith("Priority:") == true && Session.Buttons.ok.enabled,
                10, "Priority to tap mana creatures before the trigger resolves");
            ClickCardWidget(Me.battlefield.Single(c => c.name == "Llanowar Elves").id);
            yield return WaitUntil(() => Me.manaPool.ContainsKey("G") && Me.battlefield.Any(c => c.name == "Llanowar Elves" && c.tapped),
                5, "Float mana in response");
            if (Session.State.stack.Count > 0 && Session.Buttons.ok.enabled) Session.PressOk();
            yield return WaitUntil(() => Session.State.stack.Count == 0
                && !Session.State.players.SelectMany(p => p.battlefield).Any(c => c.IsCreature && c.tapped), 6, "Untap both sides");
            Assert.IsTrue(Me.battlefield.Any(c => c.name == "Grizzly Bears"));
            Assert.IsFalse(Session.State.players.SelectMany(p => p.battlefield).Any(c => c.IsCreature && c.tapped));
        }

        /// <summary>While paying, Forge marks what Pay would tap and what else could pay; both are lit on the table.</summary>
        [UnityTest]
        public IEnumerator PayingLightsTheLandsThatCanPay()
        {
            yield return LoadScenario("13-replacement-effects");
            yield return WaitUntil(() => Session.Prompt?.message.StartsWith("Priority:") == true, 8, "Priority");
            ClickCardWidget(Me.hand.First(c => c.name == "Murder").id);
            yield return WaitUntil(() => Session.Selection.selectableCardIds.Count > 0, 5, "Targets");
            ClickCardWidget(Session.State.players.First(p => p.id != Me.id).battlefield.First(c => c.name == "Kitchen Finks").id);
            yield return WaitUntil(() => Session.Prompt?.payingMana == true, 5, "Payment");
            yield return new WaitForSecondsRealtime(0.6f);
            var lit = Me.battlefield.Where(c => Session.HighlightFor(c.id) != CardHighlight.None).ToList();
            Debug.Log("[slice] can pay: " + string.Join(", ", lit.Select(c => c.name + " " + Session.HighlightFor(c.id))));
            Assert.IsTrue(lit.Any(c => Session.HighlightFor(c.id) == CardHighlight.AutoTap), "nothing marked as what Pay would tap");
            yield return Screenshot("paying-lands");
            Session.PressCancel();
        }

        [UnityTest]
        public IEnumerator FloatingManaChoiceStaysWithThePlayer()
        {
            yield return LoadScenario("24-floating-mana-choice");
            yield return WaitUntil(() => Session.Prompt?.message.StartsWith("Priority:") == true, 8, "Priority");
            Assert.AreEqual(1, Me.manaPool["R"]);
            Assert.AreEqual(1, Me.manaPool["G"]);
            ClickCardWidget(Me.hand.Single(c => c.name == "Myr Servitor").id);
            yield return WaitUntil(() => Session.Prompt?.payingMana == true, 5, "Payment");
            // {1} from red or green is a real choice (keep green for the next spell?): nothing is spent for you.
            yield return new WaitForSecondsRealtime(1.5f);
            Assert.AreEqual(2, Me.manaPool.Values.Sum(), "the table spent floating mana the player had to choose");
            Assert.IsTrue(Session.Prompt?.payingMana == true);
            var chips = GameObject.Find("Mana Pool").GetComponentsInChildren<Button>();
            Assert.AreEqual(2, chips.Length);
            Assert.IsTrue(chips.All(b => b.interactable));
            ClickButton("Spend G");
            yield return WaitUntil(() =>
            {
                if (Session.State.stack.Count > 0 && Session.Prompt?.message.StartsWith("Priority:") == true && Session.Buttons.ok.enabled)
                    Session.PressOk(); // pass priority so the Servitor resolves
                return Me.battlefield.Any(c => c.name == "Myr Servitor");
            }, 10, "Myr Servitor resolves");
            Assert.IsFalse(Me.manaPool.ContainsKey("G"));
            Assert.AreEqual(1, Me.manaPool["R"], "the red the player kept is still floating");
            Assert.IsFalse(Me.battlefield.Single(c => c.name == "Llanowar Elves").tapped);
        }

        /// <summary>
        /// Four-seat Commander through the real engine and table: one seat is knocked out mid-game (the game goes on,
        /// its turn is skipped), a full round passes, then the last two opponents fall at once: Victory, not
        /// "connection lost", even though the engine closes right after.
        /// </summary>
        [UnityTest, Timeout(300000)]
        public IEnumerator FourPlayerCommanderLifecycle()
        {
            yield return WaitUntil(() => FabricApp.Instance != null && FabricApp.Instance.IsReady, 10, "App startup");
            string root = MTGFabric.Engine.ForgeServerSettings.FindRoot(Application.dataPath);
            string deck(string n) => Path.Combine(root, "bridge/test-decks/" + n + ".txt");
            var setup = MTGFabric.Engine.GameSetup.Commander(deck("green-omnath"),
                new[] { deck("eldrazi-kozilek"), deck("eldrazi-kozilek"), deck("eldrazi-kozilek") });
            setup.dev = true;
            setup.board = Path.Combine(root, "content/devtests/25-four-player.txt");
            FabricApp.Instance.StartGame(setup);
            yield return WaitUntil(() => Me != null && Me.hand.Any(c => c.name == "Flame Rift") && Session.State.players.Count == 4
                && Session.State.players.Skip(1).All(p => p.life <= 4), StartupTimeout,
                () => $"four-seat board. Prompt: {Session?.Prompt?.message} | OK: {Session?.Buttons.ok.label}/{Session?.Buttons.ok.enabled}"
                    + $" | request: {Session?.PendingRequest?.kind} {Session?.PendingRequest?.title} {Session?.PendingRequest?.message} | players: {Session?.State?.players.Count}");
            yield return WaitUntil(() => Session.Prompt?.message.StartsWith("Priority:") == true, 8, "Priority");
            var seats = Session.State.players.Select(p => p.id).ToList();
            Assert.AreEqual(Me.id, seats[0]);
            foreach (int id in seats) Assert.IsNotNull(GameObject.Find("Player " + id), "a panel for every seat");
            int startTurn = Session.State.turn;

            // Bolt the third seat, across the table (once Forge marks it playable and the board has settled, as in
            // LoadScenario: a click while the placed cards still fly in is not a cast).
            int bolt = Me.hand.Single(c => c.name == "Lightning Bolt").id;
            yield return WaitUntil(() => Session.HighlightFor(bolt) == CardHighlight.Playable, 10, "Bolt playable");
            yield return new WaitForSecondsRealtime(1.4f);
            ClickCardWidget(bolt);
            yield return WaitUntil(() => Session.Selection.selectablePlayerIds.Contains(seats[2]), 5, "Bolt asks for a target");
            GameObject.Find("Player " + seats[2]).GetComponent<Button>().onClick.Invoke();
            yield return WaitUntil(() =>
            {
                if (Session.Prompt?.payingMana == true && Session.Buttons.ok.enabled) Session.PressOk(); // Auto-pay
                else if (Session.State.stack.Count > 0 && Session.Prompt?.message.StartsWith("Priority:") == true && Session.Buttons.ok.enabled)
                    Session.PressOk();
                return Session.FindPlayer(seats[2])?.lost == true;
            }, 15, "the third seat is out");
            Assert.IsNull(Session.GameOver, "one seat out does not end a four-player game");
            Assert.AreEqual(3, Session.State.players.Count(p => !p.lost));

            // A full round: the two remaining opponents take their turns, the knocked-out seat is skipped.
            var activeSeen = new System.Collections.Generic.HashSet<int>();
            float deadline = Time.realtimeSinceStartup + 120;
            while (!(Session.State.activePlayerId == Me.id && Session.State.turn > startTurn && Session.State.phase.StartsWith("MAIN")))
            {
                Assert.Less(Time.realtimeSinceStartup, deadline, "the round never came back to you");
                Assert.IsNull(Session.FatalError, "fatal: " + Session.FatalError);
                activeSeen.Add(Session.State.activePlayerId);
                if (!AnswerOpenDialog() && Session.Buttons.ok.enabled && Session.PendingRequest == null) Session.PressOk();
                yield return new WaitForSecondsRealtime(0.3f);
            }
            Assert.IsTrue(activeSeen.Contains(seats[1]) && activeSeen.Contains(seats[3]), "both remaining opponents had a turn");
            Assert.IsFalse(activeSeen.Contains(seats[2]), "the knocked-out seat has no turn");
            yield return WaitUntil(() => Session.Prompt?.message.StartsWith("Priority:") == true
                && Me.battlefield.Count(c => c.name == "Mountain" && !c.tapped) == 2, 10, "your main phase, Mountains untapped");

            // Flame Rift: 4 damage to each player. Both opponents at 4 fall together.
            int rift = Me.hand.Single(c => c.name == "Flame Rift").id;
            yield return WaitUntil(() => Session.HighlightFor(rift) == CardHighlight.Playable, 10, "Flame Rift playable");
            yield return new WaitForSecondsRealtime(0.6f);
            ClickCardWidget(rift);
            yield return WaitUntil(() =>
            {
                if (Session.Prompt?.payingMana == true && Session.Buttons.ok.enabled) Session.PressOk();
                else if (Session.State.stack.Count > 0 && Session.Prompt?.message.StartsWith("Priority:") == true && Session.Buttons.ok.enabled)
                    Session.PressOk();
                return Session.GameOver != null;
            }, 20, "the game ends");
            Assert.IsFalse(Session.GameOver.draw);
            Assert.AreEqual(Me.name, Session.GameOver.winner);
            yield return WaitUntil(() => GameObject.Find("Game Over") != null, 10, "the Victory screen shows");
            Assert.IsNull(Session.FatalError, "the game end is not reported as a lost connection");
            yield return Screenshot("25-four-player-victory");
        }

        /// <summary>
        /// The coin toss must not sit over its own answer: while Forge asks (Play / Keep, or with four seats who
        /// starts), every answer button is the first thing under the pointer, during the flip and after it.
        /// </summary>
        [UnityTest, Timeout(240000)]
        public IEnumerator CoinTossLeavesTheAnswerClickable([Values(2, 4)] int seats)
        {
            yield return SetGameViewSize(1920, 1080);
            yield return WaitUntil(() => FabricApp.Instance != null && FabricApp.Instance.IsReady, 10, "App startup");
            string root = MTGFabric.Engine.ForgeServerSettings.FindRoot(Application.dataPath);
            string deck(string n) => Path.Combine(root, "bridge/test-decks/" + n + ".txt");
            FabricApp.Instance.StartGame(MTGFabric.Engine.GameSetup.Commander(deck("green-omnath"),
                Enumerable.Repeat(deck("eldrazi-kozilek"), seats - 1)));
            yield return WaitUntil(() => Me != null && AnswerButtons().Any(), StartupTimeout, "no opening question");
            Debug.Log("[slice] screen " + Screen.width + "x" + Screen.height + ", asked: " + Session.Prompt?.message + " | " + string.Join(", ", AnswerButtons().Select(b => b.name)) + " OK=" + Session.Buttons.ok.label);
            yield return new WaitForSecondsRealtime(0.4f); // mid-flip
            AssertAnswersOnTop("during the coin flip");
            yield return Screenshot("coin-toss-flip");
            yield return new WaitForSecondsRealtime(2f); // landed (and faded, when someone else won)
            AssertAnswersOnTop("after the coin landed");
            yield return Screenshot("coin-toss-landed");
            Session.Concede();
        }

        static System.Collections.Generic.IEnumerable<Button> AnswerButtons() =>
            UnityEngine.Object.FindObjectsByType<Button>(FindObjectsSortMode.None)
                .Where(b => b.isActiveAndEnabled && b.interactable && (b.name.StartsWith("Decision") || b.name.StartsWith("Question") || b.name.StartsWith("Starter")
                    // a docked yes/no question is answered by the action dock's two buttons
                    || ((b.name == "OK" || b.name == "Cancel") && GameObject.Find("Question") != null)));

        void AssertAnswersOnTop(string when)
        {
            // Nor may the coin cover the question's words (it is drawn above the table's views).
            var coin = GameObject.Find("Coin Holder");
            var question = GameObject.Find("Question");
            if (coin != null && question != null && coin.activeInHierarchy && question.activeInHierarchy)
                Assert.IsFalse(WorldRect((RectTransform)coin.transform).Overlaps(WorldRect((RectTransform)question.transform)),
                    $"the coin {WorldRect((RectTransform)coin.transform)} covers the question {WorldRect((RectTransform)question.transform)} {when}");
            var buttons = AnswerButtons().ToList();
            if (coin != null && coin.activeInHierarchy)
                foreach (var b in buttons)
                    Assert.IsFalse(WorldRect((RectTransform)coin.transform).Overlaps(WorldRect((RectTransform)b.transform)), $"the coin covers '{b.name}' {when}");
            Assert.IsNotEmpty(buttons, "no answer on screen " + when + ". Prompt: " + Session.Prompt?.message + " | OK: "
                + Session.Buttons.ok.label + "/" + Session.Buttons.ok.enabled + " | Cancel: " + Session.Buttons.cancel.label + "/" + Session.Buttons.cancel.enabled
                + " | request: " + Session.PendingRequest?.kind + " | buttons: " + string.Join(", ",
                    UnityEngine.Object.FindObjectsByType<Button>(FindObjectsSortMode.None).Where(b => b.isActiveAndEnabled && b.interactable).Select(b => b.name)));
            foreach (var b in buttons)
            {
                var data = new PointerEventData(EventSystem.current)
                    { position = RectTransformUtility.WorldToScreenPoint(null, ((RectTransform)b.transform).TransformPoint(((RectTransform)b.transform).rect.center)) };
                var hits = new System.Collections.Generic.List<RaycastResult>();
                EventSystem.current.RaycastAll(data, hits);
                var top = hits.FirstOrDefault().gameObject;
                Assert.IsTrue(top != null && top.transform.IsChildOf(b.transform),
                    $"'{b.name}' is covered by '{(top == null ? "nothing" : top.name)}' {when}");
            }
        }

        /// <summary>The card inspector opened over any card, on any of four seats or in hand, stays inside the screen.</summary>
        [UnityTest, Timeout(240000)]
        public IEnumerator FourPlayerInspectorStaysOnScreen([Values(1920, 1280, 1440)] int width)
        {
            // 1920x1080 and 1280x720 (the targets, both 16:9) and 1440x900 (16:10: the UI then scales by width).
            int height = width == 1440 ? 900 : width * 9 / 16;
            yield return SetGameViewSize(width, height);
            yield return WaitUntil(() => FabricApp.Instance != null && FabricApp.Instance.IsReady, 10, "App startup");
            string root = MTGFabric.Engine.ForgeServerSettings.FindRoot(Application.dataPath);
            string deck(string n) => Path.Combine(root, "bridge/test-decks/" + n + ".txt");
            var setup = MTGFabric.Engine.GameSetup.Commander(deck("green-omnath"),
                new[] { deck("eldrazi-kozilek"), deck("eldrazi-kozilek"), deck("eldrazi-kozilek") });
            setup.dev = true;
            setup.board = Path.Combine(root, "content/devtests/26-four-player-inspector.txt");
            FabricApp.Instance.StartGame(setup);
            yield return WaitUntil(() => Me != null && Me.hand.Any(c => c.name == "Teferi's Protection") && Session.State.players.Count == 4
                && Session.State.players.All(p => p.battlefield.Count >= 2), StartupTimeout, "four-seat board");
            yield return new WaitForSecondsRealtime(1.4f);
            var canvas = (RectTransform)GameObject.Find("Table").GetComponentInParent<Canvas>().rootCanvas.transform;
            var screen = WorldRect(canvas);
            var cards = Session.State.players.SelectMany(p => p.battlefield).Concat(Me.hand).Select(c => c.id).ToList();
            var problems = new System.Collections.Generic.List<string>();
            foreach (int id in cards)
            {
                var widget = FindCardWidget("Table", id);
                if (widget == null) continue; // grouped into a pile (e.g. lands)
                var data = new PointerEventData(EventSystem.current) { position = RectTransformUtility.WorldToScreenPoint(null, widget.transform.position) };
                ExecuteEvents.Execute(widget, data, ExecuteEvents.pointerEnterHandler);
                yield return null;
                yield return null;
                var preview = GameObject.Find("Hover Preview");
                if (preview != null)
                    foreach (var r in preview.GetComponentsInChildren<RectTransform>().Where(r => r.gameObject.activeInHierarchy && r.rect.width > 1 && r.name != "Shadow"))
                        // (the soft drop shadow may bleed past the edge: it is not content)
                    {
                        var box = WorldRect(r);
                        if (box.xMin < screen.xMin - 1 || box.xMax > screen.xMax + 1 || box.yMin < screen.yMin - 1 || box.yMax > screen.yMax + 1)
                            { problems.Add($"{Session.FindCard(id)?.name}: '{r.name}' {box} outside {screen}"); break; }
                    }
                if (problems.Count == 1 && problems[0].StartsWith(Session.FindCard(id)?.name ?? "?")) yield return Screenshot("inspector-clipped");
                ExecuteEvents.Execute(widget, data, ExecuteEvents.pointerExitHandler);
                yield return null;
            }
            Assert.IsEmpty(problems, string.Join("\n", problems));
        }

        /// <summary>The Game view's size (the screen the UI lays out for); checked, since batch mode may not honour it.</summary>
        static IEnumerator SetGameViewSize(int width, int height)
        {
#if UNITY_EDITOR
            UnityEditor.PlayModeWindow.SetCustomRenderingResolution((uint)width, (uint)height, "MTG Fabric test");
#endif
            yield return null;
            yield return null;
            Debug.Log($"[slice] screen {Screen.width}x{Screen.height} (asked {width}x{height})");
            Assert.AreEqual(width, Screen.width, "screen width");
            Assert.AreEqual(height, Screen.height, "screen height");
        }

        static Rect WorldRect(RectTransform r)
        {
            var c = new Vector3[4];
            r.GetWorldCorners(c);
            return Rect.MinMaxRect(c[0].x, c[0].y, c[2].x, c[2].y);
        }

        /// <summary>Dracogenesis: the Dragon commander is cast from the command zone without paying its mana cost.</summary>
        [UnityTest, Timeout(120000)]
        public IEnumerator DracogenesisCastsTheDragonCommanderForFree()
        {
            yield return LoadScenario("27-dracogenesis-commander");
            yield return WaitUntil(() => Session.Prompt?.message.StartsWith("Priority:") == true
                && Me.command.Any(c => c.name == "The Ur-Dragon"), 10, "Priority with the commander in the command zone");
            int dragon = Me.command.Single(c => c.name == "The Ur-Dragon").id;
            yield return WaitUntil(() => Session.HighlightFor(dragon) == CardHighlight.Playable, 10,
                () => "the commander is not playable: " + Session.HighlightFor(dragon));
            ClickCardWidget(dragon);
            yield return WaitUntil(() => Session.PendingRequest != null || Session.Prompt?.payingMana == true || Session.State.stack.Count > 0, 10,
                () => "clicking the commander did nothing. Prompt: " + Session.Prompt?.message);
            Debug.Log($"[slice] after click: request={Session.PendingRequest?.kind} paying={Session.Prompt?.payingMana} stack={Session.State.stack.Count} dialog={GameObject.Find("Request Dialog")?.activeInHierarchy}");
            Assert.IsNotNull(Session.PendingRequest, "Forge offers the free cast as a choice");
            var dialog = GameObject.Find("Request Dialog");
            Assert.IsTrue(dialog != null && dialog.activeInHierarchy, "the choice is shown");
            var free = dialog.GetComponentsInChildren<Button>().FirstOrDefault(b => b.GetComponentInChildren<TMPro.TextMeshProUGUI>()?.text.Contains("without paying") == true);
            Assert.IsNotNull(free, "the free cast is one of the choices: " + string.Join(" | ",
                dialog.GetComponentsInChildren<TMPro.TextMeshProUGUI>().Select(t => t.text)));
            free.onClick.Invoke();
            yield return null;
            AnswerOpenDialog(); // Done, when the pick needs it
            yield return WaitUntil(() =>
            {
                if (Session.State.stack.Count > 0 && Session.Prompt?.message.StartsWith("Priority:") == true && Session.Buttons.ok.enabled) Session.PressOk();
                return Me.battlefield.Any(c => c.id == dragon);
            }, 15, () => "the Ur-Dragon never resolved. Prompt: " + Session.Prompt?.message + " paying=" + Session.Prompt?.payingMana);
            Assert.AreEqual(1, Me.commanderCasts[dragon.ToString()]);
        }

        IEnumerator StartFreshGame(string myDeck, string aiDeck)
        {
            yield return WaitUntil(() => FabricApp.Instance != null && FabricApp.Instance.IsReady, 10, "FabricApp did not start");
            // StartGame reads the decks immediately, so the variable can be cleared right after.
            Environment.SetEnvironmentVariable("MTGFABRIC_DECKS", $"bridge/test-decks/{myDeck}.txt;bridge/test-decks/{aiDeck}.txt");
            FabricApp.Instance.StartGame();
            Environment.SetEnvironmentVariable("MTGFABRIC_DECKS", null);
            yield return WaitUntil(() => Me != null && Me.name.Contains(myDeck), StartupTimeout,
                () => "No game with " + myDeck + ". " + FabricApp.Instance.Server?.Status + "\n" + FabricApp.Instance.Server?.Tail);
        }

        static bool HasCombatStrip(int cardId) =>
            FindCardWidget("Table", cardId)?.GetComponentsInChildren<Transform>().Any(t => t.name == "Combat") == true;

        // ------------------------------------------------------------------

        /// <summary>If a Forge question is showing, answer it through the dialog's own buttons.</summary>
        static bool AnswerOpenDialog()
        {
            var dialog = GameObject.Find("Request Dialog");
            if (dialog == null || !dialog.activeInHierarchy) return false;
            foreach (string name in new[] { "Button Done", "Button OK", "Button Assign automatically", "Button Split evenly", "Button Use Forge's default" })
            {
                var b = dialog.GetComponentsInChildren<Button>().FirstOrDefault(x => x.name == name && x.interactable);
                if (b != null) { Debug.Log("[slice] dialog: " + name); b.onClick.Invoke(); return true; }
            }
            var options = dialog.transform.GetComponentsInChildren<Transform>().FirstOrDefault(x => x.name == "Options");
            var first = options?.GetComponentsInChildren<Button>().FirstOrDefault(x => x.interactable);
            if (first != null) { Debug.Log("[slice] dialog: first option"); first.onClick.Invoke(); return true; }
            // A pick-N list: select the first row(s), then Done appears enabled next frame.
            var row = dialog.GetComponentsInChildren<Button>().FirstOrDefault(x => x.name.StartsWith("Option"));
            if (row != null) { row.onClick.Invoke(); return true; }
            // A card to pick (a single pick answers on click; several: pick, then Done is enabled next frame).
            var card = dialog.GetComponentsInChildren<CardWidget>().FirstOrDefault(w => w.transform.parent.name != "About");
            if (card != null)
            {
                var data = new PointerEventData(EventSystem.current) { button = PointerEventData.InputButton.Left };
                ExecuteEvents.Execute(card.gameObject, data, ExecuteEvents.pointerClickHandler);
                return true;
            }
            return false;
        }

        /// <summary>Handles Forge's routine prompts like a player would: answer a dialog, make a requested pick, else press OK.</summary>
        bool Proceed()
        {
            if (AnswerOpenDialog() || PickTarget()) return true;
            if (!Session.Buttons.ok.enabled || Session.PendingRequest != null) return false;
            ClickButton(GameObject.Find("Decision OK") != null ? "Decision OK" : "OK");
            return true;
        }

        /// <summary>If Forge is asking for a target, click the first highlighted card or player on the table.</summary>
        bool PickTarget()
        {
            var sel = Session.Selection;
            if (sel.max == 0 || sel.chosenIds.Count >= sel.max) return false;
            int card = sel.selectableCardIds.Where(id => !sel.chosenIds.Contains(id) && FindCardWidget("Table", id) != null).DefaultIfEmpty(-1).First();
            if (card >= 0) { Debug.Log("[slice] target card " + card); ClickCardWidget(card); return true; }
            if (sel.selectablePlayerIds.Count == 0) return false;
            var player = GameObject.Find("Player " + sel.selectablePlayerIds[0])?.GetComponent<Button>();
            Assert.IsNotNull(player, "selectable player is not clickable");
            Debug.Log("[slice] target player " + sel.selectablePlayerIds[0]);
            player.onClick.Invoke();
            return true;
        }

        static void ClickButton(string name)
        {
            var b = GameObject.Find(name)?.GetComponent<Button>();
            Assert.IsNotNull(b, "button " + name);
            if (b.interactable) b.onClick.Invoke();
        }

        static void DragCardOnto(int cardId, int targetCardId)
        {
            var go = FindCardWidget("My Board", cardId);
            var target = FindCardWidget("Table", targetCardId);
            Assert.IsNotNull(go, "blocker widget");
            Assert.IsNotNull(target, "attacker widget");
            var data = new PointerEventData(EventSystem.current) { button = PointerEventData.InputButton.Left };
            ExecuteEvents.Execute(go, data, ExecuteEvents.beginDragHandler);
            data.position = RectTransformUtility.WorldToScreenPoint(null, target.transform.position);
            ExecuteEvents.Execute(go, data, ExecuteEvents.dragHandler);
            data.pointerCurrentRaycast = new RaycastResult { gameObject = target };
            ExecuteEvents.Execute(go, data, ExecuteEvents.endDragHandler);
        }

        static GameObject FindCardWidget(string area, int cardId)
        {
            var root = GameObject.Find(area);
            if (root == null) return null;
            // A card is shown by its own widget, or as part of a pile of identical cards.
            return root.GetComponentsInChildren<Transform>().FirstOrDefault(t => t.gameObject.activeInHierarchy &&
                (t.name == "Card " + cardId || (t.GetComponent<CardWidget>()?.PileIds.Contains(cardId) ?? false)))?.gameObject;
        }

        static void ClickCardWidget(int cardId)
        {
            var go = FindCardWidget("Table", cardId);
            Assert.IsNotNull(go, "card widget " + cardId + " not rendered");
            var data = new PointerEventData(EventSystem.current) { button = PointerEventData.InputButton.Left };
            ExecuteEvents.Execute(go, data, ExecuteEvents.pointerEnterHandler);
            ExecuteEvents.Execute(go, data, ExecuteEvents.pointerClickHandler);
            ExecuteEvents.Execute(go, data, ExecuteEvents.pointerExitHandler);
        }

        static IEnumerator WaitUntil(Func<bool> condition, float seconds, string failMessage) =>
            WaitUntil(condition, seconds, () => failMessage);

        static IEnumerator WaitUntil(Func<bool> condition, float seconds, Func<string> failMessage)
        {
            float end = Time.realtimeSinceStartup + seconds;
            while (!condition())
            {
                if (Time.realtimeSinceStartup > end) Assert.Fail(failMessage());
                yield return null;
            }
        }

        /// <summary>
        /// Feel check: a four-seat Commander game played by pressing the real buttons for a few turns. Logs how long
        /// each click takes to show a change, how long Forge's messages wait in the client, and the game's pace.
        /// Explicit: a measurement, not a pass/fail check.
        /// </summary>
        [UnityTest, Explicit, Timeout(300000)]
        public IEnumerator FeelTimings()
        {
            yield return WaitUntil(() => FabricApp.Instance != null && FabricApp.Instance.IsReady, 10, "App startup");
            string root = MTGFabric.Engine.ForgeServerSettings.FindRoot(Application.dataPath);
            string deck(string n) => Path.Combine(root, "bridge/test-decks/" + n + ".txt");
            FabricApp.Instance.StartGame(MTGFabric.Engine.GameSetup.Commander(deck("green-omnath"),
                new[] { deck("eldrazi-kozilek"), deck("eldrazi-kozilek"), deck("eldrazi-kozilek") }));
            yield return WaitUntil(() => Me != null && Session.State.players.Count == 4, StartupTimeout, "four-seat game");
            MTGFabric.Game.Latency.Reset();
            var acks = new System.Collections.Generic.List<float>();
            float start = Time.realtimeSinceStartup, deadline = start + 200;
            int startTurn = Session.State.turn;
            while (Time.realtimeSinceStartup < deadline && Session.GameOver == null && Session.State.turn < startTurn + 8)
            {
                Assert.IsNull(Session.FatalError, "fatal: " + Session.FatalError);
                var before = Session.State;
                var prompt = Session.Prompt;
                float clicked = Time.realtimeSinceStartup;
                if (!Proceed()) { yield return null; continue; }
                // A click is answered when anything Forge sends changes the screen: a new state or a new question.
                while (ReferenceEquals(Session.State, before) && ReferenceEquals(Session.Prompt, prompt)
                       && Time.realtimeSinceStartup - clicked < 10) yield return null;
                acks.Add(Time.realtimeSinceStartup - clicked);
                yield return new WaitForSecondsRealtime(0.05f);
            }
            acks.Sort();
            float elapsed = Time.realtimeSinceStartup - start;
            int turns = Session.State.turn - startTurn;
            Debug.Log($"[feel] {turns} turns in {elapsed:0.0}s ({(turns == 0 ? 0 : elapsed / turns):0.0}s per turn); " +
                      $"{acks.Count} clicks, median ack {(acks.Count == 0 ? 0 : acks[acks.Count / 2] * 1000):0} ms, " +
                      $"p90 {(acks.Count == 0 ? 0 : acks[acks.Count * 9 / 10] * 1000):0} ms, max {(acks.Count == 0 ? 0 : acks[acks.Count - 1] * 1000):0} ms");
            Debug.Log("[feel] client holds: " + MTGFabric.Game.Latency.Summary()); Debug.Log("[feel] redraw parts: " + MTGFabric.Game.Latency.Sections()); Debug.Log("[feel] hold reasons: " + MTGFabric.Game.Latency.Reasons());
        }

        /// <summary>
        /// Look check for visual passes: a four-seat Commander board at 1920x1080 and 1280x720, saved to
        /// MTGFABRIC_SCREENSHOTS. Explicit only: needs a windowed (non-batch) run to capture.
        /// </summary>
        [UnityTest, Explicit, Timeout(240000)]
        public IEnumerator TableLookScreenshots([Values(1920, 1280)] int width, [Values("26-four-player-inspector", "28-crowded-board")] string board)
        {
            yield return SetGameViewSize(width, width * 9 / 16);
            UiTour.HoldPriority();
            yield return WaitUntil(() => FabricApp.Instance != null && FabricApp.Instance.IsReady, 10, "App startup");
            string root = MTGFabric.Engine.ForgeServerSettings.FindRoot(Application.dataPath);
            string deck(string n) => Path.Combine(root, "bridge/test-decks/" + n + ".txt");
            var setup = MTGFabric.Engine.GameSetup.Commander(deck("green-omnath"),
                new[] { deck("eldrazi-kozilek"), deck("eldrazi-kozilek"), deck("eldrazi-kozilek") });
            setup.dev = true;
            setup.board = Path.Combine(root, "content/devtests/" + board + ".txt");
            FabricApp.Instance.StartGame(setup);
            yield return WaitUntil(() => Me != null && Session.State.players.Count == 4
                && Session.State.players.All(p => p.battlefield.Count >= 1), StartupTimeout, "four-seat board");
            yield return new WaitForSecondsRealtime(2f);
            yield return Screenshot(board + "-" + width);
            if (board != "28-crowded-board") yield break;

            var crowded = Session.State.players.Where(p => p.id != Me.id).OrderByDescending(p => p.battlefield.Count).First();
            foreach (var widget in GameObject.Find("My Board").GetComponentsInChildren<CardWidget>())
                if (widget.transform.parent.name == "Cards") Assert.That(widget.CardHeight / 1.4f, Is.AtLeast(71.99f));
            var seat = GameObject.Find("Opponent " + crowded.id).transform.Find("Board");
            var buttons = seat.GetComponentsInChildren<Button>().Where(b => b.name == "More cards").ToList();
            var seen = new System.Collections.Generic.HashSet<int>();
            foreach (Transform band in seat)
            {
                var viewport = (RectTransform)band.Find("Viewport");
                if (viewport == null) continue;
                var cards = viewport.GetComponentsInChildren<CardWidget>();
                var more = buttons.FirstOrDefault(b => b.transform.parent == band);
                for (int page = 0; page <= cards.Length; page++)
                {
                    foreach (var card in cards)
                    {
                        Assert.That(card.CardHeight / 1.4f, Is.AtLeast(55.99f));
                        Vector2 centre = viewport.InverseTransformPoint(card.transform.position);
                        // Cards lie over each other in a full row, so the next page's first one starts inside this one.
                        float right = ((RectTransform)card.transform).rect.width / 2 - 20;
                        bool visible = viewport.rect.Contains(centre) && viewport.rect.Contains(centre + new Vector2(right, 0));
                        var group = card.GetComponent<CanvasGroup>();
                        Assert.AreEqual(visible, !group || group.blocksRaycasts);
                        Assert.AreEqual(visible, !group || group.alpha > 0);
                        if (!visible) continue;
                        float half = card.CardHeight / 2 - 0.1f;
                        // An upright card takes only its own width of the slot.
                        var reach = new Vector2(card.Card.tapped ? half : half * CardWidget.BaseWidth / CardWidget.BaseHeight, half);
                        Assert.That(viewport.rect.Contains(centre + reach) &&
                            viewport.rect.Contains(centre - reach), Is.True, "Clipped " + card.CardId);
                        seen.UnionWith(card.PileIds);
                    }
                    if (more == null || !more.interactable) break;
                    more.onClick.Invoke();
                    yield return null;
                }
                if (more == null) continue;
                Assert.IsFalse(more.interactable);
                var earlier = band.Find("Earlier cards").GetComponent<Button>();
                for (int page = 0; earlier.interactable && page < cards.Length; page++)
                    earlier.onClick.Invoke();
                Assert.IsFalse(earlier.interactable);
                Assert.IsTrue(more.interactable);
                Assert.IsTrue(viewport.rect.Contains(viewport.InverseTransformPoint(cards[0].transform.position)));
                Assert.IsTrue(cards[0].GetComponent<CanvasGroup>().blocksRaycasts);
            }
            CollectionAssert.AreEquivalent(crowded.battlefield.Select(c => c.id), seen);

            // The look of a decision and of the stack: cast Lightning Bolt, show the target prompt, aim it at an
            // opponent's creature, show the spell on the stack.
            var bolt = Me.hand.FirstOrDefault(c => c.name == "Lightning Bolt");
            if (bolt == null) yield break;
            Session.ClickCard(bolt.id);
            yield return WaitUntil(() => (Session.Prompt?.message ?? "").IndexOf("target", StringComparison.OrdinalIgnoreCase) >= 0, 15, "target prompt");
            yield return new WaitForSecondsRealtime(1f);
            yield return Screenshot(board + "-target-" + width);
            SaveDecisionFixture(board + "-target-" + width);

            // On the real screen: the prompt covers no phase step, hand, stack, button or legal target, and the
            // pointer reaches every phase pip and every legal target on screen while it is up.
            var prompt = (RectTransform)GameObject.Find("Prompt Banner").transform;
            Rect panel = ScreenRect(prompt);
            var phases = (RectTransform)GameObject.Find("Phases").transform;
            foreach (var name in new[] { "Phases", "Turn owner", "Hand", "Actions" })
                Assert.IsFalse(ScreenRect((RectTransform)GameObject.Find(name).transform).Overlaps(panel), "prompt covers " + name);
            int reached = 0;
            foreach (var pip in phases.GetComponentsInChildren<RectTransform>().Where(t => t.name == "Pip"))
            {
                var top = TopHit(ScreenRect(pip).center);
                Assert.IsTrue(top != null && top.transform.IsChildOf(phases), $"pip {pip.parent.name} blocked by {top?.name}");
                reached++;
            }
            Assert.That(reached, Is.GreaterThanOrEqualTo(5));
            var targets = GameObject.Find("Table").GetComponentsInChildren<CardWidget>()
                .Where(w => Session.Selection.selectableCardIds.Contains(w.CardId) && (!w.TryGetComponent<CanvasGroup>(out var g) || g.blocksRaycasts))
                .ToList();
            Assert.That(targets.Count, Is.Positive);
            foreach (var w in targets)
            {
                var r = ScreenRect((RectTransform)w.transform);
                Assert.IsFalse(r.Overlaps(panel), $"prompt covers target {w.CardId}");
                if (r.center.x < 0 || r.center.y < 0 || r.center.x > Screen.width || r.center.y > Screen.height) continue;
                var top = TopHit(r.center);
                Assert.IsTrue(top != null && !top.transform.IsChildOf(prompt), $"target {w.CardId} blocked by {top?.name}");
            }
            if (width != 1920) yield break;
            // Aim the bolt with the pointer, through whatever the pointer finds at the target's centre.
            var victim = crowded.battlefield.First(c => c.IsCreature && targets.Any(w => w.CardId == c.id));
            var aim = TopHit(ScreenRect((RectTransform)targets.First(w => w.CardId == victim.id).transform).center);
            ExecuteEvents.ExecuteHierarchy(aim, new PointerEventData(EventSystem.current) { button = PointerEventData.InputButton.Left },
                ExecuteEvents.pointerClickHandler);
            // Forge took the target: the targeting question is over.
            yield return WaitUntil(() => (Session.Prompt?.message ?? "").IndexOf("Select any target", StringComparison.Ordinal) < 0, 10, "target click reached Forge");
            // The AIs may let it resolve within a frame: show the stack only if it is still there.
            for (float t = 0; t < 3 && Session.State.stack.Count == 0; t += Time.unscaledDeltaTime) yield return null;
            yield return new WaitForSecondsRealtime(0.4f);
            yield return Screenshot(board + "-after-bolt");

        }

        /// <summary>
        /// Look check for the instruction panel and the yes/no box (explicit, windowed): a real table fed the recorded
        /// crowded-board messages, then ordinary, multi-select, long, mandatory, payment and yes/no decisions, each
        /// saved to MTGFABRIC_SCREENSHOTS. Each stays clear of the phase strip, hand and buttons on the real screen.
        /// </summary>
        [UnityTest, Explicit, Timeout(120000)]
        public IEnumerator PromptLook([Values(1920, 1280)] int width)
        {
            yield return SetGameViewSize(width, width * 9 / 16);
            yield return WaitUntil(() => FabricApp.Instance != null && FabricApp.Instance.IsReady, 10, "App startup");
            var lines = File.ReadAllLines(Path.Combine(Application.dataPath, "MTGFabric/Tests/EditMode/Fixtures/crowded-target-prompt.jsonl"))
                .Where(l => l.Length > 0).ToList();
            var listener = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, 0);
            listener.Start();
            var connection = new MTGFabric.Engine.ForgeConnection();
            connection.ConnectAsync("127.0.0.1", ((System.Net.IPEndPoint)listener.LocalEndpoint).Port, 5);
            var server = listener.AcceptTcpClient();
            var toClient = new StreamWriter(server.GetStream(), new System.Text.UTF8Encoding(false)) { AutoFlush = true, NewLine = "\n" };
            var go = new GameObject("Prompt Look", typeof(RectTransform));
            TableScreen table = null;
            // The app's own screen steps aside: popups and questions are drawn on sorting layers over the table, so
            // another canvas on top would hide them.
            var appCanvas = FabricApp.Instance.transform.Find("Canvas").gameObject;
            appCanvas.SetActive(false);
            try
            {
                yield return WaitUntil(() => connection.Status == MTGFabric.Engine.ConnectionStatus.Connected, 5, "loopback");
                var canvas = go.AddComponent<Canvas>();
                canvas.renderMode = RenderMode.ScreenSpaceOverlay;
                var scaler = go.AddComponent<CanvasScaler>();
                scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
                scaler.referenceResolution = new Vector2(1920, 1080);
                go.AddComponent<AspectScaler>();
                go.AddComponent<GraphicRaycaster>();
                var session = new GameSession(connection);
                table = new TableScreen(go.transform, session, () => { }, () => { });
                IEnumerator Show(string shot, params string[] messages)
                {
                    foreach (var m in messages) toClient.WriteLine(m);
                    for (float t = 0; t < 1.2f; t += Time.unscaledDeltaTime) { session.Pump(); table.Tick(); yield return null; }
                    var panel = new[] { "Prompt Banner", "Question" }.Select(n => go.GetComponentsInChildren<RectTransform>()
                        .FirstOrDefault(r => r.name == n && r.gameObject.activeInHierarchy)).FirstOrDefault(r => r != null);
                    Assert.IsNotNull(panel, shot + ": nothing asked");
                    foreach (var name in new[] { "Phases", "Turn owner", "Hand", "Actions" })
                        Assert.IsFalse(ScreenRect((RectTransform)go.GetComponentsInChildren<RectTransform>().First(r => r.name == name))
                            .Overlaps(ScreenRect(panel)), $"{shot}: covers {name}");
                    // Its answers are on top, where the pointer finds them.
                    foreach (var answer in panel.GetComponentsInChildren<Button>())
                    {
                        var top = TopHit(ScreenRect((RectTransform)answer.transform).center);
                        Assert.IsTrue(top != null && top.transform.IsChildOf(answer.transform), $"{shot}: {answer.name} under {top?.name}");
                    }
                    yield return Screenshot(shot + "-" + width);
                }
                // Each staged prompt brings its own source (or none), buttons and selection: nothing carries over.
                string Prompt(string message, bool paying = false, bool bolt = true)
                {
                    var o = new Newtonsoft.Json.Linq.JObject { ["type"] = "prompt", ["playerId"] = 0, ["message"] = message, ["payingMana"] = paying };
                    if (bolt) { o["cardId"] = 705; o["sourceName"] = "Lightning Bolt"; }
                    return o.ToString(Newtonsoft.Json.Formatting.None);
                }
                const string OneOfYours = "{\"type\":\"selection\",\"selectableCardIds\":[757,758,759,760],\"selectablePlayerIds\":[],\"selectableStackIds\":[],\"chosenIds\":[],\"min\":1,\"max\":1}";
                const string NoTargets = "{\"type\":\"selection\",\"selectableCardIds\":[],\"selectablePlayerIds\":[],\"selectableStackIds\":[],\"chosenIds\":[],\"min\":0,\"max\":0}";
                yield return Show("p1-target", lines.ToArray());
                // Legal targets everywhere on the board (both sides' battlefields): the instruction stays
                // docked in the decision column, over no target.
                var anchors = (System.Collections.Generic.Dictionary<int, RectTransform>)typeof(TableScreen).GetField("cardAnchors",
                    System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).GetValue(table);
                var fakes = new System.Collections.Generic.List<GameObject>();
                // ECLIPSE: your board and the whole table above the phase strip (every seat and the open centre).
                foreach (var (area, from) in new[] { ("My Board", 0f), ("Battlefield", 0.6f) })
                {
                    var r = go.GetComponentsInChildren<RectTransform>().First(t => t.name == area);
                    var tint = new GameObject("fake target " + area, typeof(RectTransform), typeof(Image));
                    tint.transform.SetParent(r, false);
                    tint.GetComponent<Image>().color = Color.clear; // only its place counts: a visible tint looks like part of the game in the tour
                    tint.GetComponent<Image>().raycastTarget = false;
                    var rt = (RectTransform)tint.transform;
                    rt.anchorMin = new Vector2(0, from); rt.anchorMax = Vector2.one; rt.offsetMin = rt.offsetMax = Vector2.zero;
                    anchors[90000 + fakes.Count] = rt;
                    session.Selection.selectableCardIds.Add(90000 + fakes.Count);
                    fakes.Add(tint);
                }
                typeof(TableScreen).GetMethod("PlacePrompt", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
                    .Invoke(table, null);
                yield return Show("p7-fallback");
                var line = ScreenRect((RectTransform)go.GetComponentsInChildren<RectTransform>().First(t => t.name == "Prompt Banner"));
                foreach (var fake in fakes)
                    Assert.IsFalse(ScreenRect((RectTransform)fake.transform).Overlaps(line), "fallback covers a target area");
                Assert.That(line.xMin, Is.GreaterThan(ScreenRect((RectTransform)go.GetComponentsInChildren<RectTransform>()
                    .First(t => t.name == "Phases")).xMax), "fallback not beside the phase strip");
                for (int i = 0; i < fakes.Count; i++)
                {
                    anchors.Remove(90000 + i);
                    session.Selection.selectableCardIds.Remove(90000 + i);
                    UnityEngine.Object.Destroy(fakes[i]);
                }
                yield return Show("p2-multi", Prompt("Lightning Bolt (705) - Choose up to three creatures\n\nSelect targets"),
                    "{\"type\":\"buttons\",\"ok\":{\"label\":\"OK\",\"enabled\":true},\"cancel\":{\"label\":\"Cancel\",\"enabled\":true},\"focusOk\":true}",
                    "{\"type\":\"selection\",\"selectableCardIds\":[757,758,759,820,821],\"selectablePlayerIds\":[],\"selectableStackIds\":[],\"chosenIds\":[757],\"min\":0,\"max\":3}");
                const string Long = "Select a creature you control. It deals damage equal to its power to up to one target creature or " +
                    "planeswalker you don't control, then you may return any number of tapped lands you control to their owner's hand, and if you " +
                    "returned three or more this way, draw a card for each of them and then discard two cards at random from your hand.";
                yield return Show("p3-long", Prompt(Long, bolt: false),
                    "{\"type\":\"buttons\",\"ok\":{\"label\":\"OK\",\"enabled\":false},\"cancel\":{\"label\":\"Cancel\",\"enabled\":true},\"focusOk\":false}", OneOfYours);
                {
                    var banner = go.GetComponentsInChildren<RectTransform>().First(r => r.name == "Prompt Banner");
                    StringAssert.Contains("discard two cards at random from your hand.", banner.GetComponentInChildren<TMPro.TextMeshProUGUI>().text, "p3: read whole");
                    Assert.IsFalse(banner.Find("Source frame").gameObject.activeSelf, "p3: art for a source nobody named");
                }
                yield return Show("p4-mandatory", Prompt("Select a creature to sacrifice", bolt: false),
                    "{\"type\":\"buttons\",\"ok\":{\"label\":\"OK\",\"enabled\":false},\"cancel\":{\"label\":\"Cancel\",\"enabled\":false},\"focusOk\":false}", OneOfYours);
                {
                    var banner = go.GetComponentsInChildren<RectTransform>().First(r => r.name == "Prompt Banner");
                    Assert.IsFalse(banner.Find("Source frame").gameObject.activeSelf, "p4: art for a source nobody named");
                    StringAssert.DoesNotContain("chosen", banner.GetComponentInChildren<TMPro.TextMeshProUGUI>().text, "p4: an earlier count");
                }
                yield return Show("p5-payment", Prompt("Pay Mana Cost: {R}", true), NoTargets,
                    "{\"type\":\"buttons\",\"ok\":{\"label\":\"OK\",\"enabled\":false},\"cancel\":{\"label\":\"Cancel\",\"enabled\":true},\"focusOk\":false}");
                yield return Show("p6-question", "{\"type\":\"prompt\",\"playerId\":0,\"message\":\"Sol Ring - Would you like to put this card on the " +
                    "top of its owner's library rather than in the graveyard?\",\"question\":true}",
                    "{\"type\":\"buttons\",\"ok\":{\"label\":\"Top\",\"enabled\":true},\"cancel\":{\"label\":\"Graveyard\",\"enabled\":true},\"focusOk\":true}", NoTargets);
                {
                    // The docked question is answered by the dock, which carries Forge's answers.
                    string Label(string name) => go.GetComponentsInChildren<Button>().First(b => b.name == name).GetComponentInChildren<TMPro.TextMeshProUGUI>().text;
                    Assert.AreEqual("Top of library", Label("OK"));
                    Assert.AreEqual("Graveyard", Label("Cancel"));
                }
            }
            finally
            {
                table?.Dispose(); // its card hover hooks are static: the app's own table must get them back
                appCanvas.SetActive(true);
                UnityEngine.Object.Destroy(go);
                connection.Dispose();
                server.Close();
                listener.Stop();
            }
        }

        static Rect ScreenRect(RectTransform t)
        {
            var c = new Vector3[4];
            t.GetWorldCorners(c);
            Vector2 a = RectTransformUtility.WorldToScreenPoint(null, c[0]), b = RectTransformUtility.WorldToScreenPoint(null, c[2]);
            return Rect.MinMaxRect(Mathf.Min(a.x, b.x), Mathf.Min(a.y, b.y), Mathf.Max(a.x, b.x), Mathf.Max(a.y, b.y));
        }

        /// <summary>What a click at this screen point lands on (the topmost UI element that takes the pointer).</summary>
        static GameObject TopHit(Vector2 point)
        {
            var hits = new System.Collections.Generic.List<RaycastResult>();
            EventSystem.current.RaycastAll(new PointerEventData(EventSystem.current) { position = point }, hits);
            return hits.Count == 0 ? null : hits[0].gameObject;
        }

        /// <summary>
        /// The real Forge messages behind the decision on screen (hello, state, prompt, buttons, selection), one JSON
        /// line each, next to the screenshots: replayed by the EditMode prompt layout tests.
        /// </summary>
        void SaveDecisionFixture(string name)
        {
            string dir = Environment.GetEnvironmentVariable("MTGFABRIC_SCREENSHOTS");
            if (string.IsNullOrEmpty(dir)) return;
            Directory.CreateDirectory(dir);
            var lines = new ServerMessage[] { Session.Hello, Session.State, Session.Prompt, Session.Buttons, Session.Selection }
                .Where(m => m?.Raw != null).Select(m => m.Raw.ToString(Newtonsoft.Json.Formatting.None)).ToList();
            lines.Insert(1, "{\"type\":\"openView\",\"myPlayerIds\":[" + string.Join(",", Session.MyPlayerIds) + "]}");
            File.WriteAllLines(Path.Combine(dir, name + ".jsonl"), lines);
        }

        static IEnumerator Screenshot(string name)
        {
            string dir = Environment.GetEnvironmentVariable("MTGFABRIC_SCREENSHOTS");
            if (string.IsNullOrEmpty(dir)) yield break;
            // Batch mode never reaches the end of a frame (WaitForEndOfFrame would hang the run).
            if (Application.isBatchMode) { yield return MenuTourTest.Shot(name); yield break; }
            yield return new WaitForSecondsRealtime(0.3f);
            // The real mouse may rest over the window: a card preview under it would cover the table in the shot.
            var preview = GameObject.Find("Hover Preview");
            if (preview != null) preview.SetActive(false);
            yield return UiTour.Settle(); // screenshot tour only
            yield return new WaitForEndOfFrame();
            Directory.CreateDirectory(dir);
            var tex = ScreenCapture.CaptureScreenshotAsTexture();
            if (preview != null) preview.SetActive(true);
            File.WriteAllBytes(Path.Combine(dir, name + ".png"), tex.EncodeToPNG());
            UnityEngine.Object.Destroy(tex);
            Debug.Log("[slice] screenshot " + name);
        }
    }
}
