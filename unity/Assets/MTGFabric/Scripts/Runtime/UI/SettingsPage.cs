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
            scroll.scrollSensitivity = 30;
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
            Section("SOUND");
            Segments("Sound effects", new[] { "Off", "Low", "Medium", "High" }, VolumeIndex(Preferences.Volume),
                i => { Preferences.Volume = new[] { 0f, 0.18f, 0.35f, 0.6f }[i]; Sfx.Play("click"); });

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

            Section("DISPLAY");
            Segments("Window", new[] { "Window", "Full screen" }, Preferences.Fullscreen ? 1 : 0,
                i => Preferences.Fullscreen = i == 1);

            Section("DEVELOPER");
            Stage.Switch(list, "Developer mode (Test table on the Play page)", Preferences.DevMode,
                x => { Preferences.DevMode = x; Redraw(); DevModeChanged?.Invoke(); });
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
