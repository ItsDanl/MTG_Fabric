using System;
using System.Collections;
using System.IO;
using System.Linq;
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
        public void ForgetLeftGame() => FabricApp.Instance?.ForgetLeftGame();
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
            Assert.IsTrue(Me.battlefield.First(c => c.id == picked).tapped, "Sakura-Tribe Elder puts the land onto the battlefield tapped");
            yield return null;
            Assert.IsFalse(GameObject.Find("Card Picker")?.activeInHierarchy ?? false, "picker closes when Forge stops asking");
            Assert.IsEmpty(Me.library, "library cards are hidden again after the search");

            // The sacrificed Elder is in the graveyard: open it from the player bar, then close it.
            var elder = Me.graveyard.FirstOrDefault(c => c.name == "Sakura-Tribe Elder");
            Assert.IsNotNull(elder, "Sakura-Tribe Elder should be in the graveyard");
            GameObject.Find("Graveyard " + Me.id).GetComponent<Button>().onClick.Invoke();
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
            yield return StartFreshGame("test-library-search", "green-omnath");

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

        /// <summary>The start menu lists decks and starts a real game with the selected ones.</summary>
        [UnityTest, Timeout(300000)]
        public IEnumerator StartsAGameFromTheMenu()
        {
            yield return WaitUntil(() => FabricApp.Instance != null && FabricApp.Instance.IsReady, 10, "FabricApp did not start");
            FabricApp.Instance.ShowMenu();
            yield return null;
            Assert.IsTrue(GameObject.Find("Menu") != null, "menu is shown");
            Assert.IsNotNull(GameObject.Find("Deck green-omnath"), "repo test decks are listed");
            GameObject.Find("Deck green-omnath").GetComponent<Button>().onClick.Invoke();
            GameObject.Find("Button 3 opponents").GetComponent<Button>().onClick.Invoke();
            yield return Screenshot("00-menu");
            GameObject.Find("Start game").GetComponent<Button>().onClick.Invoke();
            yield return WaitUntil(() => Me != null && Me.name.Contains("green-omnath") && Session.State.players.Count == 4,
                StartupTimeout, () => "no 4-player game from the menu. " + FabricApp.Instance.Server?.Tail);
            // Let a few turns pass so every board has permanents, then look at the 4-player table.
            float until = Time.realtimeSinceStartup + 60;
            while (Time.realtimeSinceStartup < until && Session.GameOver == null)
            {
                Proceed();
                yield return new WaitForSecondsRealtime(0.3f);
            }
            yield return Screenshot("09-four-players");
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
            StringAssert.Contains(Icons.Crown + "</color> +2", GameObject.Find("Player " + Me.id).GetComponent<TMPro.TextMeshProUGUI>().text);

            // Concede (Forge's own): the game ends and the Victory / Defeat screen shows.
            Session.Concede();
            yield return WaitUntil(() => Session.GameOver != null, 30, "conceding did not end the game");
            yield return new WaitForSecondsRealtime(1.5f);
            Assert.IsNotNull(GameObject.Find("Game Over"), "the game-over screen shows");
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
            ClickButton("OK");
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

        static IEnumerator Screenshot(string name)
        {
            string dir = Environment.GetEnvironmentVariable("MTGFABRIC_SCREENSHOTS");
            if (string.IsNullOrEmpty(dir)) yield break;
            yield return new WaitForSecondsRealtime(0.3f);
            yield return new WaitForEndOfFrame();
            Directory.CreateDirectory(dir);
            var tex = ScreenCapture.CaptureScreenshotAsTexture();
            File.WriteAllBytes(Path.Combine(dir, name + ".png"), tex.EncodeToPNG());
            UnityEngine.Object.Destroy(tex);
            Debug.Log("[slice] screenshot " + name);
        }
    }
}
