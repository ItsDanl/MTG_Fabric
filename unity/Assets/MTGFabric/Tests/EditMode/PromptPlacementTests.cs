using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Text;
using MTGFabric.Cards;
using MTGFabric.Engine;
using MTGFabric.Game;
using MTGFabric.Protocol;
using MTGFabric.UI;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace MTGFabric.Tests
{
    /// <summary>
    /// The table's instruction panel and yes/no question box must never cover the phase strip, the hand, the stack
    /// pile or spotlight, the buttons or a legal target, and only move: Forge's choices pass through unchanged.
    /// Replays the real Forge messages of the M2.1d crowded four-seat board at its "Select any target" moment
    /// (recorded by VerticalSliceTest.TableLookScreenshots) over a loopback socket into a real table.
    /// </summary>
    public sealed class PromptPlacementTests
    {
        const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;

        static List<string> Fixture() => File.ReadAllLines(Path.Combine(Application.dataPath,
            "MTGFabric/Tests/EditMode/Fixtures/crowded-target-prompt.jsonl")).Where(l => l.Length > 0).ToList();

        static string Replace(List<string> lines, string type, string json)
        {
            int i = lines.FindIndex(l => (string)JObject.Parse(l)["type"] == type);
            string old = lines[i];
            lines[i] = json;
            return old;
        }

        /// <summary>
        /// The app's canvas scaler gives every 16:9 window the same 1920 x 1080 layout units (FabricApp.BuildCanvas,
        /// AspectScaler); the window's pixels scale them. Both sizes are laid out as the app lays them out.
        /// </summary>
        [TestCase(1280, 720)]
        [TestCase(1920, 1080)]
        public void CrowdedTargetPromptClearsProtectedZones(int width, int height)
        {
            using (var t = new Table(width, height))
            {
                t.Feed(Fixture());
                Assert.AreEqual("Select any target", t.Session.Prompt.message.Split('\n').Last());
                var panel = t.Bounds(t.Find("Prompt Banner"));
                Assert.IsTrue(t.Find("Prompt Banner").gameObject.activeInHierarchy, "prompt not shown");
                var view = t.Bounds(t.Root);
                Assert.That(panel.xMin >= view.xMin && panel.yMin >= view.yMin && panel.xMax <= view.xMax && panel.yMax <= view.yMax,
                    $"prompt {panel} off screen {view}");
                var zones = t.ProtectedZones(out int targets);
                Assert.That(targets, Is.GreaterThan(10), "the crowded board's targets were not laid out");
                var hit = zones.Where(z => z.Value.Overlaps(panel)).Select(z => z.Key).ToList();
                Assert.IsEmpty(hit, $"prompt {panel} covers: " + string.Join(", ", hit));
                // It stays on your side of the table (or just over the seam), not out over the opponents' boards.
                var phases = zones["phase strip"];
                Assert.That(panel.yMax, Is.LessThanOrEqualTo(phases.yMax + 120), $"prompt {panel} far over the phase strip {phases}");
                // It takes no clicks: whatever is under it stays playable.
                Assert.IsFalse(t.Find("Prompt Banner").GetComponent<UnityEngine.UI.Image>().raycastTarget);
            }
        }

        /// <summary>
        /// ECLIPSE (Dan's choice): in four-player Commander the three opponents sit on equal mats in a straight row, in
        /// Forge's seat order, above your full-width mat, with matched outer edges and nothing under the stack rail.
        /// No mat covers the phase strip, your hand or the buttons; every seat has a visible mat.
        /// </summary>
        [TestCase(1280, 720)]
        [TestCase(1920, 1080)]
        public void FourPlayerCommanderSeatsThreeEqualMatsAboveYours(int width, int height)
        {
            using (var t = new Table(width, height))
            {
                t.Feed(Fixture());
                var seats = new[] { "Opponent 1", "Opponent 2", "Opponent 3" }.Select(n => t.Bounds(t.Find(n))).ToArray();
                var mine = t.Bounds(t.Find("My Board"));
                var field = t.Bounds(t.Find("Battlefield"));
                for (int i = 0; i < 3; i++)
                {
                    Assert.That(seats[i].width, Is.EqualTo(seats[0].width).Within(1f), $"seat {i} width");
                    Assert.That(seats[i].yMin, Is.EqualTo(seats[0].yMin).Within(1f), $"seat {i} not in the row");
                    Assert.That(seats[i].yMax, Is.EqualTo(seats[0].yMax).Within(1f));
                    Assert.That(seats[i].yMin, Is.GreaterThan(mine.yMax), $"seat {i} {seats[i]} over your mat {mine}");
                    if (i > 0) Assert.That(seats[i].xMin, Is.GreaterThan(seats[i - 1].xMax), $"seats {i - 1} and {i} overlap");
                }
                // Forge's seat order, left to right, and the row's outer edges are your mat's.
                Assert.That(seats[0].xMin, Is.EqualTo(mine.xMin).Within(2f), "left edges");
                Assert.That(seats[2].xMax, Is.EqualTo(mine.xMax).Within(2f), "right edges");
                Assert.That(mine.xMax, Is.LessThanOrEqualTo(field.xMax + 1), "under the stack rail");
                Assert.That(mine.width, Is.GreaterThan(field.width - 10), "your mat is not full width");
                var zones = t.ProtectedZones(out _);
                foreach (var name in new[] { "phase strip", "turn badge", "hand", "buttons" })
                    foreach (var seat in seats.Append(mine))
                        Assert.IsFalse(seat.Overlaps(zones[name]), $"seat {seat} covers the {name} {zones[name]}");
                if (zones.TryGetValue("Stack", out var stack))
                    foreach (var seat in seats.Append(mine)) Assert.IsFalse(seat.Overlaps(stack), "a mat under the stack");
                Assert.IsFalse(t.Find("Seam").gameObject.activeInHierarchy, "the old gold seam line");
                // Every player keeps a visible mat (the Eclipse mat for stock seats), not a see-through zone.
                var eclipseMat = typeof(CommanderTableSurface).GetProperty("EclipseMat", BindingFlags.NonPublic | BindingFlags.Static).GetValue(null);
                foreach (var seat in new[] { "Opponent 1", "Opponent 2", "Opponent 3", "My Board/Mat" })
                {
                    var mat = t.Root.GetComponentsInChildren<RectTransform>(true)
                        .First(r => seat.Contains("/") ? r.name == "Mat" && r.parent.name == "My Board" : r.name == seat)
                        .GetComponent<UnityEngine.UI.Image>();
                    Assert.IsTrue(mat.isActiveAndEnabled && mat.color.a > 0.99f && mat.sprite != null, seat + " has no visible mat");
                    Assert.AreSame(eclipseMat, mat.sprite, seat);
                }
                // Your lands and creatures don't overlap: each row's cards stay in their own band.
                var cards = (Dictionary<int, RectTransform>)typeof(TableScreen).GetField("cardAnchors", Private).GetValue(t.Screen);
                var me = t.Session.Me;
                var lands = me.battlefield.Where(c => c.IsLand).Select(c => cards.TryGetValue(c.id, out var a) ? a : null)
                    .Where(a => a != null && a.gameObject.activeInHierarchy).Select(t.Bounds).ToList();
                var others = me.battlefield.Where(c => !c.IsLand).Select(c => cards.TryGetValue(c.id, out var a) ? a : null)
                    .Where(a => a != null && a.gameObject.activeInHierarchy).Select(t.Bounds).ToList();
                Assert.That(lands, Is.Not.Empty);
                foreach (var l in lands) foreach (var o in others)
                    Assert.IsFalse(Rect.MinMaxRect(l.xMin + 2, l.yMin + 2, l.xMax - 2, l.yMax - 2).Overlaps(o), $"land {l} under {o}");
            }
        }

        /// <summary>
        /// DECISION COLUMN: however tight the board (here both sides' battlefields are all targets), the instruction
        /// docks in the right rail over the action buttons: it covers no target and no control, its text stays whole,
        /// and it takes no clicks. There is no placement search and no compact fallback any more.
        /// </summary>
        [TestCase(1280, 720)]
        [TestCase(1920, 1080)]
        public void TightBoardKeepsThePromptDockedInTheDecisionColumn(int width, int height)
        {
            using (var t = new Table(width, height))
            {
                t.Feed(Fixture());
                Rect strip = t.Bounds(t.Find("Phases")), field = t.Bounds(t.Find("Battlefield"));
                var above = new GameObject("above the strip", typeof(RectTransform)).GetComponent<RectTransform>();
                above.SetParent(t.Root, false);
                above.anchorMin = above.anchorMax = above.pivot = Vector2.zero;
                above.anchoredPosition = new Vector2(field.xMin, strip.yMax + 1) - t.Root.rect.min;
                above.sizeDelta = new Vector2(field.width, field.yMax - strip.yMax - 1);
                var fakes = t.TargetsOver(t.Find("My Board"), above);
                Object.DestroyImmediate(above.gameObject);
                t.Place();
                var banner = t.Find("Prompt Banner");
                var panel = t.Bounds(banner);
                var zones = t.ProtectedZones(out _);
                foreach (var f in fakes) zones["target area " + f.name] = t.Bounds(f);
                var hit = zones.Where(z => z.Value.Overlaps(panel)).Select(z => z.Key).ToList();
                Assert.IsEmpty(hit, $"prompt {panel} covers: " + string.Join(", ", hit));
                var view = t.Bounds(t.Root);
                Assert.That(panel.xMax, Is.EqualTo(view.xMax - 12).Within(2), "not docked on the right rail");
                Assert.That(panel.yMin, Is.GreaterThanOrEqualTo(zones["buttons"].yMax), "not over the action buttons");
                var text = banner.GetComponentInChildren<TMPro.TextMeshProUGUI>();
                StringAssert.Contains("Select any target", text.text);
                Assert.IsFalse(text.isTextOverflowing, "prompt text cut off");
                Assert.IsFalse(banner.GetComponent<UnityEngine.UI.Image>().raycastTarget, "takes clicks");
            }
        }

        // ---- Source attribution: the card a question or prompt shows is the one Forge names, never a guess. ----

        const string YesNo = "{\"type\":\"buttons\",\"ok\":{\"label\":\"Yes\",\"enabled\":true},\"cancel\":{\"label\":\"No\",\"enabled\":true},\"focusOk\":true}";
        const string NoTargets = "{\"type\":\"selection\",\"selectableCardIds\":[],\"selectablePlayerIds\":[],\"selectableStackIds\":[],\"chosenIds\":[],\"min\":0,\"max\":0}";

        static string Ask(string message, int? cardId = null, bool question = true)
        {
            var o = new JObject { ["type"] = "prompt", ["playerId"] = 0, ["message"] = message };
            if (cardId.HasValue) o["cardId"] = cardId.Value;
            if (question) o["question"] = true;
            return o.ToString(Newtonsoft.Json.Formatting.None);
        }

        /// <summary>The card shown beside the question now on screen (its Forge id), -1 for none.</summary>
        static int QuestionCard(Table t)
        {
            var box = t.Find("Question");
            Assert.IsTrue(box.gameObject.activeInHierarchy, "no question shown");
            var about = box.Find("About");
            if (about == null) return -1;
            var card = about.GetComponentsInChildren<Transform>(true).FirstOrDefault(c => c.name.StartsWith("Card "));
            return card == null ? -1 : int.Parse(card.name.Substring(5)); // the picture of the card the text names
        }

        /// <summary>
        /// Dan's report: a question showed a different card from the ability asking. Forge's "may" questions often
        /// name no card, and the box then showed your commander for any of them (Omnath beside a Sol Ring question).
        /// </summary>
        [Test]
        public void QuestionWithoutForgeCardShowsNoOtherCard()
        {
            using (var t = new Table(1920, 1080))
            {
                var lines = Fixture();
                lines.AddRange(new[] { Ask("Sol Ring - Would you like to put this card on the top of its owner's library rather than in the graveyard?"), YesNo, NoTargets });
                t.Feed(lines);
                Assert.AreEqual(-1, QuestionCard(t), "a card Forge didn't name");
            }
        }

        [Test]
        public void QuestionShowsForgesCardAndFollowsConsecutiveQuestions()
        {
            using (var t = new Table(1920, 1080))
            {
                var lines = Fixture();
                lines.AddRange(new[] { Ask("Use Sol Ring's ability?", 829), YesNo, NoTargets });
                t.Feed(lines);
                Assert.AreEqual(829, QuestionCard(t));
                // The next trigger, from another source: the box shows that one, not the first.
                t.Feed(new[] { Ask("Use Arcane Signet's ability?", 830), YesNo });
                Assert.AreEqual(830, QuestionCard(t));
                // A source Forge names but this player can't see (not in any zone shown): no card, not a stale one.
                t.Feed(new[] { Ask("Use this ability?", 99999), YesNo });
                Assert.AreEqual(-1, QuestionCard(t));
            }
        }

        [Test]
        public void CommanderQuestionShowsOnlyTheCommanderItNames()
        {
            const string Rule = " If a commander would be put into its owner's graveyard or exile from anywhere, that player may put it into the command zone instead.";
            using (var t = new Table(1920, 1080))
            {
                var lines = Fixture();
                lines.AddRange(new[] { Ask("Apply replacement effect of Omnath, Locus of Mana to Omnath, Locus of Mana?" + Rule), YesNo, NoTargets });
                t.Feed(lines);
                Assert.AreEqual(100, QuestionCard(t));
                t.Feed(new[] { Ask("Apply replacement effect of Kozilek, the Great Distortion to Kozilek, the Great Distortion?" + Rule), YesNo });
                Assert.AreEqual(-1, QuestionCard(t), "not your commander: no card");
            }
        }

        /// <summary>The prompt's art is its source (Forge's card), never the target being chosen; a missing source shows none.</summary>
        [Test]
        public void PromptArtIsTheSourceNotTheTarget()
        {
            using (var t = new Table(1920, 1080))
            {
                var lines = Fixture();
                Replace(lines, "prompt", Ask("Sol Ring (829) - Destroy target creature\n\nSelect target creature", 829, false));
                t.Feed(lines);
                var key = typeof(TableScreen).GetField("promptArtKey", Private);
                StringAssert.StartsWith("Sol Ring|", (string)key.GetValue(t.Screen));
                StringAssert.Contains("Sol Ring", t.Find("Prompt Banner").GetComponentInChildren<TMPro.TextMeshProUGUI>().text);
                t.Feed(new[] { Ask("Select target creature", 99999, false) });
                Assert.IsNull(key.GetValue(t.Screen), "art for a source nobody named");
            }
        }

        /// <summary>
        /// A long instruction is shortened in the panel with a visible note that the rest is on hover, and the hover
        /// tooltip has all of it; the counts under it stay whole and readable.
        /// </summary>
        [Test]
        public void ShortenedPromptSaysHowToReadAll()
        {
            const string Long = "Select a creature you control. It deals damage equal to its power to up to one target creature or " +
                "planeswalker you don't control, then you may return any number of tapped lands you control to their owner's hand, and if you " +
                "returned three or more this way, draw a card for each of them and then discard two cards at random from your hand.";
            var lines = Fixture();
            Replace(lines, "prompt", Ask(Long, 829, false));
            Replace(lines, "selection", "{\"type\":\"selection\",\"selectableCardIds\":[757,758,759],\"selectablePlayerIds\":[],\"selectableStackIds\":[],\"chosenIds\":[757],\"min\":0,\"max\":2}");
            using (var t = new Table(1280, 720))
            {
                t.Feed(lines);
                string whole = t.Find("Prompt Banner").GetComponentInChildren<TMPro.TextMeshProUGUI>().text;
                StringAssert.Contains("discard two cards at random from your hand.", whole, "a long question is read whole");
                StringAssert.DoesNotContain("hover for full text", whole);
                // Only one longer than the whole column is shortened.
                t.Feed(new[] { Ask(string.Join(" ", Enumerable.Repeat(Long, 5)), 829, false) });
                var banner = t.Find("Prompt Banner");
                var text = banner.GetComponentInChildren<TMPro.TextMeshProUGUI>().text;
                StringAssert.Contains("hover for full text", text);
                StringAssert.Contains("up to 2", text);
                StringAssert.Contains("1 chosen", text);
                StringAssert.Contains("Sol Ring", text);
                var surface = banner.GetComponent<UnityEngine.UI.Image>();
                Assert.IsTrue(surface.raycastTarget, "no hover");
                var tip = banner.GetComponent<Tooltip>();
                Assert.IsNotNull(tip);
                StringAssert.Contains("discard two cards at random from your hand.", tip.Text);
                StringAssert.Contains("Select a creature you control.", tip.Text);
            }
        }

        /// <summary>The client only moves and dresses the prompt: Forge's targets, buttons and answers are unchanged.</summary>
        [Test]
        public void TargetChoicesPassThroughUnchanged()
        {
            var lines = Fixture();
            var forge = JObject.Parse(lines.First(l => l.Contains("\"type\":\"selection\"")));
            using (var t = new Table(1920, 1080))
            {
                t.Feed(lines);
                var sel = t.Session.Selection;
                CollectionAssert.AreEqual(forge["selectableCardIds"].ToObject<int[]>(), sel.selectableCardIds);
                CollectionAssert.AreEqual(forge["selectablePlayerIds"].ToObject<int[]>(), sel.selectablePlayerIds);
                Assert.AreEqual((int)forge["min"], sel.min);
                Assert.AreEqual((int)forge["max"], sel.max);
                // Not optional here (Forge: OK off, Cancel on): the client shows exactly that.
                Assert.IsFalse(t.Button("OK").interactable);
                Assert.IsTrue(t.Button("Cancel").interactable);
                Assert.AreEqual("Cancel", t.Button("Cancel").GetComponentInChildren<TMPro.TextMeshProUGUI>().text);
                // A legal target clicked sends that very target, and Cancel sends Forge's cancel.
                int target = sel.selectableCardIds[sel.selectableCardIds.Count / 2];
                typeof(TableScreen).GetMethod("ClickCard", Private, null, new[] { typeof(CardState) }, null)
                    .Invoke(t.Screen, new object[] { t.Session.FindCard(target) });
                t.Button("Cancel").onClick.Invoke();
                var sent = t.Sent(2);
                Assert.AreEqual("selectCard", (string)sent[0]["action"]);
                Assert.AreEqual(target, (int)sent[0]["cardId"]);
                Assert.AreEqual("cancel", (string)sent[1]["action"]);
            }
            // A mandatory choice (Cancel off in Forge) stays mandatory.
            Replace(lines, "buttons", "{\"type\":\"buttons\",\"ok\":{\"label\":\"OK\",\"enabled\":false},\"cancel\":{\"label\":\"Cancel\",\"enabled\":false},\"focusOk\":false}");
            using (var t = new Table(1920, 1080))
            {
                t.Feed(lines);
                Assert.IsFalse(t.Button("OK").interactable);
                Assert.IsFalse(t.Button("Cancel").interactable);
            }
        }

        /// <summary>
        /// A yes/no question docks in the decision column (clear of the phase strip, hand, stack and buttons); the
        /// action buttons answer it with Forge's answers in Forge's order, each sending Forge's own answer.
        /// </summary>
        [TestCase(true)]
        [TestCase(false)]
        public void QuestionBoxKeepsForgeAnswersAndClearsProtectedZones(bool focusOk)
        {
            var lines = Fixture();
            Replace(lines, "prompt", "{\"type\":\"prompt\",\"playerId\":0,\"message\":\"Sol Ring - Would you like to put this card " +
                "on the top of its owner's library rather than in the graveyard? This is a long question that has to wrap " +
                "over more than one line to be read in full.\",\"question\":true}");
            Replace(lines, "buttons", "{\"type\":\"buttons\",\"ok\":{\"label\":\"Top\",\"enabled\":true},\"cancel\":{\"label\":\"Graveyard\",\"enabled\":true},\"focusOk\":" +
                (focusOk ? "true" : "false") + "}");
            Replace(lines, "selection", "{\"type\":\"selection\",\"selectableCardIds\":[],\"selectablePlayerIds\":[],\"selectableStackIds\":[],\"chosenIds\":[],\"min\":0,\"max\":0}");
            using (var t = new Table(1280, 720))
            {
                t.Feed(lines);
                var box = t.Find("Question");
                Assert.IsTrue(box.gameObject.activeInHierarchy, "question not shown");
                Assert.IsFalse(t.Find("Prompt Banner").gameObject.activeInHierarchy, "instruction shown twice");
                // DECISION COLUMN: the question docks over the action buttons, which carry Forge's answers in Forge's
                // order (no second pair of buttons in the box); each sends Forge's own answer.
                Assert.IsFalse(box.GetComponentsInChildren<UnityEngine.UI.Button>(true).Any(), "answers twice");
                var panel = t.Bounds(box);
                var hit = t.ProtectedZones(out _).Where(z => z.Value.Overlaps(panel)).Select(z => z.Key).ToList();
                Assert.IsEmpty(hit, $"question {panel} covers: " + string.Join(", ", hit));
                Assert.That(panel.yMin, Is.GreaterThanOrEqualTo(t.Bounds(t.Find("Actions")).yMax), "not over the action buttons");
                Assert.AreEqual("Top", Label(t.Button("OK")));
                Assert.AreEqual("Graveyard", Label(t.Button("Cancel")));
                Assert.IsTrue(t.Button("OK").interactable && t.Button("Cancel").interactable);
                Assert.IsTrue((bool)typeof(TableScreen).GetField("goldActionPaint", Private).GetValue(t.Screen), "the answer isn't lit");
                t.Button("OK").onClick.Invoke();
                t.Button("Cancel").onClick.Invoke();
                var sent = t.Sent(2);
                Assert.AreEqual("ok", (string)sent[0]["action"]);
                Assert.AreEqual("cancel", (string)sent[1]["action"]);
                // Once the question is over the dock has its own words and style back.
                var after = Fixture();
                t.Feed(after.Where(l => l.Contains("\"type\":\"prompt\"") || l.Contains("\"type\":\"buttons\"") || l.Contains("\"type\":\"selection\"")));
                Assert.IsFalse(t.Find("Question").gameObject.activeInHierarchy, "question still up");
                Assert.AreEqual("Cancel", Label(t.Button("Cancel")));
                // ...exactly as a table that never had the question shows them.
                using (var plain = new Table(1280, 720))
                {
                    plain.Feed(Fixture());
                    Assert.AreEqual(Label(plain.Button("OK")), Label(t.Button("OK")));
                    var gold = typeof(TableScreen).GetField("goldActionPaint", Private);
                    Assert.AreEqual(gold.GetValue(plain.Screen), gold.GetValue(t.Screen), "dock style not restored");
                }
            }

            string Label(UnityEngine.UI.Button b) => b.GetComponentInChildren<TMPro.TextMeshProUGUI>().text;
        }

        /// <summary>A real table in a fixed-size canvas, fed over a loopback socket the way Forge feeds it.</summary>
        sealed class Table : IDisposable
        {
            public readonly GameSession Session;
            public readonly TableScreen Screen;
            public readonly RectTransform Root;
            readonly ForgeConnection connection = new ForgeConnection();
            readonly TcpListener listener = new TcpListener(IPAddress.Loopback, 0);
            readonly TcpClient server;
            readonly StreamReader fromClient;
            readonly StreamWriter toClient;
            readonly HashSet<GameObject> before;
            readonly List<GameObject> made = new List<GameObject>();
            readonly GameObject canvasGo;
            static readonly Vector3[] Corners = new Vector3[4];

            public Table(int width, int height)
            {
                LogAssert.ignoreFailingMessages = true; // card art and sounds can't load in the editor
                before = new HashSet<GameObject>(Roots());
                made.AddRange(EditModeSingletons());
                listener.Start();
                connection.ConnectAsync("127.0.0.1", ((IPEndPoint)listener.LocalEndpoint).Port, 5);
                server = listener.AcceptTcpClient();
                var stream = server.GetStream();
                stream.ReadTimeout = 5000;
                fromClient = new StreamReader(stream, new UTF8Encoding(false));
                toClient = new StreamWriter(stream, new UTF8Encoding(false)) { AutoFlush = true, NewLine = "\n" };
                for (int i = 0; i < 200 && connection.Status != ConnectionStatus.Connected; i++) System.Threading.Thread.Sleep(10);
                Assert.AreEqual(ConnectionStatus.Connected, connection.Status);

                canvasGo = new GameObject("Prompt Test Canvas", typeof(RectTransform));
                var canvas = canvasGo.AddComponent<Canvas>();
                canvas.renderMode = RenderMode.WorldSpace;
                var rt = (RectTransform)canvasGo.transform;
                rt.sizeDelta = new Vector2(1920, 1080 * (16f / 9f) / ((float)width / height));
                rt.localScale = Vector3.one * (width / 1920f);
                Session = new GameSession(connection);
                Screen = new TableScreen(canvasGo.transform, Session, () => { }, () => { });
                Root = (RectTransform)canvasGo.transform.Find("Table");
            }

            /// <summary>Sends Forge's lines, lets the table draw them, then a frame's layout and Tick.</summary>
            public void Feed(IEnumerable<string> lines)
            {
                foreach (var line in lines)
                {
                    toClient.WriteLine(line);
                    for (int i = 0; i < 500 && connection.Incoming.IsEmpty; i++) System.Threading.Thread.Sleep(2);
                    for (int i = 0; i < 20 && Session.HasUnread; i++) Session.Pump();
                }
                Assert.IsFalse(Session.HasUnread, "fixture not fully applied");
                Canvas.ForceUpdateCanvases();
                Screen.Tick(); // the next frame: places the prompt with the settled layout
                Canvas.ForceUpdateCanvases();
            }

            /// <summary>Extra legal targets (Forge's ids are below 90000) laid over <paramref name="areas"/>.</summary>
            public List<RectTransform> TargetsOver(params RectTransform[] areas)
            {
                var cards = (Dictionary<int, RectTransform>)typeof(TableScreen).GetField("cardAnchors", Private).GetValue(Screen);
                var made = new List<RectTransform>();
                foreach (var area in areas)
                {
                    var r = Bounds(area);
                    var fake = new GameObject("fake target " + (90000 + made.Count), typeof(RectTransform)).GetComponent<RectTransform>();
                    fake.SetParent(Root, false);
                    fake.anchorMin = fake.anchorMax = fake.pivot = Vector2.zero;
                    fake.anchoredPosition = r.min - Root.rect.min;
                    fake.sizeDelta = r.size;
                    cards[90000 + made.Count] = fake;
                    Session.Selection.selectableCardIds.Add(90000 + made.Count);
                    made.Add(fake);
                }
                return made;
            }

            public void RemoveTargets(List<RectTransform> fakes)
            {
                var cards = (Dictionary<int, RectTransform>)typeof(TableScreen).GetField("cardAnchors", Private).GetValue(Screen);
                for (int i = 0; i < fakes.Count; i++)
                {
                    cards.Remove(90000 + i);
                    Session.Selection.selectableCardIds.Remove(90000 + i);
                    Object.DestroyImmediate(fakes[i].gameObject);
                }
            }

            /// <summary>Places the prompt again (as the next frame does after a redraw).</summary>
            public void Place()
            {
                typeof(TableScreen).GetMethod("PlacePrompt", Private).Invoke(Screen, null);
                Canvas.ForceUpdateCanvases();
            }

            /// <summary>The next client → Forge actions (skipping the settings the client sends on joining).</summary>
            public List<JObject> Sent(int count)
            {
                var actions = new List<JObject>();
                while (actions.Count < count)
                {
                    var o = JObject.Parse(fromClient.ReadLine());
                    string a = (string)o["action"];
                    if (a == "selectCard" || a == "selectPlayer" || a == "ok" || a == "cancel" || a == "selectStackItem") actions.Add(o);
                }
                return actions;
            }

            // Redraws can't destroy in Edit mode: old copies stay, hidden. The shown one is the one on screen.
            public RectTransform Find(string name) => Root.GetComponentsInChildren<RectTransform>(true)
                .Where(t => t.name == name).OrderBy(t => t.gameObject.activeInHierarchy ? 0 : 1).First();
            public UnityEngine.UI.Button Button(string name) => Root.GetComponentsInChildren<UnityEngine.UI.Button>(true)
                .Where(b => b.name == name).OrderBy(b => b.gameObject.activeInHierarchy ? 0 : 1).First();

            public Dictionary<string, Rect> ProtectedZones(out int targets)
            {
                var zones = new Dictionary<string, Rect>
                {
                    ["phase strip"] = Bounds(Find("Phases")),
                    ["turn badge"] = Bounds(Find("Turn owner")),
                    ["hand"] = Bounds((RectTransform)Root.Find("Centre/Hand")), // yours, not an opponent's hand backs
                    ["buttons"] = Bounds(Find("Actions")),
                };
                foreach (var name in new[] { "Stack", "Stack Spotlight Holder" })
                    if (Find(name).gameObject.activeInHierarchy) zones[name] = Bounds(Find(name));
                var cards = (Dictionary<int, RectTransform>)typeof(TableScreen).GetField("cardAnchors", Private).GetValue(Screen);
                var players = (Dictionary<int, RectTransform>)typeof(TableScreen).GetField("playerAnchors", Private).GetValue(Screen);
                var visible = typeof(TableScreen).GetMethod("VisibleAnchor", Private, null, new[] { typeof(RectTransform) }, null);
                targets = 0;
                foreach (int id in Session.Selection.selectableCardIds)
                    if (cards.TryGetValue(id, out var a) && visible.Invoke(Screen, new object[] { a }) is RectTransform shown && shown.gameObject.activeInHierarchy)
                    { zones["target card " + id] = Bounds(shown); targets++; }
                foreach (int id in Session.Selection.selectablePlayerIds)
                    if (players.TryGetValue(id, out var p) && p != null && p.gameObject.activeInHierarchy)
                    { zones["target player " + id] = Bounds(p); targets++; }
                return zones;
            }

            public Rect Bounds(RectTransform item)
            {
                item.GetWorldCorners(Corners);
                Vector2 low = Root.InverseTransformPoint(Corners[0]), high = low;
                for (int i = 1; i < 4; i++)
                {
                    Vector2 c = Root.InverseTransformPoint(Corners[i]);
                    low = Vector2.Min(low, c);
                    high = Vector2.Max(high, c);
                }
                return Rect.MinMaxRect(low.x, low.y, high.x, high.y);
            }

            public void Dispose()
            {
                Screen?.Dispose(); // static card hover hooks
                Object.DestroyImmediate(canvasGo);
                connection.Dispose();
                server?.Close();
                listener.Stop();
                foreach (var go in made) if (go != null) Object.DestroyImmediate(go);
                foreach (var go in Roots()) if (go != null && !before.Contains(go)) Object.DestroyImmediate(go);
                LogAssert.ignoreFailingMessages = false;
            }

            /// <summary>Instances the app keeps across scenes (DontDestroyOnLoad works only in Play mode): made here.</summary>
            static IEnumerable<GameObject> EditModeSingletons()
            {
                foreach (var type in new[] { typeof(CardImages), typeof(CardData) })
                {
                    var field = type.GetField("instance", BindingFlags.Static | BindingFlags.NonPublic);
                    if (field == null || field.GetValue(null) as Object) continue;
                    var go = new GameObject(type.Name);
                    var component = go.AddComponent(type);
                    // Awake doesn't run in Edit mode: an empty cache folder, and pictures from that cache only (no downloads).
                    string empty = Path.Combine(Path.GetTempPath(), "mtgfabric-prompt-test-" + type.Name);
                    Directory.CreateDirectory(empty);
                    type.GetField("folder", Private).SetValue(component, empty);
                    type.GetField("fetchPolicy", Private)?.SetValue(component, new CardImagesFetchPolicy(true, "1"));
                    field.SetValue(null, component);
                    yield return go;
                }
                var voices = (AudioSource[])typeof(Sfx).GetField("voices", BindingFlags.Static | BindingFlags.NonPublic).GetValue(null);
                if (!voices[0])
                {
                    var go = new GameObject("Sfx");
                    for (int i = 0; i < voices.Length; i++) voices[i] = go.AddComponent<AudioSource>();
                    yield return go;
                }
            }

            static List<GameObject> Roots() => Object.FindObjectsByType<GameObject>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                .Where(g => g.transform.parent == null).ToList();
        }
    }

    /// <summary>The placement rule itself, on plain rectangles.</summary>
    public sealed class PromptPlacementRuleTests
    {
        static readonly Rect View = new Rect(-960, -540, 1920, 1080);
        static readonly Vector2 Size = new Vector2(400, 60);
        static readonly Vector2 Home = new Vector2(0, 20);

        [Test]
        public void TakesHomeWhenClear()
        {
            var r = PromptPlacement.Place(View, Size, Home, new List<Rect>(), new List<Rect>());
            Assert.AreEqual(PromptPlacement.SlotAt(Home, Size), r);
        }

        [Test]
        public void NeverCoversHardZonesAndAvoidsTargets()
        {
            var hard = new List<Rect> { new Rect(-300, 30, 600, 60), new Rect(-960, -540, 1920, 330) };
            var soft = new List<Rect> { new Rect(-260, -60, 520, 90) };
            var r = PromptPlacement.Place(View, Size, Home, hard, soft);
            Assert.IsTrue(PromptPlacement.Clear(r, hard));
            Assert.IsTrue(PromptPlacement.Clear(r, soft));
        }

        [Test]
        public void WithNoClearSlotHidesTheLeastTargetAndStillNoHardZone()
        {
            var hard = new List<Rect> { new Rect(-960, -540, 1920, 500) };
            var soft = new List<Rect> { new Rect(-960, -40, 1920, 580), new Rect(-960, -40, 960, 580) };
            var r = PromptPlacement.Place(View, Size, Home, hard, soft);
            Assert.IsTrue(PromptPlacement.Clear(r, hard));
            Assert.That(r.xMin, Is.GreaterThanOrEqualTo(-8), "hides one target layer where it could hide two");
        }

        [Test]
        public void PrefersYourSideAndEmptyTable()
        {
            var hard = new List<Rect> { new Rect(-300, 30, 600, 60) };
            var cards = new List<Rect> { new Rect(-400, -200, 800, 200), // your board right under the strip
                new Rect(-960, 98, 1920, 300) }; // the opponents' boards over it
            var r = PromptPlacement.Place(View, Size, Home, hard, new List<Rect>(), null, cards);
            Assert.IsTrue(PromptPlacement.Clear(r, cards));
            Assert.That(r.yMax, Is.LessThanOrEqualTo(Home.y), "went over the opponents instead of beside your cards");
        }

        [Test]
        public void SaysWhenNoSlotShowsEveryTargetAndTheReservedLineFits()
        {
            var hard = new List<Rect> { new Rect(-300, -31, 600, 62) }; // the phase strip on the seam
            var soft = new List<Rect> { new Rect(-960, 27, 1920, 513), new Rect(-960, -540, 1920, 513) }; // both boards
            PromptPlacement.Place(View, Size, Home, hard, soft, null, null, out bool clear);
            Assert.IsFalse(clear);
            var seam = Rect.MinMaxRect(308, -27, 952, 27);
            Assert.IsTrue(PromptPlacement.Reserve(seam, new Vector2(360, 50), hard, soft, out var line));
            Assert.AreEqual(seam.xMin, line.xMin);
            Assert.IsTrue(PromptPlacement.Clear(line, new List<Rect>()) && !line.Overlaps(hard[0]) && !line.Overlaps(soft[0]) && !line.Overlaps(soft[1]));
            Assert.IsFalse(PromptPlacement.Reserve(seam, new Vector2(360, 60), hard, soft, out _), "taller than the seam");
            Assert.IsFalse(PromptPlacement.Reserve(seam, new Vector2(360, 40), hard, new List<Rect> { new Rect(400, -10, 50, 20) }, out _),
                "a target in the seam");
            PromptPlacement.Place(View, Size, Home, hard, new List<Rect>(), null, null, out clear);
            Assert.IsTrue(clear);
        }

        [Test]
        public void KeepsItsPlaceWhileItStaysClear()
        {
            var kept = PromptPlacement.SlotAt(new Vector2(300, -100), Size);
            Assert.AreEqual(kept, PromptPlacement.Place(View, Size, Home, new List<Rect>(), new List<Rect>(), kept));
            var blocked = new List<Rect> { kept };
            Assert.AreNotEqual(kept, PromptPlacement.Place(View, Size, Home, new List<Rect>(), blocked, kept));
        }
    }
}
