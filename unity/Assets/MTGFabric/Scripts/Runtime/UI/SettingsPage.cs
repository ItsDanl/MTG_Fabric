using System;
using System.Collections.Generic;
using MTGFabric.Game;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace MTGFabric.UI
{
    /// <summary>
    /// Shared menu and in-game settings: one sheet with a tab per subject, and a search across all of them.
    /// Changes are saved with <see cref="Preferences"/>.
    /// The Commander tabletop, volume and display settings update immediately.
    /// </summary>
    public sealed class SettingsPage
    {
        public const string PersonalizationTitle = "DECK APPEARANCE";
        public const string PersonalizationNote = "Card sleeves and playmats: Decks > open a deck > Sleeve.";
        public const string PersonalizationAliases = "appearance personalize cosmetics commander deck editor library sleeve card back playmat tabletop backdrop hero badge icon owl avatar compass tideweave emberglass moonveil stone astral";

        readonly RectTransform list;
        readonly ScrollRect scroll;
        readonly TMP_InputField search;
        readonly Button clearSearch;
        readonly SettingsSearch<GameObject> index = new();
        readonly List<Action> resetRows = new();
        readonly HashSet<GameObject> nothingToReset = new(); // these rows are only shown to a search
        readonly SettingsReset reset = new(v => Preferences.Volume = v, v => Preferences.Fullscreen = v,
            v => Preferences.FrameLimit = v, v => Preferences.ShowFps = v, PlayerPrefs.Save,
            speed => Preferences.OpponentSpeed = speed, () => Preferences.Yields,
            (autoPass, afterCast, stops) =>
            {
                Preferences.AutoPass = autoPass;
                Preferences.PassAfterCast = afterCast;
                Preferences.Yields = stops;
            });
        GameObject noMatches;

        /// <summary>
        /// The game being played, when Settings is opened from inside a game: changes to passing, auto-pass and the
        /// opponent pause apply to it straight away (they are saved for later games either way).
        /// </summary>
        public GameSession Live;

        /// <summary>Developer mode was switched (the menu shows or hides the Test table).</summary>
        public event Action DevModeChanged;

        public const string Gameplay = "Gameplay", Display = "Display", Sound = "Sound", Online = "Online", System = "System";
        static readonly string[] Tabs = { Gameplay, Display, Sound, Online, System };
        const float Pad = 48, RowHeight = 58;

        readonly Dictionary<string, Button> tabs = new();
        readonly Dictionary<GameObject, string> tabOf = new(); // which tab a row is on; none = found by search only
        string tab = Gameplay, drawing;

        /// <param name="sheet">The slab it is laid out on.</param>
        public SettingsPage(RectTransform sheet)
        {
            var head = Flat.Title(sheet, "Settings", 46, TextAlignmentOptions.MidlineLeft, "Settings title");
            Ui.Anchor(head.rectTransform, 0, 1, 1, 1);
            head.rectTransform.offsetMin = new Vector2(Pad, -98);
            head.rectTransform.offsetMax = new Vector2(-Pad, -34);

            // Keep the input outside the scrolling rows: async status changes and preference
            // redraws must not take the caret, lose a partial query, or trigger gameplay keys.
            var bar = Ui.Anchor(Ui.Rect(sheet, "Settings search bar"), 1, 1, 1, 1);
            bar.offsetMin = new Vector2(-Pad - 440, -92);
            bar.offsetMax = new Vector2(-Pad, -40);
            search = MenuScreen.Input(bar, "Search settings", false);
            search.name = "Search settings";
            search.characterLimit = 100;
            search.richText = false;
            search.textComponent.richText = false;
            search.textComponent.fontSize = ((TMP_Text)search.placeholder).fontSize = 21;
            Ui.Stretch((RectTransform)search.transform);
            clearSearch = Flat.Quiet(bar, "Clear", () => search.text = "", "Clear settings search");
            clearSearch.GetComponentInChildren<TextMeshProUGUI>().fontSize = 18;
            var clear = Ui.Anchor((RectTransform)clearSearch.transform, 1, 0, 1, 1);
            clear.offsetMin = new Vector2(-84, 7);
            clear.offsetMax = new Vector2(-7, -7);

            float x = Pad;
            foreach (string name in Tabs)
            {
                string open = name;
                var b = Craft.Tab(sheet, name, 25, () => OpenTab(open), "Tab " + name);
                float width = Mathf.Ceil(b.GetComponentInChildren<TextMeshProUGUI>().GetPreferredValues(name).x);
                var rt = Ui.Anchor((RectTransform)b.transform, 0, 1, 0, 1);
                rt.offsetMin = new Vector2(x, -176);
                rt.offsetMax = new Vector2(x + width, -124);
                x += width + 44;
                tabs[name] = b;
            }
            var line = Ui.Panel(sheet, "Page Rule", Flat.Raised, false).rectTransform;
            Ui.Anchor(line, 0, 1, 1, 1);
            line.offsetMin = new Vector2(Pad, -179);
            line.offsetMax = new Vector2(-Pad, -177);
            line.SetSiblingIndex(tabs[Gameplay].transform.GetSiblingIndex()); // under the current tab's own mark

            list = Ui.ScrollList(sheet, "Settings", out scroll);
            scroll.scrollSensitivity = Ui.ScrollSpeed;
            var view = (RectTransform)list.parent;
            Ui.Stretch(view, Pad, 2, Pad - 24, 190);
            Craft.FadeEnd(scroll, 34);
            view.GetComponent<Image>().color = Color.clear;
            var col = list.GetComponent<VerticalLayoutGroup>();
            col.spacing = 0;
            col.padding = new RectOffset(0, 24, 0, 36);
            col.childForceExpandHeight = false;
            search.onValueChanged.AddListener(_ =>
            {
                if (reset.Pending.HasValue) { reset.Cancel(); RefreshResetRows(); }
                ApplySearch();
                ToTop();
            });
        }

        void ToTop()
        {
            scroll.StopMovement();
            list.anchoredPosition = Vector2.zero;
        }

        /// <summary>Opens one tab (and leaves the search).</summary>
        public void OpenTab(string name)
        {
            tab = name;
            if (reset.Pending.HasValue) { reset.Cancel(); RefreshResetRows(); }
            if (search.text.Length > 0) search.text = ""; // applies itself
            else ApplySearch();
            ToTop();
        }

        /// <summary>Shows the current tab's rows, or whatever matches the search on any tab.</summary>
        void ApplySearch()
        {
            bool searching = !string.IsNullOrWhiteSpace(search.text);
            clearSearch.interactable = search.text.Length != 0;
            clearSearch.gameObject.SetActive(clearSearch.interactable);
            foreach (var t in tabs) Craft.SetTab(t.Value, !searching && t.Key == tab);
            bool found = index.Apply(search.text, (view, show) =>
                view.SetActive(searching ? show : tabOf.TryGetValue(view, out string on) && on == tab && !nothingToReset.Contains(view)));
            if (noMatches != null) noMatches.SetActive(searching && !found);
        }

        public void Redraw()
        {
            // Opening the page or changing another setting never carries an old confirmation forward.
            reset.Cancel();
            Draw();
        }

        void Draw()
        {
            index.Clear();
            resetRows.Clear();
            nothingToReset.Clear();
            tabOf.Clear();
            Ui.Clear(list);

            drawing = Gameplay;
            Section("Opponents");
            Segments("Pause after each opponent action", Preferences.SpeedNames, Preferences.OpponentSpeed,
                i => { Preferences.OpponentSpeed = i; Live?.SetPacing(Preferences.ReadTimeMs); }, "speed pacing delay");
            // The in-game panel applies individual choices immediately. Bulk restores are
            // menu-only, including the confirmation recheck, so they cannot change a live yield.
            if (Live == null)
                ResetRow(SettingsReset.Section.Opponents, "opponents",
                    $"Pause: {Preferences.SpeedNames[Preferences.DefaultOpponentSpeed]}.",
                    () => Live == null && Preferences.OpponentSpeed != Preferences.DefaultOpponentSpeed,
                    "opponent action pause speed pacing delay");

            Section("Passing");
            Switch("Pass automatically when I have nothing to do", Preferences.AutoPass,
                x => { Preferences.AutoPass = x; Live?.SetAutoPass(x); Redraw(); }, "autopass auto-pass");
            Switch("Pass right after I cast a spell", Preferences.PassAfterCast,
                x => { Preferences.PassAfterCast = x; Live?.SetPassAfterCast(x); Redraw(); }, "", "Hold Ctrl to keep priority");
            Note("When passing to the end of the turn or resolving the whole stack, stop if:");
            var y = Preferences.Yields;
            void Yield(string label, bool on, Action<bool> set) =>
                Switch(label, on, x => { set(x); Preferences.Yields = y; Live?.SetYieldOptions(y); Redraw(); }, "yield interrupts");
            Yield("An opponent casts a spell", y.opponentSpell, x => y.opponentSpell = x);
            Yield("Creatures attack you", y.attackers, x => y.attackers = x);
            Yield("Something targets you or your permanents", y.targeting, x => y.targeting = x);
            Yield("A board wipe is cast", y.massRemoval, x => y.massRemoval = x);
            Yield("Cards are revealed", y.reveal, x => y.reveal = x);
            Yield("Any ability triggers", y.triggers, x => y.triggers = x);
            if (Live == null)
                ResetRow(SettingsReset.Section.Passing, "passing",
                    "Both kinds of passing on. Stop for opposing spells, attacks on you, targets and board wipes.",
                    () => Live == null && SettingsReset.PassingChanged(Preferences.AutoPass, Preferences.PassAfterCast, Preferences.Yields),
                    "auto-pass autopass after cast priority yield interrupts stops");

            drawing = Display;
            Section("Display", true);
            Segments("Window", new[] { "Window", "Full screen" }, Preferences.Fullscreen ? 1 : 0,
                i => Preferences.Fullscreen = i == 1, "fullscreen windowed");
            Segments("Frame rate limit", Preferences.FrameLimitNames, Preferences.FrameLimit,
                i => Preferences.FrameLimit = i, "fps cap framerate performance");
            Switch("Show frames per second", Preferences.ShowFps,
                x => { Preferences.ShowFps = x; Redraw(); }, "fps counter diagnostics performance");
            Switch("Reduced motion", Preferences.ReducedMotion,
                x => { Preferences.ReducedMotion = x; Redraw(); }, "accessibility animations screen shake", "No shaking, sparks or drifting effects");
            Switch("Show other players' sleeves and badges", Preferences.ShowOpponentCosmetics,
                on => { Preferences.ShowOpponentCosmetics = on; Redraw(); }, "opponent sleeve seat badge shared appearance visibility");
            ResetRow(SettingsReset.Section.Display, "display",
                $"{(Preferences.DefaultFullscreen ? "Full screen" : "Windowed")}, {Preferences.FrameLimitNames[Preferences.DefaultFrameLimit]} limit, "
                + $"frame counter {(Preferences.DefaultShowFps ? "on" : "off")}.",
                () => Preferences.Fullscreen != Preferences.DefaultFullscreen || Preferences.FrameLimit != Preferences.DefaultFrameLimit
                    || Preferences.ShowFps != Preferences.DefaultShowFps, "window fullscreen frame rate fps counter");

            drawing = Sound;
            Section("Volume");
            VolumeSlider("Sound effects");
            ResetRow(SettingsReset.Section.Sound, "sound", $"Volume {Preferences.DefaultVolume:P0}. Your own sounds stay.",
                () => Preferences.Volume != Preferences.DefaultVolume, "audio effects volume");
            Section("Sounds");
            SoundTools();
            foreach (var e in Sfx.Events) SoundRow(e.id, e.name, e.when);

            drawing = Online;
            Section("Hosting");
            FirewallRow();
            var help = Row("How to connect", "Playing with friends", "network router tailscale invite link help");
            RowButton(help, "How to connect", () => OnlineHelp.Show(list.GetComponentInParent<Canvas>().rootCanvas.transform), "Show how to connect", 210);

            drawing = System;
            Section("Updates");
            UpdateRow();
            Section("Help");
            LogsRow();
            Section("Developer");
            Switch("Developer mode", Preferences.DevMode,
                x => { Preferences.DevMode = x; Redraw(); DevModeChanged?.Invoke(); }, "test table", "Adds a test table to the Play page");

            drawing = null;
            DrawPersonalizationLocation();

            var empty = Flat.Line(list, "Nothing found.", 22, Flat.Dim, TextAlignmentOptions.MidlineLeft, "No matching settings");
            Ui.Size(empty, -1, 64);
            noMatches = empty.gameObject;
            RefreshResetRows();
        }

        // ---- Rows ----

        /// <summary>A row that can be clicked anywhere answers the pointer.</summary>
        sealed class RowHover : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, ISelectHandler, IDeselectHandler
        {
            bool over, focused;
            public void OnPointerEnter(PointerEventData e) { over = true; Show(); }
            public void OnPointerExit(PointerEventData e) { over = false; Show(); }
            public void OnSelect(BaseEventData e) { focused = true; Show(); }
            public void OnDeselect(BaseEventData e) { focused = false; Show(); }
            void Show() => GetComponent<Image>().color = new Color(1, 1, 1, over || focused ? .05f : 0);
        }

        /// <summary>One setting: its name (and a short hint) at the left, its control at the right, a thin line under it.</summary>
        RectTransform Row(string name, string label, string aliases, string hint = null, float height = RowHeight)
        {
            var row = Ui.Panel(list, name, Color.clear).rectTransform;
            Ui.Size(row, -1, height);
            var line = Ui.Panel(row, "Line", Flat.Raised, false).rectTransform;
            Ui.Anchor(line, 0, 0, 1, 0);
            line.offsetMax = new Vector2(0, Flat.Hairline);
            var t = Flat.Line(row, label, 23, Flat.Ivory, TextAlignmentOptions.MidlineLeft, "Name");
            Ui.Stretch(t.rectTransform);
            if (!string.IsNullOrEmpty(hint))
            {
                var h = Flat.Line(row, hint, 19, Flat.Dim, TextAlignmentOptions.MidlineLeft, "Hint");
                Ui.Stretch(h.rectTransform, Mathf.Ceil(t.GetPreferredValues(label).x) + 22, 0, 90, 0);
            }
            Index(row.gameObject, label + " " + hint + " " + aliases); // whatever you can read, you can search for
            return row;
        }

        void Index(GameObject row, string words)
        {
            index.Add(row, words);
            tabOf[row] = drawing;
        }

        /// <summary>Room for a control at the right end of a row.</summary>
        static RectTransform AtRight(RectTransform row, float width, float height = 44)
        {
            var area = Ui.Rect(row, "Control");
            area.anchorMin = area.anchorMax = area.pivot = new Vector2(1, .5f);
            area.anchoredPosition = Vector2.zero;
            area.sizeDelta = new Vector2(width, height);
            return area;
        }

        static Button RowButton(RectTransform row, string label, Action click, string name, float width = 130, float fromRight = 0)
        {
            var b = Flat.Quiet(row, label, () => click(), name);
            b.GetComponentInChildren<TextMeshProUGUI>().fontSize = 21;
            var rt = (RectTransform)b.transform;
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(1, .5f);
            rt.anchoredPosition = new Vector2(-fromRight, 0);
            rt.sizeDelta = new Vector2(width, 44);
            return b;
        }

        void Switch(string label, bool on, Action<bool> set, string aliases = "", string hint = null)
        {
            var row = Row("Option " + label, label, aliases + " " + hint, hint);
            var mark = Craft.Switch(row, on);
            mark.rectTransform.anchorMin = mark.rectTransform.anchorMax = mark.rectTransform.pivot = new Vector2(1, .5f);
            mark.rectTransform.anchoredPosition = Vector2.zero;
            Ui.Clickable(row.gameObject, () => set(!on));
            row.gameObject.AddComponent<RowHover>();
        }

        void DrawPersonalizationLocation()
        {
            // Found by searching only; no profile data is opened or changed from Settings.
            Section(PersonalizationTitle);
            var route = Flat.Line(list, PersonalizationNote, 21, Flat.Dim, TextAlignmentOptions.MidlineLeft, "Personalization location");
            Ui.Size(route, -1, 56);
            Index(route.gameObject, PersonalizationNote + " " + PersonalizationAliases);
        }

        void RefreshResetRows()
        {
            foreach (var refresh in resetRows) refresh();
            ApplySearch();
        }

        void ResetRow(SettingsReset.Section section, string name, string details, Func<bool> hasChanges, string aliases)
        {
            // Only index the options this reset actually changes, not the protected settings in its description.
            var row = Row("Reset " + name + " settings", "", "reset " + name + " settings restore defaults " + aliases);
            row.Find("Line").gameObject.SetActive(false);
            var text = row.Find("Name").GetComponent<TextMeshProUGUI>();
            text.fontSize = 21;
            text.color = Flat.Dim;

            Button cancel = null;
            var request = RowButton(row, "Reset " + name, () =>
            {
                if (!reset.Request(section, hasChanges())) return;
                RefreshResetRows();
                cancel.Select();
            }, "Reset " + name + ": Reset", 220);
            // Replace the original action with Cancel under the pointer, not Confirm: a double-click cannot reset.
            var confirm = Craft.Paint(RowButton(row, "Reset", () =>
            {
                if (reset.Confirm(section, hasChanges())) Redraw();
                else RefreshResetRows();
            }, "Reset " + name + ": Reset now", 120, 132), Craft.Kind.Danger);
            confirm.GetComponentInChildren<TextMeshProUGUI>().fontSize = 21;
            cancel = RowButton(row, "Cancel", () =>
            {
                reset.Cancel();
                RefreshResetRows();
                if (request.interactable) request.Select();
            }, "Reset " + name + ": Cancel", 120);

            resetRows.Add(() =>
            {
                bool changed = hasChanges();
                if (!changed && reset.Pending == section) reset.Cancel();
                if (changed) nothingToReset.Remove(row.gameObject); else nothingToReset.Add(row.gameObject);
                bool asking = reset.Pending == section;
                text.text = asking ? "Back to: " + details : "";
                request.gameObject.SetActive(!asking);
                request.interactable = changed;
                confirm.gameObject.SetActive(asking);
                cancel.gameObject.SetActive(asking);
            });
        }

        bool listening;

        /// <summary>Open the folder for your own sounds, and reload them after adding files.</summary>
        void SoundTools()
        {
            if (!listening) { Sfx.Reloaded += Redraw; listening = true; }
            var row = Row("Sound tools", "Your own sounds", "audio custom sounds mp3 ogg wav open folder reload", "mp3, ogg or wav");
            Tooltip.Attach(RowButton(row, "Reload", Sfx.Reload, "Reload sounds", 120).GetComponent<Image>(), "Picks up files you added.");
            Tooltip.Attach(RowButton(row, "Open folder", Sfx.OpenFolder, "Open sounds folder", 160, 132).GetComponent<Image>(), Sfx.UserFolder);
        }

        /// <summary>One event: its name and when it plays, whose sound it uses, and a play button.</summary>
        void SoundRow(string id, string name, string when)
        {
            var row = Row("Sound " + id, name, "audio preview play", when);
            int mine = Sfx.CustomCount(id), stock = Sfx.BuiltInCount(id);
            var source = Flat.Line(row, mine > 0 ? $"Yours · {mine}" : stock > 0 ? "" : "None", 19, mine > 0 ? Flat.Jade : Flat.Dim, TextAlignmentOptions.MidlineRight, "Source");
            Ui.Stretch(source.rectTransform, 0, 0, 120, 0);
            RowButton(row, "Listen", () => Sfx.Play(id, 0), "Play " + id, 100).interactable = mine + stock > 0;
        }

        bool? firewallOpen; // null = not checked yet (netsh takes a moment)
        bool firewallBusy;

        /// <summary>Windows Firewall: friends at other houses can only join games this PC hosts once it's allowed.</summary>
        void FirewallRow()
        {
            string game = Engine.Firewall.GameExe;
            string java = Engine.ForgeServerSettings.FindJava(Engine.ForgeServerSettings.FindRoot(Application.dataPath));
            if (firewallOpen == null && !firewallBusy)
            {
                firewallBusy = true;
                global::System.Threading.Tasks.Task.Run(() => { firewallOpen = Engine.Firewall.IsOpen(game, java); firewallBusy = false; pendingRedraw = true; });
            }
            var row = Row("Firewall", "Windows Firewall", "network allow friends join host multiplayer");
            string state = firewallBusy ? "Checking…" : firewallOpen == true ? "Friends can join games you host" : "Friends can't join games you host";
            var t = Flat.Line(row, state, 21, !firewallBusy && firewallOpen != true ? Flat.Problem : Flat.Dim, TextAlignmentOptions.MidlineRight, "State");
            bool ask = firewallOpen == false && !firewallBusy;
            Ui.Stretch(t.rectTransform, 260, 0, ask ? 150 : 0, 0);
            if (ask)
            {
                var allow = RowButton(row, "Allow", () =>
                {
                    firewallBusy = true;
                    Redraw();
                    global::System.Threading.Tasks.Task.Run(() => { firewallOpen = Engine.Firewall.Allow(game, java); firewallBusy = false; pendingRedraw = true; });
                }, "Allow firewall");
                Tooltip.Attach(allow.GetComponent<Image>(), "<b>Windows asks for admin permission</b>\n<color=#D6CEBF>Adds inbound rules for MTG Fabric and its Java engine.</color>");
            }
        }

        // Background checks finish off the main thread: redraw on the next frame.
        volatile bool pendingRedraw;
        string shownUpdate;

        public void Tick()
        {
            // The updater works in the background; redraw when what it shows changed (progress in 5% steps).
            string u = Engine.Updater.Status + Engine.Updater.Busy + (int)(Engine.Updater.Progress * 20) + Engine.Updater.GameNew + Engine.Updater.EngineNew;
            if (u != shownUpdate) { shownUpdate = u; pendingRedraw = true; }
            if (pendingRedraw && list.gameObject.activeInHierarchy) { pendingRedraw = false; Draw(); }
        }

        void UpdateRow()
        {
            var row = Row("Game updates", "", "game engine check for updates download install version restart", null, 96);
            var latest = Engine.Updater.Latest;
            bool available = Engine.Updater.GameNew || Engine.Updater.EngineNew;
            string state = Engine.Updater.Status;
            if (!Engine.Updater.CanUpdate) state = "Updates are available in the installed game.";
            else if (Engine.Updater.Busy)
            {
                state = state ?? "Checking…";
                if (state.StartsWith("Downloading")) state += $"  {Engine.Updater.Progress:P0}";
            }
            else if (state == null && available)
            {
                long bytes = (Engine.Updater.GameNew ? latest.game.size : 0) + (Engine.Updater.EngineNew ? latest.engine.size : 0);
                state = $"Update ready · {bytes / (1024 * 1024)} MB · the game restarts by itself";
            }
            else if (state == null) state = latest != null ? "Up to date" : "Not checked yet";
            var t = row.Find("Name").GetComponent<TextMeshProUGUI>();
            t.text = state;
            Ui.Stretch(t.rectTransform, 0, 44, 220, 10);
            var version = Flat.Line(row, $"Game {Engine.Updater.GameVersion}  ·  Engine {Engine.Updater.EngineVersion}", 18, Flat.Dim, TextAlignmentOptions.MidlineLeft, "Versions");
            Ui.Stretch(version.rectTransform, 0, 14, 220, 52);
            if (!Engine.Updater.CanUpdate) return;
            var b = RowButton(row, available ? "Update now" : "Check now", () => _ = Engine.Updater.UpdateAll(), "Update", 160);
            if (available) Craft.Paint(b, Craft.Kind.Main);
            b.interactable = !Engine.Updater.Busy;
            Tooltip.Attach(b.GetComponent<Image>(), "<b>Checks and installs game and engine updates</b>\n<color=#D6CEBF>The game closes and opens again by itself. Your decks and runs are kept.</color>");
        }

        string logsStatus;

        /// <summary>Collect logs: one zip on the Desktop with every log, to send when something went wrong.</summary>
        void LogsRow()
        {
            bool crashed = Engine.CrashLog.LastRunCrashed != null;
            var row = Row("Collect logs", "Logs", "collect logs diagnostics crashes bugs zip desktop",
                logsStatus ?? (crashed ? "The game didn't close normally last time" : "Send these when something went wrong"));
            if (crashed && logsStatus == null) row.Find("Hint").GetComponent<TextMeshProUGUI>().color = Flat.Problem;
            var b = RowButton(row, "Collect", () =>
            {
                try
                {
                    string zip = Engine.CrashLog.Collect();
                    logsStatus = "On your Desktop: " + global::System.IO.Path.GetFileName(zip);
                    Application.OpenURL("file:///" + global::System.IO.Path.GetDirectoryName(zip).Replace('\\', '/'));
                }
                catch (Exception e) { logsStatus = "Couldn't collect them: " + e.Message; }
                Redraw();
            }, "Collect logs");
            Tooltip.Attach(b.GetComponent<Image>(), "<b>Puts every log in one zip on your Desktop</b>\n<color=#D6CEBF>Send it to whoever helps you. It holds logs only: no decks, saves or passwords.</color>");
        }

        /// <param name="repeatsTab">It says what its tab already says: only a search needs it.</param>
        void Section(string title, bool repeatsTab = false)
        {
            var t = Flat.Title(list, title, 26, TextAlignmentOptions.BottomLeft, "Heading");
            Ui.Size(t, -1, 60);
            t.margin = new Vector4(0, 0, 0, 10);
            index.Section(t.gameObject, title);
            if (!repeatsTab) tabOf[t.gameObject] = drawing;
        }

        void Note(string text)
        {
            var t = Flat.Line(list, text, 21, Flat.Dim, TextAlignmentOptions.BottomLeft, "Note");
            Ui.Size(t, -1, 50);
            t.margin = new Vector4(0, 0, 0, 8);
            index.Note(t.gameObject, text);
            tabOf[t.gameObject] = drawing;
        }

        /// <summary>
        /// A volume slider (0-100%): drag or click along it; the level plays a click as you let go, so you hear it.
        /// The volume itself is 0 to 1 (100% is full volume; the old "High" was 60%).
        /// </summary>
        void VolumeSlider(string label)
        {
            var row = Row("Option " + label, label, "volume audio mute");
            var value = Flat.Line(row, "", 22, Flat.Ivory, TextAlignmentOptions.MidlineRight, "Value");
            Ui.Stretch(value.rectTransform);
            var area = AtRight(row, 420);
            area.anchoredPosition = new Vector2(-84, 0);
            value.text = Mathf.RoundToInt(Preferences.Volume * 100) + "%";
            float lastClick = -1;
            Craft.Slide(area, Preferences.Volume, v =>
            {
                Preferences.Volume = v;
                value.text = Mathf.RoundToInt(v * 100) + "%";
                RefreshResetRows();
                // Hear the new level as you drag (a click now and then, not one per pixel).
                if (Anim.Now - lastClick > 0.15f) { lastClick = Anim.Now; Sfx.Play("click"); }
            });
        }

        /// <summary>A row of choices, the current one in ivory; picking one saves and redraws.</summary>
        void Segments(string label, string[] options, int selected, Action<int> pick, string aliases = "")
        {
            var row = Row("Option " + label, label, string.Join(" ", options) + " " + aliases);
            var chips = AtRight(row, options.Length * (options.Length > 4 ? 104 : options.Length > 2 ? 116 : 150));
            Ui.HRow(chips, 6, 0, TextAnchor.MiddleRight, true);
            for (int i = 0; i < options.Length; i++)
            {
                int index = i;
                MenuScreen.Choice(chips, options[i], i == selected, () => { pick(index); Redraw(); });
            }
        }
    }
}
