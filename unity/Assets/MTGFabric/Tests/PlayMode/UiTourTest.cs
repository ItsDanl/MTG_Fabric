using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using MTGFabric.App;
using MTGFabric.Game;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace MTGFabric.Tests
{
    /// <summary>
    /// The menu tour (tools/menu-tour.ps1): every line of tools/ui-tour-screens.csv that has Steps is one test, reached
    /// from the start menu like a player would, so one broken page never hides the others. Adding or renaming a screen
    /// only needs that file. Screens that no button leads to (a lobby, a lost connection) are staged in MenuStage.
    /// </summary>
    public class UiTourTest
    {
        static IEnumerable<string> PageNames => UiTour.Menus.Keys;
        MenuStage stage;
        bool? motion; // what the setting was before a film or the speed check turned it off

        [UnityTest, Explicit, Timeout(180000)]
        public IEnumerator Menu([Values(1920, 1280)] int width, [ValueSource(nameof(PageNames))] string page)
        {
#if UNITY_EDITOR
            UnityEditor.PlayModeWindow.SetCustomRenderingResolution((uint)width, (uint)(width * 9 / 16), "MTG Fabric test");
#endif
            for (float t = 0; t < 10 && (FabricApp.Instance == null || !FabricApp.Instance.IsReady); t += Time.unscaledDeltaTime) yield return null;
            Assert.IsTrue(FabricApp.Instance != null && FabricApp.Instance.IsReady, "FabricApp did not start");
            for (int i = 0; i < 10 && Screen.width != width; i++) yield return null; // the new size arrives a frame or two later
            Assert.AreEqual(width, Screen.width, "screen width");
            UiTour.IgnoreMouse();
            stage = new MenuStage();
            FabricApp.Instance.ShowMenu();
            var (steps, expect) = UiTour.Menus[page];
            for (int i = 0; i < steps.Length; i++)
            {
                string step = steps[i], problem = "";
                if (step[0] == '@') yield return stage.Set(step.Substring(1));
                else
                {
                    for (float end = Time.realtimeSinceStartup + 5; (problem = UiTour.Do(step)) != null && Time.realtimeSinceStartup < end;) yield return null;
                    if (problem != null) Assert.Fail($"can't reach it: step {i + 1} of {steps.Length}, {problem}");
                }
                yield return null;
            }
            for (float end = Time.realtimeSinceStartup + 20; !UiTour.Shows(expect) && Time.realtimeSinceStartup < end;) yield return null;
            if (!UiTour.Shows(expect)) Assert.Fail($"can't reach it: \"{expect}\" is not showing. {UiTour.ButtonsHere()}");
            yield return new WaitForSecondsRealtime(1f);
            yield return UiTour.Settle();
            yield return new WaitForEndOfFrame();
            UiTour.Save(page + "-" + width);
            UiTour.Check(page + "-" + width);
        }

        static IEnumerable<string> FilmNames => UiTour.Films.Keys;

        /// <summary>Films (ui-tour.ps1 -Film): one click with normal motion, then every frame for two seconds at 30 a second (eight for "rest-").</summary>
        [UnityTest, Explicit, Timeout(120000)]
        public IEnumerator Film([ValueSource(nameof(FilmNames))] string film)
        {
            int Frames = film.Contains("rest-") ? 240 : 60; // a hall at rest moves slowly
#if UNITY_EDITOR
            UnityEditor.PlayModeWindow.SetCustomRenderingResolution(1280, 720, "MTG Fabric test");
#endif
            for (float t = 0; t < 10 && (FabricApp.Instance == null || !FabricApp.Instance.IsReady); t += Time.unscaledDeltaTime) yield return null;
            Assert.IsTrue(FabricApp.Instance != null && FabricApp.Instance.IsReady, "FabricApp did not start");
            UiTour.IgnoreMouse();
            Assert.AreEqual(30, Time.captureFramerate, "start it with tools/ui-tour.ps1 -Film");
            motion = Preferences.ReducedMotion;
            Preferences.ReducedMotion = film.StartsWith("calm-"); // the same with Reduced motion on
            FabricApp.Instance.ShowMenu();
            var steps = UiTour.Films[film];
            for (int i = 0; i < steps.Length; i++)
            {
                if (i == steps.Length - 1)
                {
                    // The screen before the click is at rest, with its art.
                    for (float end = Time.realtimeSinceStartup + 30; MTGFabric.Cards.CardImages.Loading && Time.realtimeSinceStartup < end;) yield return null;
                    for (int f = 0; f < 60; f++) yield return null;
                    yield return new WaitForEndOfFrame();
                    UiTour.SaveFrame(film, 0);
                    yield return null;
                }
                string problem = "";
                for (float end = Time.realtimeSinceStartup + 10; (problem = UiTour.Do(steps[i])) != null && Time.realtimeSinceStartup < end;) yield return null;
                if (problem != null) Assert.Fail($"can't reach it: step {i + 1} of {steps.Length}, {problem}");
                if (i < steps.Length - 1) for (int f = 0; f < 60; f++) yield return null; // let the way there finish
            }
            // What happens while it still moves ("7:Back to modes"). A click the game doesn't take yet is tried again on every frame.
            var later = new Queue<string>(UiTour.Later(film));
            for (int f = 1; f <= Frames; f++)
            {
                yield return new WaitForEndOfFrame();
                UiTour.SaveFrame(film, f);
                yield return null;
                while (later.Count > 0 && f >= int.Parse(later.Peek().Split(':')[0]))
                {
                    if (UiTour.Do(later.Peek().Split(':')[1]) != null) break;
                    UiTour.Note(film, f, later.Dequeue());
                }
            }
            Assert.IsEmpty(later, "never possible: " + string.Join(", ", later));
        }

        /// <summary>Every picture of the hall is there and loads. Then: how smoothly the hall runs at 3440x1440 (written to the log).</summary>
        [UnityTest, Explicit, Timeout(180000)]
        public IEnumerator HallSpeed([Values(0, 10)] int waitFirst)
        {
#if UNITY_EDITOR
            UnityEditor.PlayModeWindow.SetCustomRenderingResolution(3440, 1440, "MTG Fabric test");
#endif
            for (float t = 0; t < 10 && (FabricApp.Instance == null || !FabricApp.Instance.IsReady); t += Time.unscaledDeltaTime) yield return null;
            UiTour.IgnoreMouse();
            motion = Preferences.ReducedMotion;
            Preferences.ReducedMotion = false;
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = -1;
            if (waitFirst > 0)
            {
                yield return new WaitForSecondsRealtime(waitFirst); // pictures read ahead
                yield return Measure("standing in the hall", null, 3);
            }
            yield return Measure("through the Singleplayer door", "Audience Single Player", 1.5f);
            if (waitFirst > 0) yield return new WaitForSecondsRealtime(2);
            yield return Measure("up to the Commander door", "Mode Commander", 1.5f);
            yield return Measure("back to the doors", "Back to modes", 1.5f);
            yield return Measure("up to the Commander door again", "Mode Commander", 1.5f);
            yield return Measure("back again", "Back to modes", 1.5f);
            foreach (string name in new[] { "entrance-idle", "modes-idle", "modes-commander-way", "modes-overlord-way", "modes-campaign-way", "gate-empty",
                "banner", "banner-play", "banner-decks", "banner-settings", "banner-mark", "banner-rod" }) { Loads(name); Loads(name + "-form"); }
            foreach (string name in new[] { "world", "world-clouds", "world-gems" }) Loads(name);
        }

        /// <summary>How heavy the resting hall is for a graphics card: the time per frame at four sizes. What grows with the size is the card's work.</summary>
        [UnityTest, Explicit, Timeout(120000)]
        public IEnumerator HallWeight([Values(1280, 1920, 3440, 5120)] int width)
        {
#if UNITY_EDITOR
            UnityEditor.PlayModeWindow.SetCustomRenderingResolution((uint)width, (uint)(width == 3440 ? 1440 : width * 9 / 16), "MTG Fabric test");
#endif
            for (float t = 0; t < 10 && (FabricApp.Instance == null || !FabricApp.Instance.IsReady); t += Time.unscaledDeltaTime) yield return null;
            UiTour.IgnoreMouse();
            motion = Preferences.ReducedMotion;
            Preferences.ReducedMotion = false;
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = -1;
            yield return new WaitForSecondsRealtime(8);
            yield return Measure("standing in the hall", null, 4);
            yield return Measure("through the Singleplayer door", "Audience Single Player", 1.5f);
        }

        static void Loads(string name)
        {
            var picture = MTGFabric.UI.Flat.RawTexture("Menu/" + name, TextureWrapMode.Clamp);
            Assert.IsNotNull(picture, "hall picture " + name);
            Debug.Log($"HALL PICTURE {name} {picture.width}x{picture.height}");
            UnityEngine.Object.Destroy(picture);
        }

        static IEnumerator Measure(string what, string click, float seconds)
        {
            string problem = null;
            var clock = System.Diagnostics.Stopwatch.StartNew();
            for (float end = Time.realtimeSinceStartup + 10; click != null && (problem = UiTour.Do(click)) != null && Time.realtimeSinceStartup < end;) yield return null;
            Assert.IsNull(problem, click);
            float clicked = clock.ElapsedMilliseconds;
            var ms = new List<float>();
            for (float end = Time.realtimeSinceStartup + seconds; Time.realtimeSinceStartup < end;)
            {
                yield return null;
                ms.Add(Time.unscaledDeltaTime * 1000);
            }
            int worst = ms.IndexOf(ms.Max());
            ms.Sort();
            ms.RemoveAll(x => x <= 0);
            Debug.Log($"HALL SPEED {Screen.width}x{Screen.height} {what}: {ms.Count} frames, middle {ms[ms.Count / 2]:0.0} ms, slowest 1% {ms[Mathf.Min(ms.Count - 1, ms.Count * 99 / 100)]:0.0} ms, worst {ms[ms.Count - 1]:0.0} ms, over 16.7 ms: {ms.Count(x => x > 16.7f)}, worst is frame {worst}, the click itself took {clicked} ms");
        }

        static GameSession Session() => FabricApp.Instance.Session;

        /// <summary>A match on the crowded four-player board, held on your turn.</summary>
        static IEnumerator CrowdedMatch(int width)
        {
#if UNITY_EDITOR
            UnityEditor.PlayModeWindow.SetCustomRenderingResolution((uint)width, (uint)(width * 9 / 16), "MTG Fabric test");
#endif
            UiTour.HoldPriority();
            UiTour.IgnoreMouse();
            for (float t = 0; t < 10 && (FabricApp.Instance == null || !FabricApp.Instance.IsReady); t += Time.unscaledDeltaTime) yield return null;
            string root = MTGFabric.Engine.ForgeServerSettings.FindRoot(Application.dataPath);
            string Deck(string n) => Path.Combine(root, "bridge/test-decks/" + n + ".txt");
            var setup = MTGFabric.Engine.GameSetup.Commander(Deck("green-omnath"),
                new[] { Deck("eldrazi-kozilek"), Deck("eldrazi-kozilek"), Deck("eldrazi-kozilek") });
            setup.dev = true;
            setup.board = Path.Combine(root, "content/devtests/28-crowded-board.txt");
            FabricApp.Instance.StartGame(setup);
            for (float end = Time.realtimeSinceStartup + 120; Time.realtimeSinceStartup < end && !(Session()?.Me?.battlefield.Count > 5);) yield return null;
            Assert.IsTrue(Session()?.Me?.battlefield.Count > 5, "the board did not load");
            yield return new WaitForSecondsRealtime(2f);
        }

        /// <summary>The choices of "Deck look" as they show in a match: the owl badge and the Astral mat.</summary>
        [UnityTest, Explicit, Timeout(240000)]
        public IEnumerator MatchLook([Values(1920)] int width)
        {
            static object Profile(string name) => typeof(Preferences).GetProperty(name, System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic).GetValue(null);
            var mat = (CommanderBackdropChoice)Profile("BackdropProfile");
            var badge = (CommanderHeroIconChoice)Profile("HeroIconProfile");
            string oldMat = mat.Selected, oldBadge = badge.Selected;
            mat.Equip(CommanderBackdropChoice.Astral);
            badge.TryEquip(CommanderHeroIconChoice.Owl, true);
            try
            {
                yield return CrowdedMatch(width);
                yield return UiTour.Settle();
                yield return new WaitForEndOfFrame();
                UiTour.Save("panel-owl-astral-" + width);
            }
            finally
            {
                mat.Equip(oldMat);
                badge.TryEquip(oldBadge, true);
            }
        }

        /// <summary>The hall and the deck library on a 21:9 screen (3440x1440). The size in the name is only the tour's label.</summary>
        [UnityTest, Explicit, Timeout(180000)]
        public IEnumerator Wide([Values(1920)] int label)
        {
#if UNITY_EDITOR
            UnityEditor.PlayModeWindow.SetCustomRenderingResolution(3440, 1440, "MTG Fabric test");
#endif
            for (float t = 0; t < 10 && (FabricApp.Instance == null || !FabricApp.Instance.IsReady); t += Time.unscaledDeltaTime) yield return null;
            for (int i = 0; i < 10 && Screen.width != 3440; i++) yield return null;
            Assert.AreEqual(3440, Screen.width, "screen width");
            stage = new MenuStage(); // no game to rejoin from the match before
            UiTour.IgnoreMouse();
            foreach (var (name, steps) in new[] { ("wide-play", "Nav Play"), ("wide-solo-modes", "Audience Single Player"), ("wide-commander", "Mode Commander"), ("wide-decks", "Nav Decks") })
            {
                string problem = "";
                for (float end = Time.realtimeSinceStartup + 10; (problem = UiTour.Do(steps)) != null && Time.realtimeSinceStartup < end;) yield return null;
                Assert.IsNull(problem, name);
                yield return new WaitForSecondsRealtime(1f);
                yield return UiTour.Settle();
                yield return new WaitForEndOfFrame();
                UiTour.Save(name + "-" + label);
            }
        }

        /// <summary>What opens over a running game: menus, help, piles, card details, hover card and tooltips.</summary>
        [UnityTest, Explicit, Timeout(240000)]
        public IEnumerator Panels([Values(1920)] int width)
        {
            yield return CrowdedMatch(width);
            IEnumerator Shot(string name)
            {
                yield return new WaitForSecondsRealtime(0.6f);
                yield return UiTour.Settle();
                yield return new WaitForEndOfFrame();
                UiTour.Save(name + "-" + width);
            }
            void Press(string name) { var go = GameObject.Find(name); if (go != null) go.GetComponent<Button>()?.onClick.Invoke(); else Debug.Log("[tour] no button " + name); }
            void Point(GameObject go, bool enter)
            {
                if (go == null) return;
                var data = new UnityEngine.EventSystems.PointerEventData(UnityEngine.EventSystems.EventSystem.current)
                    { position = RectTransformUtility.WorldToScreenPoint(null, go.transform.position) };
                if (enter) UnityEngine.EventSystems.ExecuteEvents.ExecuteHierarchy(go, data, UnityEngine.EventSystems.ExecuteEvents.pointerEnterHandler);
                else UnityEngine.EventSystems.ExecuteEvents.ExecuteHierarchy(go, data, UnityEngine.EventSystems.ExecuteEvents.pointerExitHandler);
            }
            var hand = GameObject.Find("Hand").GetComponentsInChildren<MTGFabric.UI.CardWidget>().FirstOrDefault();
            Point(hand?.gameObject, true);
            yield return Shot("panel-hand-hover");
            Point(hand?.gameObject, false);
            var enemy = UnityEngine.Object.FindObjectsByType<MTGFabric.UI.CardWidget>(FindObjectsSortMode.None)
                .FirstOrDefault(w => Session().State.players.Any(p => p.id != Session().Me.id && p.battlefield.Any(c => c.id == w.CardId)));
            Point(enemy?.gameObject, true);
            yield return Shot("panel-card-preview");
            Point(enemy?.gameObject, false);
            var details = Session().State.players.SelectMany(p => p.battlefield).FirstOrDefault(c => c.name == "Serra Angel");
            if (details != null) MTGFabric.UI.CardWidget.RequestDetails(details);
            yield return Shot("panel-card-details");
            MTGFabric.UI.CardDetails.Close(); // it would cover every later picture
            Press("Settings");
            yield return Shot("panel-gear-menu");
            Press("Yield Options");
            yield return Shot("panel-yield-options");
            Press("Button Done");
            Press("Help");
            yield return Shot("panel-help");
            UnityEngine.Object.FindObjectsByType<Button>(FindObjectsSortMode.None)
                .FirstOrDefault(b => b.name == "Help" && b.GetComponentInChildren<TMPro.TextMeshProUGUI>()?.text != "?")?.onClick.Invoke();
            typeof(FabricApp).GetMethod("OpenGameMenu", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
                .Invoke(FabricApp.Instance, null);
            yield return Shot("panel-escape-menu");
            // The menu outlives the match: left open, it blocks the next test's popups.
            var menu = typeof(FabricApp).GetField("escMenu", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            ((MTGFabric.UI.EscapeMenu)menu.GetValue(FabricApp.Instance)).Close();
        }

        [TearDown]
        public void BackToMenu()
        {
            if (FabricApp.Instance == null) return;
            stage?.Dispose();
            stage = null;
            if (motion != null) Preferences.ReducedMotion = motion.Value;
            motion = null;
            FabricApp.Instance.ShowMenu();
        }
    }

    /// <summary>What the tour's tests share. Nothing here runs unless tools/ui-tour.ps1 started Unity.</summary>
    static class UiTour
    {
        static bool On => Environment.GetEnvironmentVariable("MTGFABRIC_UI_TOUR") == "1";

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Boot()
        {
            if (!On) return;
            // The script gives the tour its own Unity product name, so its settings, decks and saves are not Dan's.
            if (!Application.productName.EndsWith("UI Tour"))
                throw new InvalidOperationException("The screenshot tour needs its own profile: start it with tools/ui-tour.ps1");
            Preferences.ReducedMotion = true; // no drifting effects: two runs of the same code must look the same
            Preferences.AutoPass = true; // the default, back from the last run's HoldPriority
        }

        /// <summary>Name → (steps, what must show at the end), from the lines of tools/ui-tour-screens.csv that have Steps.</summary>
        public static readonly Dictionary<string, (string[] steps, string expect)> Menus = ReadMenus();

        static readonly Dictionary<string, string[]> laterSteps = new Dictionary<string, string[]>();

        /// <summary>Name → steps, the filmed click last, from tools/ui-tour-films.csv.</summary>
        public static readonly Dictionary<string, string[]> Films = ReadFilms();

        static Dictionary<string, string[]> ReadFilms()
        {
            string file = Path.Combine(Application.dataPath, "../../tools/ui-tour-films.csv");
            if (!File.Exists(file)) return new Dictionary<string, string[]>();
            var rows = File.ReadAllLines(file).Skip(1).Where(l => l.Trim().Length > 0).Select(l => l.Split(',')).ToList();
            foreach (var r in rows.Where(r => r.Length > 4 && r[4].Trim().Length > 0)) laterSteps[r[0]] = r[4].Split('>').Select(x => x.Trim()).ToArray();
            return rows
                .ToDictionary(r => r[0], r => (r[2] + ">" + r[3]).Split('>').Select(x => x.Trim()).ToArray());
        }

        static Dictionary<string, (string[], string)> ReadMenus()
        {
            var menus = new Dictionary<string, (string[], string)>();
            string file = Path.Combine(Application.dataPath, "../../tools/ui-tour-screens.csv");
            if (!File.Exists(file)) return menus;
            var rows = File.ReadAllLines(file).Where(l => l.Trim().Length > 0).Select(l => Regex.Matches(l, "(?:^|,)(?:\"((?:[^\"]|\"\")*)\"|([^,]*))")
                .Cast<Match>().Select(m => m.Groups[1].Success ? m.Groups[1].Value.Replace("\"\"", "\"") : m.Groups[2].Value).ToList()).ToList();
            int name = rows[0].IndexOf("Name"), steps = rows[0].IndexOf("Steps"), expect = rows[0].IndexOf("Expect");
            foreach (var row in rows.Skip(1))
                if (row.Count > Math.Max(steps, expect) && row[steps].Length > 0)
                    menus.Add(row[name], (row[steps].Split('>').Select(x => x.Trim()).ToArray(), row[expect]));
            return menus;
        }

        /// <summary>The PC's own mouse may rest over the hidden window: a hover would then change the picture.</summary>
        public static void IgnoreMouse()
        {
            var module = EventSystem.current?.currentInputModule;
            if (On && module != null && !(module.inputOverride is NoMouse)) module.inputOverride = module.gameObject.AddComponent<NoMouse>();
        }

        sealed class NoMouse : BaseInput
        {
            public override Vector2 mousePosition => new Vector2(-5000, -5000);
            public override Vector2 mouseScrollDelta => Vector2.zero;
            public override bool GetMouseButton(int button) => false;
            public override bool GetMouseButtonDown(int button) => false;
            public override bool GetMouseButtonUp(int button) => false;
        }

        // ---- Finding the way: what a step means ---------------------------------------------------------------------

        /// <summary>
        /// One step: a button's name presses it, "~name" points at it, "name/" presses the first button inside that object.
        /// A name may end in * and may offer others: "a|b".
        /// Returns what is wrong, or null when it is done.
        /// </summary>
        public static string Do(string step)
        {
            // The editor remembers its last layout. Only toggle if the requested view is hidden.
            if (step == "View Grid" || step == "View List")
            {
                if (GameObject.Find("Deck Editor") == null) return "deck editor is not open";
                if (GameObject.Find(step == "View Grid" ? "Table" : "Deck list") != null) return null;
                step = "Switch view";
            }
            bool leave = step[0] == '!', point = leave || step[0] == '~'; // ~ points at something, ! stops pointing at it
            var names = (point ? step.Substring(1) : step).Split('|');
            if (point)
            {
                var target = UnityEngine.Object.FindObjectsByType<RectTransform>(FindObjectsSortMode.None).Where(r => names.Any(n => Matches(r.name, n)))
                    .OrderByDescending(r => r.position.y).FirstOrDefault();
                if (target == null) return $"nothing here is called \"{step.Substring(1)}\". {ButtonsHere()}";
                var pointer = new PointerEventData(EventSystem.current) { position = RectTransformUtility.WorldToScreenPoint(null, target.position) };
                if (leave) ExecuteEvents.ExecuteHierarchy(target.gameObject, pointer, ExecuteEvents.pointerExitHandler);
                else ExecuteEvents.ExecuteHierarchy(target.gameObject, pointer, ExecuteEvents.pointerEnterHandler);
                return null;
            }
            var found = step.EndsWith("/") ? GameObject.Find(step.TrimEnd('/'))?.GetComponentsInChildren<Button>().Take(1).ToList() ?? new List<Button>()
                : Buttons().Where(b => names.Any(n => Matches(b.name, n))).ToList();
            var button = found.FirstOrDefault(b => b.IsInteractable() && Reachable(b)) ?? found.FirstOrDefault(b => b.IsInteractable() && InScroll(b));
            if (button != null) { button.onClick.Invoke(); return null; }
            if (found.Count == 0) return $"no button is called \"{step}\". {ButtonsHere()}";
            var blocked = found.FirstOrDefault(b => b.IsInteractable());
            return blocked == null ? $"\"{step}\" is switched off" : $"\"{step}\" is {(OnTop(blocked) is GameObject top ? $"covered by \"{top.name}\"" : "off the screen")}";
        }

        /// <summary>An object with this name, or a visible text that contains it.</summary>
        public static bool Shows(string expect) => string.IsNullOrEmpty(expect) || expect.Split('|').Any(e =>
            UnityEngine.Object.FindObjectsByType<RectTransform>(FindObjectsSortMode.None).Any(r => Matches(r.name, e)) || UnityEngine.Object.FindObjectsByType<TMP_Text>(FindObjectsSortMode.None).Any(t => t.text.IndexOf(e, StringComparison.OrdinalIgnoreCase) >= 0));

        public static string ButtonsHere() => "Buttons here: " + string.Join(", ", Buttons().Where(Reachable).Select(b => b.name).Distinct().Take(25));

        static bool Matches(string name, string wanted) =>
            wanted.EndsWith("*") ? name.StartsWith(wanted.Substring(0, wanted.Length - 1)) : name == wanted;
        static Button[] Buttons() => UnityEngine.Object.FindObjectsByType<Button>(FindObjectsSortMode.None);
        static bool InScroll(Component c) => c.GetComponentInParent<ScrollRect>() != null;

        /// <summary>A click on its middle lands on it: nothing covers it and it is on the screen.</summary>
        static bool Reachable(Button b) => OnTop(b) is GameObject top && top.GetComponentInParent<Button>() == b;

        static GameObject OnTop(Button b)
        {
            var hits = new List<RaycastResult>();
            EventSystem.current.RaycastAll(new PointerEventData(EventSystem.current) { position = OnScreen((RectTransform)b.transform).center }, hits);
            return hits.Count > 0 ? hits[0].gameObject : null;
        }

        static Rect OnScreen(RectTransform r)
        {
            var c = new Vector3[4];
            r.GetWorldCorners(c);
            return Rect.MinMaxRect(c.Min(v => v.x), c.Min(v => v.y), c.Max(v => v.x), c.Max(v => v.y)); // overlay canvas: world = pixels
        }

        // ---- Faults a computer can see -------------------------------------------------------------------------------

        /// <summary>Writes what looks wrong on this screen to faults.txt, for the summary. Hints for a person, never a failed test.</summary>
        public static void Check(string shot)
        {
            string dir = Environment.GetEnvironmentVariable("MTGFABRIC_SCREENSHOTS");
            if (string.IsNullOrEmpty(dir)) return;
            var faults = new List<string>();
            var screen = new Rect(0, 0, Screen.width, Screen.height);
            var usable = Buttons().Where(Reachable).ToList();
            string Label(Component c)
            {
                string said = Regex.Replace(c.GetComponentsInChildren<TMP_Text>().FirstOrDefault()?.text ?? "", "<.*?>|\\s+", " ").Trim();
                return c.name + (said.Length > 0 && said != c.name ? " (" + (said.Length > 40 ? said.Substring(0, 40) + "..." : said) + ")" : "");
            }
            foreach (var text in UnityEngine.Object.FindObjectsByType<TMP_Text>(FindObjectsSortMode.None))
            {
                var box = OnScreen(text.rectTransform);
                if (!Regex.IsMatch(Regex.Replace(text.text ?? "", "<.*?>", ""), "\\p{L}|\\d") || text.color.a < 0.05f || !box.Overlaps(screen) || !Visible(text)) continue;
                if (text.isTextTruncated || (text.overflowMode == TextOverflowModes.Ellipsis && text.isTextOverflowing)) faults.Add("text cut off\t" + Label(text));
                float size = text.fontSize * text.rectTransform.lossyScale.y;
                if (size < Screen.height / 72f) faults.Add($"very small text\t{Label(text)} {size:0} px"); // 15 px at 1080p, 10 px at 720p
                if (!InScroll(text) && text.textInfo.characterCount > 0)
                {
                    var b = text.textBounds;
                    var m = text.rectTransform.localToWorldMatrix;
                    Vector3 lo = m.MultiplyPoint3x4(b.min), hi = m.MultiplyPoint3x4(b.max);
                    if (lo.x < -2 || lo.y < -2 || hi.x > Screen.width + 2 || hi.y > Screen.height + 2) faults.Add("text off the screen\t" + Label(text));
                }
            }
            foreach (var b in usable)
            {
                var r = OnScreen((RectTransform)b.transform);
                if (!InScroll(b) && (r.xMin < -2 || r.yMin < -2 || r.xMax > Screen.width + 2 || r.yMax > Screen.height + 2)) faults.Add("button partly off the screen\t" + Label(b));
            }
            for (int i = 0; i < usable.Count; i++)
                for (int j = i + 1; j < usable.Count; j++)
                {
                    Transform a = usable[i].transform, b = usable[j].transform;
                    if (a.IsChildOf(b) || b.IsChildOf(a) || InScroll(a) != InScroll(b)) continue; // a button on a tile, a list under a bar
                    Rect x = OnScreen((RectTransform)a), y = OnScreen((RectTransform)b);
                    float w = Mathf.Min(x.xMax, y.xMax) - Mathf.Max(x.xMin, y.xMin), h = Mathf.Min(x.yMax, y.yMax) - Mathf.Max(x.yMin, y.yMin);
                    if (w > 4 && h > 4) faults.Add("buttons overlap\t" + Label(a) + " and " + Label(b));
                }
            if (usable.Count == 0) faults.Add("dead end\tno button can be pressed");
            Directory.CreateDirectory(dir);
            File.AppendAllLines(Path.Combine(dir, "faults.txt"), faults.Distinct().Select(f => shot + "\t" + f.Replace('\n', ' ')));
        }

        /// <summary>Drawn at all: no faded-out group above it, and not behind an open popup or its dark backdrop.</summary>
        static bool Visible(TMP_Text text)
        {
            float alpha = 1;
            foreach (var g in text.GetComponentsInParent<CanvasGroup>()) alpha *= g.alpha;
            if (alpha < 0.05f) return false;
            var hits = new List<RaycastResult>();
            EventSystem.current.RaycastAll(new PointerEventData(EventSystem.current) { position = OnScreen(text.rectTransform).center }, hits);
            if (hits.Count == 0) return true;
            // Whatever takes the mouse there covers the text, unless it is drawn before it (the text's own button or page).
            var top = hits[0];
            if (text.transform.IsChildOf(top.gameObject.transform) || top.gameObject.transform.IsChildOf(text.transform)) return true;
            return top.sortingOrder == text.canvas.sortingOrder ? top.depth <= text.depth : top.sortingOrder < text.canvas.sortingOrder;
        }

        /// <summary>The game waits on your turn instead of passing: the AIs' turns are dice, so no two runs would match.</summary>
        public static void HoldPriority() { if (On) Preferences.AutoPass = false; }

        /// <summary>Waits until the screen stops changing (card art arrived, panels landed), at most 10 seconds.</summary>
        public static IEnumerator Settle()
        {
            if (!On) yield break;
            // Pictures first: the first run after a cache was emptied downloads them.
            for (float end = Time.realtimeSinceStartup + 60; MTGFabric.Cards.CardImages.Loading && Time.realtimeSinceStartup < end;) yield return null;
            byte[] before = null;
            int same = 0; // a count or a card can still change after one quiet moment: ask for three in a row
            for (float end = Time.realtimeSinceStartup + 20; Time.realtimeSinceStartup < end;)
            {
                yield return new WaitForEndOfFrame();
                var tex = ScreenCapture.CaptureScreenshotAsTexture();
                byte[] now = tex.GetRawTextureData();
                UnityEngine.Object.Destroy(tex);
                if (before != null && now.SequenceEqual(before) && !MTGFabric.Cards.CardImages.Loading) { if (++same == 3) yield break; }
                else same = 0;
                before = now;
                yield return new WaitForSecondsRealtime(0.4f);
            }
            Debug.Log("[tour] the screen was still changing after 20 seconds" + (MTGFabric.Cards.CardImages.Loading ? ", card pictures still loading" : ""));
        }

        public static string[] Later(string film) => laterSteps.TryGetValue(film, out string[] steps) ? steps : new string[0];

        /// <summary>At which frame something in a film's "Then" really happened.</summary>
        public static void Note(string film, int frame, string step) =>
            File.AppendAllText(Path.Combine(Environment.GetEnvironmentVariable("MTGFABRIC_SCREENSHOTS"), film, "then.txt"), $"f{frame:000} {step}\n");

        public static void SaveFrame(string film, int frame)
        {
            string dir = Path.Combine(Environment.GetEnvironmentVariable("MTGFABRIC_SCREENSHOTS"), film);
            Directory.CreateDirectory(dir);
            var tex = ScreenCapture.CaptureScreenshotAsTexture();
            File.WriteAllBytes(Path.Combine(dir, $"f{frame:000}.jpg"), tex.EncodeToJPG(90));
            UnityEngine.Object.Destroy(tex);
        }

        /// <summary>Call at the end of a frame.</summary>
        public static void Save(string name)
        {
            string dir = Environment.GetEnvironmentVariable("MTGFABRIC_SCREENSHOTS");
            if (string.IsNullOrEmpty(dir)) return;
            Directory.CreateDirectory(dir);
            var tex = ScreenCapture.CaptureScreenshotAsTexture();
            File.WriteAllBytes(Path.Combine(dir, name + ".png"), tex.EncodeToPNG());
            UnityEngine.Object.Destroy(tex);
        }
    }
}
