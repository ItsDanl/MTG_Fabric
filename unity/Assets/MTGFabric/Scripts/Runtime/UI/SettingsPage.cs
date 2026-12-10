using System;
using MTGFabric.Game;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace MTGFabric.UI
{
    /// <summary>
    /// The menu's Settings page: sound, opponent speed, passing (auto-pass and Forge's yield interrupts) and the
    /// window. Same pieces as the rest of the menu (segmented choices, switches); every change is saved at once
    /// (<see cref="Preferences"/>) and used from the next game on (volume and window right away).
    /// </summary>
    public sealed class SettingsPage
    {
        readonly RectTransform page, list;

        /// <summary>Developer mode was switched (the menu shows or hides the Test table).</summary>
        public event System.Action DevModeChanged;

        public SettingsPage(RectTransform page)
        {
            this.page = page;
            var head = Ui.Text(page, "SETTINGS", 30, Theme.Gold, TextAlignmentOptions.MidlineLeft);
            if (Theme.Display != null) head.font = Theme.Display;
            head.characterSpacing = 10;
            head.fontStyle = FontStyles.Bold;
            head.rectTransform.anchorMin = new Vector2(0, 1);
            head.rectTransform.anchorMax = new Vector2(1, 1);
            head.rectTransform.offsetMin = new Vector2(16, -70);
            head.rectTransform.offsetMax = new Vector2(-16, -14);
            list = Ui.ScrollList(page, "Settings", out var scroll);
            scroll.scrollSensitivity = Ui.ScrollSpeed;
            var view = (RectTransform)list.parent;
            Ui.Stretch(view, 16, 16, 16, 84);
            view.anchorMax = new Vector2(0.62f, 1);
            view.GetComponent<Image>().color = Color.clear;
            var col = list.GetComponent<VerticalLayoutGroup>();
            col.spacing = 8;
            col.childForceExpandHeight = false;
        }

        public void Redraw()
        {
            Ui.Clear(list);
            Section("UPDATES");
            UpdateRow(false);
            UpdateRow(true);

            Section("SOUND");
            Segments("Sound effects", new[] { "Off", "Low", "Medium", "High" }, VolumeIndex(Preferences.Volume),
                i => { Preferences.Volume = new[] { 0f, 0.18f, 0.35f, 0.6f }[i]; Sfx.Play("click"); });

            Section("DISPLAY");
            Segments("Window", new[] { "Window", "Full screen" }, Preferences.Fullscreen ? 1 : 0,
                i => Preferences.Fullscreen = i == 1);
            Segments("Frame rate limit", Preferences.FrameLimitNames, Preferences.FrameLimit, i => Preferences.FrameLimit = i);
            Stage.Switch(list, "Show frames per second", Preferences.ShowFps, x => { Preferences.ShowFps = x; Redraw(); });

            Section("ONLINE");
            FirewallRow();

            Section("OPPONENTS");
            Segments("Pause after each opponent action", Preferences.SpeedNames, Preferences.OpponentSpeed,
                i => Preferences.OpponentSpeed = i);

            Section("PASSING");
            Stage.Switch(list, "Pass automatically when I have nothing to do", Preferences.AutoPass,
                x => { Preferences.AutoPass = x; Redraw(); });
            Note("When you pass to the end of the turn or resolve the whole stack, stop if:");
            var y = Preferences.Yields;
            void Yield(string label, bool on, Action<bool> set) =>
                Stage.Switch(list, label, on, x => { set(x); Preferences.Yields = y; Redraw(); });
            Yield("An opponent casts a spell", y.opponentSpell, x => y.opponentSpell = x);
            Yield("Creatures attack you", y.attackers, x => y.attackers = x);
            Yield("Something targets you or your permanents", y.targeting, x => y.targeting = x);
            Yield("A board wipe is cast", y.massRemoval, x => y.massRemoval = x);
            Yield("Cards are revealed", y.reveal, x => y.reveal = x);
            Yield("Any ability triggers", y.triggers, x => y.triggers = x);

            Section("SOUNDS");
            SoundTools();
            foreach (var e in Sfx.Events) SoundRow(e.id, e.name, e.when);

            Section("DEVELOPER");
            Stage.Switch(list, "Developer mode (Test table on the Play page)", Preferences.DevMode,
                x => { Preferences.DevMode = x; Redraw(); DevModeChanged?.Invoke(); });
        }

        bool listening;

        /// <summary>Open the folder for your own sounds, and reload them after adding files.</summary>
        void SoundTools()
        {
            if (!listening) { Sfx.Reloaded += Redraw; listening = true; }
            var row = Ui.Round(Ui.Panel(list, "Sound tools", new Color(0.06f, 0.08f, 0.11f, 0.92f)));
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
            var row = Ui.Round(Ui.Panel(list, "Sound " + id, new Color(0.06f, 0.08f, 0.11f, 0.92f)));
            Ui.Size(row, -1, 52);
            var t = Ui.Text(row.transform, name + "  <size=15><color=#8A93A6>" + when + "</color></size>", 19, Theme.Text, TextAlignmentOptions.MidlineLeft);
            t.raycastTarget = false;
            Ui.Anchor(t.rectTransform, 0, 0, 0.72f, 1);
            t.rectTransform.offsetMin = new Vector2(20, 0);
            t.textWrappingMode = TextWrappingModes.NoWrap;
            t.overflowMode = TextOverflowModes.Ellipsis;
            int mine = Sfx.CustomCount(id), stock = Sfx.BuiltInCount(id);
            string source = mine > 0 ? $"<color=#E8B85A>Yours · {mine}</color>" : stock > 0 ? "Built-in" : "<color=#6B7280>None</color>";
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
            var row = Ui.Round(Ui.Panel(list, "Firewall", new Color(0.06f, 0.08f, 0.11f, 0.92f)));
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
                var art = (RectTransform)allow.transform;
                Ui.Anchor(art, 0.8f, 0, 1, 1);
                art.offsetMin = new Vector2(4, 9);
                art.offsetMax = new Vector2(-12, -9);
                Tooltip.Attach(allow.GetComponent<Image>(), "<b>Windows asks for admin permission</b>\n<color=#C9CED8>Adds inbound rules for MTG Fabric and its Java engine.</color>");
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
            if (pendingRedraw && list.gameObject.activeInHierarchy) { pendingRedraw = false; Redraw(); }
        }

        /// <summary>One part (game or engine): installed version, what's new, and the Check / Update button.</summary>
        void UpdateRow(bool engine)
        {
            var row = Ui.Round(Ui.Panel(list, engine ? "Update engine" : "Update game", new Color(0.06f, 0.08f, 0.11f, 0.92f)));
            Ui.Size(row, -1, 60);
            string mine = engine ? Engine.Updater.EngineVersion : Engine.Updater.GameVersion;
            bool isNew = engine ? Engine.Updater.EngineNew : Engine.Updater.GameNew;
            var latest = engine ? Engine.Updater.Latest?.engine : Engine.Updater.Latest?.game;
            string state;
            if (!Engine.Updater.CanUpdate) state = "<color=#8A93A6>updates work in the packaged game</color>";
            else if (Engine.Updater.Busy && Engine.Updater.Progress > 0 && Engine.Updater.Progress < 1) state = $"<color=#E8B85A>downloading {Engine.Updater.Progress:P0}</color>";
            else if (isNew) state = $"<color=#E8B85A>new: {latest.version} · {latest.size / (1024 * 1024)} MB</color>";
            else if (Engine.Updater.Latest != null) state = "<color=#4CC38A>up to date</color>";
            else state = Engine.Updater.Status != null ? "<color=#E5A04D>" + Engine.Updater.Status + "</color>" : "";
            if (Engine.Updater.Status != null && Engine.Updater.Status.StartsWith("Installing")) state = "<color=#E8B85A>" + Engine.Updater.Status + "</color>";
            var t = Ui.Text(row.transform, (engine ? "Engine" : "Game") + $"  <size=15><color=#8A93A6>{mine}</color>   {state}</size>",
                20, Theme.Text, TextAlignmentOptions.MidlineLeft);
            t.raycastTarget = false;
            t.textWrappingMode = TextWrappingModes.NoWrap;
            Ui.Anchor(t.rectTransform, 0, 0, 0.78f, 1);
            t.rectTransform.offsetMin = new Vector2(20, 0);
            if (!Engine.Updater.CanUpdate) return;
            var b = Ui.Button(row.transform, isNew ? "Update" : "Check", () =>
            {
                if (isNew) _ = Engine.Updater.Install(engine);
                else _ = Engine.Updater.Check();
            }, 16, (isNew ? "Update " : "Check ") + (engine ? "engine" : "game"));
            if (isNew) Ui.Primary(b); else Theme.Ghost(b);
            b.interactable = !Engine.Updater.Busy;
            var brt = (RectTransform)b.transform;
            Ui.Anchor(brt, 0.8f, 0, 1, 1);
            brt.offsetMin = new Vector2(4, 9);
            brt.offsetMax = new Vector2(-12, -9);
            if (isNew) Tooltip.Attach(b.GetComponent<Image>(), "<b>Downloads and installs it</b>\n<color=#C9CED8>The game closes and opens again by itself. Your decks and runs are kept.</color>");
        }

        static int VolumeIndex(float v) => v <= 0 ? 0 : v < 0.25f ? 1 : v < 0.5f ? 2 : 3;

        void Section(string title)
        {
            var t = Ui.Text(list, title, 14, Theme.TextDim, TextAlignmentOptions.BottomLeft, "Heading");
            t.characterSpacing = 10;
            Ui.Size(t, -1, 40);
        }

        void Note(string text)
        {
            var t = Ui.Text(list, text, 16, Theme.TextDim, TextAlignmentOptions.MidlineLeft);
            Ui.Size(t, -1, 34);
        }

        /// <summary>A labelled row of choices (the menu's segmented style); picking one saves and redraws.</summary>
        void Segments(string label, string[] options, int selected, Action<int> pick)
        {
            var row = Ui.Round(Ui.Panel(list, "Option " + label, new Color(0.06f, 0.08f, 0.11f, 0.92f)));
            Ui.Size(row, -1, 60);
            var t = Ui.Text(row.transform, label, 20, Theme.Text, TextAlignmentOptions.MidlineLeft);
            t.raycastTarget = false;
            t.rectTransform.anchorMin = new Vector2(0, 0);
            t.rectTransform.anchorMax = new Vector2(0.45f, 1);
            t.rectTransform.offsetMin = new Vector2(20, 0);
            t.rectTransform.offsetMax = Vector2.zero;
            var chips = Ui.Rect(row.transform, "Choices");
            chips.anchorMin = new Vector2(0.45f, 0);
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
