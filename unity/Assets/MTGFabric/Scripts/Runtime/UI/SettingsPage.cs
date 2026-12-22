using System;
using System.Collections.Generic;
using MTGFabric.Game;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace MTGFabric.UI
{
    /// <summary>
    /// Shared menu and in-game settings. Changes are saved with <see cref="Preferences"/>.
    /// The Commander tabletop, volume and display settings update immediately.
    /// </summary>
    public sealed class SettingsPage
    {
        public const string PersonalizationTitle = "DECK APPEARANCE";
        public const string PersonalizationNote = "To equip cosmetics: Decks > open a deck > Personalize.";
        public const string PersonalizationAliases = "appearance cosmetics commander deck editor library sleeve card back playmat tabletop backdrop hero badge icon owl avatar compass tideweave emberglass moonveil stone astral";

        readonly RectTransform list;
        readonly ScrollRect scroll;
        readonly TMP_InputField search;
        readonly Button clearSearch;
        readonly SettingsSearch<GameObject> index = new();
        readonly List<Action> resetRows = new();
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
        public event System.Action DevModeChanged;

        readonly Button settingsTab;

        public SettingsPage(RectTransform page, Button settingsTab = null)
        {
            this.settingsTab = settingsTab;
            var head = Ui.Text(page, "SETTINGS", 30, Theme.Text, TextAlignmentOptions.MidlineLeft);
            var pageRule = Ui.Panel(page, "Page Rule", new Color(Theme.Gold.r, Theme.Gold.g, Theme.Gold.b, 0.45f), false).rectTransform;
            Ui.Anchor(pageRule, 0, 1, 1, 1);
            pageRule.offsetMin = new Vector2(16, -72);
            pageRule.offsetMax = new Vector2(-16, -71);
            if (Theme.Display != null) head.font = Theme.Display;
            head.characterSpacing = 10;
            head.fontStyle = FontStyles.Bold;
            head.rectTransform.anchorMin = new Vector2(0, 1);
            head.rectTransform.anchorMax = new Vector2(1, 1);
            head.rectTransform.offsetMin = new Vector2(16, -70);
            head.rectTransform.offsetMax = new Vector2(-16, -14);
            // Keep the input outside the scrolling rows: async status changes and preference
            // redraws must not take the caret, lose a partial query, or trigger gameplay keys.
            var bar = Ui.Anchor(Ui.Rect(page, "Settings search bar"), 0, 1, 0.62f, 1);
            bar.offsetMin = new Vector2(20, -122);
            bar.offsetMax = new Vector2(-20, -74);
            search = MenuScreen.Input(bar, "Search settings by name or category", false);
            search.name = "Search settings";
            search.characterLimit = 100;
            search.richText = false;
            search.textComponent.richText = false;
            search.textComponent.fontSize = ((TMP_Text)search.placeholder).fontSize = 18;
            Ui.Stretch((RectTransform)search.transform, 0, 0, 104, 0);
            clearSearch = Ui.Button(bar, "Clear", () => search.text = "", 18, "Clear settings search");
            Theme.Ghost(clearSearch);
            clearSearch.interactable = false;
            var clear = Ui.Anchor((RectTransform)clearSearch.transform, 1, 0, 1, 1);
            clear.offsetMin = new Vector2(-94, 0);

            list = Ui.ScrollList(page, "Settings", out scroll);
            scroll.scrollSensitivity = Ui.ScrollSpeed;
            var view = (RectTransform)list.parent;
            Ui.Stretch(view, 16, 16, 16, 130);
            view.anchorMax = new Vector2(0.62f, 1);
            view.GetComponent<Image>().color = Color.clear;
            var col = list.GetComponent<VerticalLayoutGroup>();
            col.spacing = 8;
            col.childForceExpandHeight = false;
            search.onValueChanged.AddListener(_ =>
            {
                if (reset.Pending.HasValue) { reset.Cancel(); RefreshResetRows(); }
                ApplySearch();
                scroll.StopMovement();
                list.anchoredPosition = Vector2.zero;
            });
        }

        void ApplySearch()
        {
            clearSearch.interactable = search.text.Length != 0;
            bool found = index.Apply(search.text, (view, show) => view.SetActive(show));
            if (noMatches != null) noMatches.SetActive(!found);
        }

        void Switch(string label, bool on, Action<bool> set, string aliases = "")
        {
            Stage.Switch(list, label, on, set);
            // Stage.Switch appends one row to this list.
            index.Add(list.GetChild(list.childCount - 1).gameObject, label + " " + aliases);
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
            sections.Clear();
            Ui.Clear(list);
            Section("UPDATES");
            UpdateRow();

            DrawPersonalizationLocation();

            Section("SOUND");
            VolumeSlider("Sound effects");
            ResetRow(SettingsReset.Section.Sound, "sound",
                $"Sound effects volume: {Preferences.DefaultVolume:P0}. Your custom sounds are kept.",
                () => Preferences.Volume != Preferences.DefaultVolume, "audio effects volume");

            Section("DISPLAY");
            Switch("Show other players' cosmetics", Preferences.ShowOpponentCosmetics,
                on => { Preferences.ShowOpponentCosmetics = on; Redraw(); }, "opponent sleeve seat badge shared appearance visibility");
            var visibilityNote = Ui.Text(list, "Only changes what you see. Other players can still see your presets.",
                16, Theme.TextDim, TextAlignmentOptions.MidlineLeft, "Opponent appearance visibility explanation");
            Ui.Size(visibilityNote, -1, 32);
            index.Add(visibilityNote.gameObject, "show other players cosmetics opponent visibility sleeves badges");
            Segments("Window", new[] { "Window", "Full screen" }, Preferences.Fullscreen ? 1 : 0,
                i => Preferences.Fullscreen = i == 1, "fullscreen windowed");
            Segments("Frame rate limit", Preferences.FrameLimitNames, Preferences.FrameLimit,
                i => Preferences.FrameLimit = i, "fps cap framerate performance");
            Switch("Reduced motion (no shaking, sparks or drifting effects)", Preferences.ReducedMotion,
                x => { Preferences.ReducedMotion = x; Redraw(); }, "accessibility animations screen shake");
            Switch("Show frames per second", Preferences.ShowFps,
                x => { Preferences.ShowFps = x; Redraw(); }, "fps counter diagnostics performance");
            ResetRow(SettingsReset.Section.Display, "display",
                $"{(Preferences.DefaultFullscreen ? "Full screen" : "Windowed")}, {Preferences.FrameLimitNames[Preferences.DefaultFrameLimit]} limit, "
                + $"FPS counter {(Preferences.DefaultShowFps ? "on" : "off")}. Keeps reduced motion.",
                () => Preferences.Fullscreen != Preferences.DefaultFullscreen || Preferences.FrameLimit != Preferences.DefaultFrameLimit
                    || Preferences.ShowFps != Preferences.DefaultShowFps, "window fullscreen frame rate fps counter");

            Section("ONLINE");
            FirewallRow();

            Section("OPPONENTS");
            Segments("Pause after each opponent action", Preferences.SpeedNames, Preferences.OpponentSpeed,
                i => { Preferences.OpponentSpeed = i; Live?.SetPacing(Preferences.ReadTimeMs); }, "speed pacing delay");
            // The in-game panel applies individual choices immediately. Bulk restores are
            // menu-only, including the confirmation recheck, so they cannot change a live yield.
            if (Live == null)
                ResetRow(SettingsReset.Section.Opponents, "opponents",
                    $"Opponent action pause: {Preferences.SpeedNames[Preferences.DefaultOpponentSpeed]}.",
                    () => Live == null && Preferences.OpponentSpeed != Preferences.DefaultOpponentSpeed,
                    "opponent action pause speed pacing delay");

            Section("PASSING");
            Switch("Pass automatically when I have nothing to do", Preferences.AutoPass,
                x => { Preferences.AutoPass = x; Live?.SetAutoPass(x); Redraw(); }, "autopass auto-pass");
            Switch("Pass right after I cast a spell (hold Ctrl to keep priority)", Preferences.PassAfterCast,
                x => { Preferences.PassAfterCast = x; Live?.SetPassAfterCast(x); Redraw(); });
            if (Live == null)
                ResetRow(SettingsReset.Section.Passing, "passing",
                    "Auto-pass and pass after casting: on. Stop for opposing spells, attacks on you, targets and wipes only.",
                    () => Live == null && SettingsReset.PassingChanged(Preferences.AutoPass, Preferences.PassAfterCast, Preferences.Yields),
                    "auto-pass autopass after cast priority yield interrupts stops");
            Note("When you pass to the end of the turn or resolve the whole stack, stop if:");
            var y = Preferences.Yields;
            void Yield(string label, bool on, Action<bool> set) =>
                Switch(label, on, x => { set(x); Preferences.Yields = y; Live?.SetYieldOptions(y); Redraw(); }, "yield interrupts");
            Yield("An opponent casts a spell", y.opponentSpell, x => y.opponentSpell = x);
            Yield("Creatures attack you", y.attackers, x => y.attackers = x);
            Yield("Something targets you or your permanents", y.targeting, x => y.targeting = x);
            Yield("A board wipe is cast", y.massRemoval, x => y.massRemoval = x);
            Yield("Cards are revealed", y.reveal, x => y.reveal = x);
            Yield("Any ability triggers", y.triggers, x => y.triggers = x);

            Section("SOUNDS");
            SoundTools();
            foreach (var e in Sfx.Events) SoundRow(e.id, e.name, e.when);

            Section("HELP");
            LogsRow();

            Section("DEVELOPER");
            Switch("Developer mode (Test table on the Play page)", Preferences.DevMode,
                x => { Preferences.DevMode = x; Redraw(); DevModeChanged?.Invoke(); });

            var empty = Ui.Text(list, "No matching settings. Try another term or clear your search.", 19,
                Theme.TextDim, TextAlignmentOptions.MidlineLeft, "No matching settings");
            Ui.Size(empty, -1, 64);
            noMatches = empty.gameObject;
            RefreshResetRows();
            ApplySearch();
            DrawJumpList();
        }

        RectTransform jumpList;
        readonly List<(string title, RectTransform heading)> sections = new();

        /// <summary>
        /// STRUCTURE: a section index to the right of the settings list ("Jump to"): every section by name, a click
        /// scrolls its heading to the top. Long pages are reached in one click instead of a long scroll; the search
        /// stays the way to find one setting.
        /// </summary>
        void DrawJumpList()
        {
            var page = (RectTransform)list.parent.parent;
            if (jumpList == null)
            {
                jumpList = Ui.Rect(page, "Settings sections");
                Ui.Anchor(jumpList, 0.66f, 0, 1, 1);
                jumpList.offsetMin = new Vector2(16, 16);
                jumpList.offsetMax = new Vector2(-16, -130);
                var v = Ui.VCol(jumpList, 2, 0);
                v.childForceExpandHeight = false;
            }
            Ui.Clear(jumpList);
            var head = Ui.Text(jumpList, "JUMP TO", 13, Theme.TextDim, TextAlignmentOptions.BottomLeft, "Heading");
            head.characterSpacing = 5;
            Ui.Size(head, -1, 30);
            var rule = Ui.Panel(jumpList, "Rule", new Color(Theme.Gold.r, Theme.Gold.g, Theme.Gold.b, 0.45f), false);
            Ui.Size(rule, -1, 1);
            foreach (var (title, heading) in sections)
            {
                var target = heading;
                var b = Ui.Button(jumpList, title, () => JumpTo(target), 17, "Jump " + title);
                b.GetComponent<Image>().color = Color.clear;
                var t = b.GetComponentInChildren<TextMeshProUGUI>();
                t.alignment = TextAlignmentOptions.MidlineLeft;
                t.color = Theme.Text;
                t.characterSpacing = 3;
                t.rectTransform.offsetMin = new Vector2(10, 0);
                Ui.Size(b, -1, 38);
            }
        }

        void JumpTo(RectTransform heading)
        {
            if (heading == null || !heading.gameObject.activeInHierarchy) return;
            Canvas.ForceUpdateCanvases();
            scroll.StopMovement();
            float y = -heading.anchoredPosition.y - heading.rect.height * (1 - heading.pivot.y);
            float max = Mathf.Max(0, list.rect.height - ((RectTransform)list.parent).rect.height);
            list.anchoredPosition = new Vector2(list.anchoredPosition.x, Mathf.Clamp(y, 0, max));
        }

        void DrawPersonalizationLocation()
        {
            // Discoverable through search, but no profile data is opened or changed from Settings.
            Section(PersonalizationTitle);
            var route = Ui.Text(list, PersonalizationNote, 19, Theme.TextDim, TextAlignmentOptions.MidlineLeft, "Personalization location");
            Ui.Size(route, -1, 56);
            index.Add(route.gameObject, PersonalizationNote + " " + PersonalizationAliases);
        }

        void RefreshResetRows()
        {
            foreach (var refresh in resetRows) refresh();
        }

        void ResetRow(SettingsReset.Section section, string name, string details, Func<bool> hasChanges, string aliases)
        {
            var row = Ui.Round(Ui.Panel(list, "Reset " + name + " settings", Theme.Panel));
            Ui.Size(row, -1, 82);
            // Only index the options this reset actually changes, not the protected settings in its description.
            index.Add(row.gameObject, "reset " + name + " settings restore defaults " + aliases);
            var text = Ui.Text(row.transform, "", 18, Theme.Text, TextAlignmentOptions.MidlineLeft);
            Ui.Stretch(text.rectTransform, 20, 4, 208, 4);

            Button Place(string label, int left, int right, Action click)
            {
                var button = Ui.Button(row.transform, label, () =>
                {
                    if (row.isActiveAndEnabled) click();
                }, 16, "Reset " + name + ": " + label);
                var rect = Ui.Anchor((RectTransform)button.transform, 1, 0, 1, 1);
                rect.offsetMin = new Vector2(left, 16);
                rect.offsetMax = new Vector2(right, -16);
                return button;
            }

            Button cancel = null;
            var request = Place("Reset", -94, -12, () =>
            {
                if (!reset.Request(section, hasChanges())) return;
                RefreshResetRows();
                cancel.Select();
            });
            // Replace the original action with Cancel under the pointer, not Confirm: a double-click cannot reset.
            var confirm = Place("Reset now", -198, -101, () =>
            {
                if (reset.Confirm(section, hasChanges())) Redraw();
                else RefreshResetRows();
            });
            cancel = Place("Cancel", -94, -12, () =>
            {
                reset.Cancel();
                RefreshResetRows();
                if (request.interactable) request.Select();
            });
            Theme.Ghost(request);
            Ui.Primary(confirm);
            Theme.Ghost(cancel);

            resetRows.Add(() =>
            {
                bool changed = hasChanges();
                if (!changed && reset.Pending == section) reset.Cancel();
                bool asking = reset.Pending == section;
                text.text = (asking ? "Reset " + name + " settings?" : "Default " + name + " settings")
                    + "\n<size=16>" + details + "</size>";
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
            var row = Ui.Round(Ui.Panel(list, "Sound tools", Theme.Panel));
            index.Add(row.gameObject, "audio custom sounds mp3 ogg wav open folder reload");
            Ui.Size(row, -1, 60);
            var t = Ui.Text(row.transform, "Your sounds <color=#8A93A6>mp3 · ogg · wav</color>", 20, Theme.Text, TextAlignmentOptions.MidlineLeft);
            t.raycastTarget = false;
            Ui.Anchor(t.rectTransform, 0, 0, 0.5f, 1);
            t.rectTransform.offsetMin = new Vector2(20, 0);
            var buttons = Ui.Rect(row.transform, "Buttons");
            Ui.Anchor(buttons, 0.5f, 0, 1, 1);
            buttons.offsetMin = new Vector2(0, 9);
            buttons.offsetMax = new Vector2(-12, -9);
            Ui.HRow(buttons, 6, 0, TextAnchor.MiddleRight, true);
            MenuScreen.Choice(buttons, "Open folder", false, Sfx.OpenFolder, Sfx.UserFolder);
            MenuScreen.Choice(buttons, "Reload", false, Sfx.Reload);
        }

        /// <summary>One event: its name and when it plays, whose sound it uses, and a play button.</summary>
        void SoundRow(string id, string name, string when)
        {
            var row = Ui.Round(Ui.Panel(list, "Sound " + id, Theme.Panel));
            index.Add(row.gameObject, $"audio preview play {name} {when}");
            Ui.Size(row, -1, 52);
            var t = Ui.Text(row.transform, name + "  <size=15><color=#8A93A6>" + when + "</color></size>", 19, Theme.Text, TextAlignmentOptions.MidlineLeft);
            t.raycastTarget = false;
            Ui.Anchor(t.rectTransform, 0, 0, 0.72f, 1);
            t.rectTransform.offsetMin = new Vector2(20, 0);
            t.textWrappingMode = TextWrappingModes.NoWrap;
            t.overflowMode = TextOverflowModes.Ellipsis;
            int mine = Sfx.CustomCount(id), stock = Sfx.BuiltInCount(id);
            string source = mine > 0 ? $"<color=#6FDCA8>Yours · {mine}</color>" : stock > 0 ? "Built-in" : "<color=#949B91>None</color>";
            var src = Ui.Text(row.transform, source, 15, Theme.TextDim, TextAlignmentOptions.MidlineRight);
            src.raycastTarget = false;
            Ui.Anchor(src.rectTransform, 0.6f, 0, 0.86f, 1);
            var play = Ui.Button(row.transform, "Play", () => Sfx.Play(id, 0), 16, "Play " + id);
            Theme.Ghost(play);
            var prt = (RectTransform)play.transform;
            Ui.Anchor(prt, 0.88f, 0, 1, 1);
            prt.offsetMin = new Vector2(4, 8);
            prt.offsetMax = new Vector2(-12, -8);
            play.interactable = mine + stock > 0;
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
                System.Threading.Tasks.Task.Run(() => { firewallOpen = Engine.Firewall.IsOpen(game, java); firewallBusy = false; pendingRedraw = true; });
            }
            var row = Ui.Round(Ui.Panel(list, "Firewall", Theme.Panel));
            index.Add(row.gameObject, "Windows firewall network allow friends join host multiplayer");
            Ui.Size(row, -1, 60);
            string state = firewallBusy ? "<color=#8A93A6>checking…</color>"
                : firewallOpen == true ? "<color=#4CC38A>allowed</color>" : "<color=#E5A04D>not allowed: friends can't join games you host</color>";
            var t = Ui.Text(row.transform, "Windows Firewall  <size=15>" + state + "</size>", 20, Theme.Text, TextAlignmentOptions.MidlineLeft);
            t.raycastTarget = false;
            Ui.Anchor(t.rectTransform, 0, 0, 0.75f, 1);
            t.rectTransform.offsetMin = new Vector2(20, 0);
            if (firewallOpen == false && !firewallBusy)
            {
                var allow = Ui.Button(row.transform, "Allow", () =>
                {
                    firewallBusy = true;
                    Redraw();
                    System.Threading.Tasks.Task.Run(() => { firewallOpen = Engine.Firewall.Allow(game, java); firewallBusy = false; pendingRedraw = true; });
                }, 16, "Allow firewall");
                Theme.Ghost(allow);
                var art = (RectTransform)allow.transform;
                Ui.Anchor(art, 0.8f, 0, 1, 1);
                art.offsetMin = new Vector2(4, 9);
                art.offsetMax = new Vector2(-12, -9);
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
            var row = Ui.Round(Ui.Panel(list, "Game updates", Theme.Panel));
            index.Add(row.gameObject, "game engine check for updates download install version restart");
            Ui.Size(row, -1, 86);
            var latest = Engine.Updater.Latest;
            bool available = Engine.Updater.GameNew || Engine.Updater.EngineNew;
            string state = Engine.Updater.Status;
            if (!Engine.Updater.CanUpdate) state = "Updates are available in the installed game.";
            else if (Engine.Updater.Busy)
            {
                state = state ?? "Checking...";
                if (state.StartsWith("Downloading")) state += $"  {Engine.Updater.Progress:P0}";
            }
            else if (state == null && available)
            {
                long bytes = (Engine.Updater.GameNew ? latest.game.size : 0) + (Engine.Updater.EngineNew ? latest.engine.size : 0);
                state = $"Update available  /  {bytes / (1024 * 1024)} MB  /  Restarts automatically";
            }
            else if (state == null) state = latest != null ? "Up to date" : "Check for updates and install";
            var t = Ui.Text(row.transform, $"Game  {Engine.Updater.GameVersion}    <size=15>Engine  {Engine.Updater.EngineVersion}</size>\\n" +
                $"<size=18><color=#E6DECB>{state}</color></size>", 20, Theme.Text, TextAlignmentOptions.MidlineLeft);
            Ui.Anchor(t.rectTransform, 0, 0, 0.78f, 1);
            t.rectTransform.offsetMin = new Vector2(20, 0);
            if (!Engine.Updater.CanUpdate) return;
            var b = Ui.Button(row.transform, "Update", () => _ = Engine.Updater.UpdateAll(), 20, "Update");
            if (available) Ui.Primary(b); else Theme.Ghost(b);
            b.interactable = !Engine.Updater.Busy;
            var brt = (RectTransform)b.transform;
            Ui.Anchor(brt, 0.8f, 0, 1, 1);
            brt.offsetMin = new Vector2(4, 9);
            brt.offsetMax = new Vector2(-12, -9);
            Tooltip.Attach(b.GetComponent<Image>(), "<b>Checks and installs game and engine updates</b>\n<color=#D6CEBF>The game closes and opens again by itself. Your decks and runs are kept.</color>");
        }

        string logsStatus;

        /// <summary>Collect logs: one zip on the Desktop with every log, to send when something went wrong.</summary>
        void LogsRow()
        {
            var row = Ui.Round(Ui.Panel(list, "Collect logs", Theme.Panel));
            index.Add(row.gameObject, "collect logs diagnostics crashes bugs zip desktop");
            Ui.Size(row, -1, 60);
            string state = logsStatus ?? (Engine.CrashLog.LastRunCrashed != null
                ? "<color=#E5A04D>the game didn't close normally last time</color>"
                : "<color=#8A93A6>for crashes and bugs</color>");
            var t = Ui.Text(row.transform, "Logs  <size=15>" + state + "</size>", 20, Theme.Text, TextAlignmentOptions.MidlineLeft);
            t.raycastTarget = false;
            t.textWrappingMode = TextWrappingModes.NoWrap;
            Ui.Anchor(t.rectTransform, 0, 0, 0.78f, 1);
            t.rectTransform.offsetMin = new Vector2(20, 0);
            var b = Ui.Button(row.transform, "Collect", () =>
            {
                try
                {
                    string zip = Engine.CrashLog.Collect();
                    logsStatus = "<color=#4CC38A>on your Desktop: " + System.IO.Path.GetFileName(zip) + "</color>";
                    Application.OpenURL("file:///" + System.IO.Path.GetDirectoryName(zip).Replace('\\', '/'));
                }
                catch (Exception e) { logsStatus = "<color=#E5A04D>couldn't collect (" + e.Message + ")</color>"; }
                Redraw();
            }, 16, "Collect logs");
            Theme.Ghost(b);
            var brt = (RectTransform)b.transform;
            Ui.Anchor(brt, 0.8f, 0, 1, 1);
            brt.offsetMin = new Vector2(4, 9);
            brt.offsetMax = new Vector2(-12, -9);
            Tooltip.Attach(b.GetComponent<Image>(), "<b>Puts every log in one zip on your Desktop</b>\n<color=#D6CEBF>Send it to whoever helps you. It holds logs only: no decks, saves or passwords.</color>");
        }

        static int VolumeIndex(float v) => v <= 0 ? 0 : v < 0.25f ? 1 : v < 0.5f ? 2 : 3;

        void Section(string title)
        {
            var t = Ui.Text(list, title, 17, Theme.Hex("#E6DECB"), TextAlignmentOptions.BottomLeft, "Heading");
            t.characterSpacing = 5;
            t.fontStyle = FontStyles.Bold;
            Ui.Size(t, -1, 44);
            index.Section(t.gameObject, title);
            sections.Add((title, t.rectTransform));
        }

        void Note(string text, string aliases = "")
        {
            var t = Ui.Text(list, text, 16, Theme.TextDim, TextAlignmentOptions.MidlineLeft);
            Ui.Size(t, -1, 34);
            index.Note(t.gameObject, aliases.Length == 0 ? text : text + " " + aliases);
        }

        /// <summary>A labelled row of choices (the menu's segmented style); picking one saves and redraws.</summary>
        /// <summary>
        /// A volume slider (0-100%): drag or click along it; the level plays a click as you let go, so you hear it.
        /// The volume itself is 0 to 1 (100% is full volume; the old "High" was 60%).
        /// </summary>
        void VolumeSlider(string label)
        {
            var row = Ui.Round(Ui.Panel(list, "Option " + label, Theme.Panel));
            index.Add(row.gameObject, label + " volume audio mute");
            Ui.Size(row, -1, 60);
            var t = Ui.Text(row.transform, label, 20, Theme.Text, TextAlignmentOptions.MidlineLeft);
            t.raycastTarget = false;
            t.rectTransform.anchorMin = new Vector2(0, 0);
            t.rectTransform.anchorMax = new Vector2(0.45f, 1);
            t.rectTransform.offsetMin = new Vector2(20, 0);
            t.rectTransform.offsetMax = Vector2.zero;
            var value = Ui.Text(row.transform, "", 18, Theme.Gold, TextAlignmentOptions.MidlineRight);
            value.raycastTarget = false;
            value.rectTransform.anchorMin = new Vector2(1, 0);
            value.rectTransform.anchorMax = new Vector2(1, 1);
            value.rectTransform.pivot = new Vector2(1, 0.5f);
            value.rectTransform.sizeDelta = new Vector2(70, 0);
            value.rectTransform.anchoredPosition = new Vector2(-16, 0);

            // The slider: a dark track, a gold fill, a round gold handle.
            var area = Ui.Rect(row.transform, "Slider");
            area.anchorMin = new Vector2(0.45f, 0.5f);
            area.anchorMax = new Vector2(1, 0.5f);
            area.offsetMin = new Vector2(8, -14);
            area.offsetMax = new Vector2(-96, 14);
            var track = Ui.Round(Ui.Panel(area, "Track", new Color(0.025f, 0.03f, 0.028f, 1)));
            track.rectTransform.anchorMin = new Vector2(0, 0.5f);
            track.rectTransform.anchorMax = new Vector2(1, 0.5f);
            track.rectTransform.sizeDelta = new Vector2(0, 8);
            var fillArea = Ui.Rect(area, "Fill Area");
            fillArea.anchorMin = new Vector2(0, 0.5f);
            fillArea.anchorMax = new Vector2(1, 0.5f);
            fillArea.sizeDelta = new Vector2(0, 8);
            var fill = Ui.Round(Ui.Panel(fillArea, "Fill", Theme.Gold, false));
            fill.rectTransform.anchorMin = Vector2.zero;
            fill.rectTransform.anchorMax = new Vector2(0, 1);
            fill.rectTransform.sizeDelta = Vector2.zero;
            var handleArea = Ui.Rect(area, "Handle Area");
            Ui.Stretch(handleArea);
            var handle = Ui.Panel(handleArea, "Handle", Theme.Gold);
            handle.sprite = Theme.Circle;
            handle.rectTransform.sizeDelta = new Vector2(24, 0);
            var edge = handle.gameObject.AddComponent<Outline>();
            edge.effectColor = Theme.GoldDeep;
            edge.effectDistance = new Vector2(1.5f, -1.5f);
            var slider = area.gameObject.AddComponent<Slider>();
            slider.fillRect = fill.rectTransform;
            slider.handleRect = handle.rectTransform;
            slider.targetGraphic = handle;
            slider.direction = Slider.Direction.LeftToRight;
            slider.minValue = 0;
            slider.maxValue = 1;
            slider.value = Preferences.Volume;
            value.text = Mathf.RoundToInt(slider.value * 100) + "%";
            float lastClick = -1;
            slider.onValueChanged.AddListener(v =>
            {
                Preferences.Volume = v;
                value.text = Mathf.RoundToInt(v * 100) + "%";
                RefreshResetRows();
                // Hear the new level as you drag (a click now and then, not one per pixel).
                if (Anim.Now - lastClick > 0.15f) { lastClick = Anim.Now; Sfx.Play("click"); }
            });
        }

        void Segments(string label, string[] options, int selected, Action<int> pick, string aliases = "")
        {
            var row = Ui.Round(Ui.Panel(list, "Option " + label, Theme.Panel));
            Ui.Size(row, -1, 60);
            index.Add(row.gameObject, label + " " + string.Join(" ", options) + " " + aliases);
            float split = options.Length > 4 ? .31f : .45f;
            var t = Ui.Text(row.transform, label, 20, Theme.Text, TextAlignmentOptions.MidlineLeft);
            t.raycastTarget = false;
            t.rectTransform.anchorMin = new Vector2(0, 0);
            t.rectTransform.anchorMax = new Vector2(split, 1);
            t.rectTransform.offsetMin = new Vector2(20, 0);
            t.rectTransform.offsetMax = Vector2.zero;
            var chips = Ui.Rect(row.transform, "Choices");
            chips.anchorMin = new Vector2(split, 0);
            chips.anchorMax = new Vector2(1, 1);
            chips.offsetMin = new Vector2(0, 9);
            chips.offsetMax = new Vector2(-12, -9);
            Ui.HRow(chips, 6, 0, TextAnchor.MiddleRight, true);
            for (int i = 0; i < options.Length; i++)
            {
                int index = i;
                MenuScreen.Choice(chips, options[i], i == selected, () => { pick(index); Redraw(); });
            }
        }
    }
}
