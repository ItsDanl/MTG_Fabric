using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Deck = MTGFabric.UI.StandardQuickPlaySelection.Deck;
using Seat = MTGFabric.UI.StandardQuickPlaySelection.Seat;

namespace MTGFabric.UI
{
    /// <summary>Transient selections over caller-supplied deck identities. Never opens a deck or checks its rules.</summary>
    public sealed class StandardQuickPlaySelection
    {
        public enum Seat { Human, Ai }
        public readonly struct Deck
        {
            public Deck(string name, string path) { Name = name; Path = path; }
            public string Name { get; }
            public string Path { get; }
        }

        Dictionary<string, Deck> byPath = new Dictionary<string, Deck>(StringComparer.OrdinalIgnoreCase);
        bool submitting, accepted;
        public IReadOnlyList<Deck> Decks { get; private set; } = Array.Empty<Deck>();
        public string HumanPath { get; private set; }
        public string AiPath { get; private set; }
        public bool CanEdit => !submitting && !accepted;
        public bool CanLaunch => CanEdit && HumanPath != null && AiPath != null;

        public void BeginVisit()
        {
            if (!submitting) accepted = false;
        }

        public void Refresh(IEnumerable<Deck> entries)
        {
            if (!CanEdit) return;
            var updated = new Dictionary<string, Deck>(StringComparer.OrdinalIgnoreCase);
            foreach (var entry in entries ?? Array.Empty<Deck>())
            {
                string name = entry.Name?.Trim();
                // TextMesh Pro interprets backslash escapes even when rich text is disabled.
                if (string.IsNullOrEmpty(name) || name.Any(c => char.IsControl(c) || c == '\\' || c == '\u2028' || c == '\u2029') ||
                    !IsLocalTextPath(entry.Path))
                    continue;
                if (!updated.ContainsKey(entry.Path)) updated.Add(entry.Path, new Deck(name, entry.Path));
            }
            byPath = updated;
            Decks = Array.AsReadOnly(byPath.Values.OrderBy(d => d.Name, StringComparer.OrdinalIgnoreCase)
                .ThenBy(d => d.Path, StringComparer.Ordinal).ToArray());
            HumanPath = CurrentPath(HumanPath);
            AiPath = CurrentPath(AiPath);
        }

        string CurrentPath(string selection) => selection != null && byPath.TryGetValue(selection, out var deck)
            ? deck.Path : null;

        public bool Select(Seat seat, string path)
        {
            if (!CanEdit || (seat != Seat.Human && seat != Seat.Ai)) return false;
            string current = CurrentPath(path);
            if (current == null) return false;
            if (seat == Seat.Human) HumanPath = current;
            else AiPath = current;
            return true;
        }

        public string DeckName(Seat seat)
        {
            string path = seat == Seat.Human ? HumanPath : AiPath;
            return path != null && byPath.TryGetValue(path, out var deck) ? deck.Name : null;
        }

        /// <summary>The caller returns false for an expected rejection; both choices remain available to retry.</summary>
        public bool TryLaunch(Func<string, string, bool> launch)
        {
            if (!CanLaunch || launch == null) return false;
            submitting = true;
            try
            {
                accepted = launch(HumanPath, AiPath);
                return accepted;
            }
            finally { submitting = false; }
        }

        static bool IsLocalTextPath(string path) => TryNormalizeLocalPath(path, out string normalized) &&
            string.Equals(path, normalized, StringComparison.Ordinal) &&
            string.Equals(Path.GetExtension(normalized), ".txt", StringComparison.OrdinalIgnoreCase);

        internal static bool TryNormalizeLocalPath(string path, out string normalized)
        {
            normalized = null;
            if (string.IsNullOrWhiteSpace(path) || path.IndexOfAny(new[] { '"', '\r', '\n' }) >= 0 ||
                !Path.IsPathFullyQualified(path) || path.StartsWith(@"\\", StringComparison.Ordinal) ||
                path.StartsWith("//", StringComparison.Ordinal)) return false;
            try
            {
                string full = Path.GetFullPath(path);
                if (full.StartsWith(@"\\", StringComparison.Ordinal) || full.StartsWith("//", StringComparison.Ordinal))
                    return false;
                normalized = full;
                return true;
            }
            catch (Exception error) when (error is ArgumentException || error is NotSupportedException || error is IOException)
            { return false; }
        }
    }

    /// <summary>Names and paths of top-level saved decks only; never reads or parses deck contents.</summary>
    public static class StandardQuickPlayDeckFiles
    {
        const FileAttributes NonLocal = FileAttributes.ReparsePoint | FileAttributes.Offline | FileAttributes.Device;

        public static IReadOnlyList<Deck> Read(string directory) => Collect(directory,
            root => new DriveInfo(root).DriveType is DriveType.Fixed or DriveType.Removable or DriveType.Ram,
            File.GetAttributes, folder => Directory.EnumerateFiles(folder, "*", SearchOption.TopDirectoryOnly));

        // The metadata operations are explicit so path policy tests can use inert, non-filesystem fixtures.
        static IReadOnlyList<Deck> Collect(string directory, Func<string, bool> localDrive,
            Func<string, FileAttributes> attributes, Func<string, IEnumerable<string>> enumerate)
        {
            if (!StandardQuickPlaySelection.TryNormalizeLocalPath(directory, out string folder))
                return Array.Empty<Deck>();
            string root = Path.GetPathRoot(folder);
            if (string.IsNullOrEmpty(root) || !localDrive(root)) return Array.Empty<Deck>();
            if (folder.Length > root.Length) folder = folder.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);

            var parents = new Stack<string>();
            for (string current = folder; !string.IsNullOrEmpty(current); current = Path.GetDirectoryName(current))
                parents.Push(current);
            try
            {
                foreach (string parent in parents)
                {
                    // Refuse a linked or offline ancestor before inspecting any of its descendants.
                    if ((attributes(parent) & (NonLocal | FileAttributes.Directory)) != FileAttributes.Directory)
                        return Array.Empty<Deck>();
                }
            }
            catch (Exception error) when (error is FileNotFoundException || error is DirectoryNotFoundException)
            { return Array.Empty<Deck>(); }

            var decks = new List<Deck>();
            foreach (string path in enumerate(folder))
            {
                if (!StandardQuickPlaySelection.TryNormalizeLocalPath(path, out string normalized) ||
                    !string.Equals(Path.GetDirectoryName(normalized), folder, StringComparison.OrdinalIgnoreCase) ||
                    !string.Equals(Path.GetExtension(normalized), ".txt", StringComparison.OrdinalIgnoreCase)) continue;
                try
                {
                    if ((attributes(normalized) & (NonLocal | FileAttributes.Directory)) == 0)
                        decks.Add(new Deck(Path.GetFileNameWithoutExtension(normalized), normalized));
                }
                catch (Exception error) when (error is FileNotFoundException || error is UnauthorizedAccessException)
                { /* File disappeared or became unavailable during the listing; skip that row. */ }
            }
            return decks.AsReadOnly();
        }
    }

    /// <summary>Text-only Standard page. Its owner supplies deck rows and the dedicated launch callback.</summary>
    public sealed class StandardQuickPlayPage
    {
        readonly Func<IEnumerable<Deck>> decks;
        readonly Func<string, string, (bool accepted, string notice)> launch;
        readonly Func<bool> canRefresh;
        readonly StandardQuickPlaySelection selection = new StandardQuickPlaySelection();
        readonly RectTransform rows;
        readonly TextMeshProUGUI choosing, status;
        readonly Button human, ai, refresh, play;
        Seat editing = Seat.Human;

        public RectTransform Root { get; }
        internal Button InitialFocus => human;

        public StandardQuickPlayPage(Transform parent, Func<IEnumerable<Deck>> decks, Func<string, string, bool> launch,
            Func<bool> canRefresh = null) : this(parent, decks, WithNotice(launch), canRefresh) { }

        internal StandardQuickPlayPage(Transform parent, Func<IEnumerable<Deck>> decks,
            Func<string, string, (bool accepted, string notice)> launch, Func<bool> canRefresh)
        {
            this.decks = decks ?? throw new ArgumentNullException(nameof(decks));
            this.launch = launch ?? throw new ArgumentNullException(nameof(launch));
            this.canRefresh = canRefresh;
            Root = Ui.Stretch(Ui.Rect(parent, "Standard vs AI page"), 22, 18, 22, 18);
            Ui.VCol(Root, 10, 10);
            Ui.Size(Ui.Text(Root, "Standard vs AI", 30, Theme.Gold), -1, 40);
            Ui.Size(Ui.Text(Root, "One game · bundled rules · up to 256 cards per deck, including sideboard.", 17, Theme.TextDim), -1, 36);

            var seats = Ui.Rect(Root, "Deck selections");
            Ui.HRow(seats, 10, 0);
            Ui.Size(seats, -1, 54);
            human = Ui.Button(seats, "Your deck", () => ChooseFor(Seat.Human), 18, "Select your Standard deck");
            ai = Ui.Button(seats, "AI deck", () => ChooseFor(Seat.Ai), 18, "Select the AI Standard deck");
            Ui.Size(human, 0, 54, 1);
            Ui.Size(ai, 0, 54, 1);
            ConfigureText(human);
            ConfigureText(ai);

            choosing = Ui.Text(Root, "", 16, Theme.TextDim);
            Ui.Size(choosing, -1, 25);
            var list = Ui.Rect(Root, "Local deck list");
            Ui.Size(list, -1, 80, -1, 1);
            rows = Ui.ScrollList(list, "Local Standard decks", out var scroll);
            Ui.Stretch(scroll.GetComponent<RectTransform>());

            status = Ui.Text(Root, "", 16, Theme.TextDim, name: "Standard status");
            Ui.Size(status, -1, 42);
            var actions = Ui.Rect(Root, "Standard actions");
            Ui.HRow(actions, 10, 0, TextAnchor.MiddleRight);
            Ui.Size(actions, -1, 52);
            refresh = Ui.Button(actions, "Refresh", Refresh, 18, "Refresh Standard decks");
            Ui.Size(refresh, 120, 45);
            play = Ui.Primary(Ui.Button(actions, "Play", Play, 22, "Start Standard vs AI"));
            Ui.Size(play, 164, 50);
            play.interactable = false;
            Root.gameObject.SetActive(false);
        }

        /// <summary>Opens the page and loads its current rows; only the finished launch's restore unlocks play.</summary>
        public void Show()
        {
            Root.gameObject.SetActive(true);
            Refresh();
        }

        internal void RestoreAfterLocalGame()
        {
            selection.BeginVisit();
            status.text = "";
            DrawChoices(); // use the same selections and cached rows; do not open the deck directory
        }

        public void Hide() => Root.gameObject.SetActive(false);

        void ChooseFor(Seat seat)
        {
            editing = seat;
            DrawChoices();
        }

        void Refresh()
        {
            if (canRefresh?.Invoke() == false) return;
            try
            {
                selection.Refresh(decks());
                status.text = selection.Decks.Count == 0 ? "Place saved Standard .txt deck lists in your Decks folder, then Refresh." : "";
            }
            catch (Exception error) when (error is IOException || error is UnauthorizedAccessException || error is ArgumentException)
            {
                selection.Refresh(Array.Empty<Deck>());
                status.text = "Could not refresh the local deck list.";
            }
            DrawChoices();
        }

        void DrawChoices()
        {
            Ui.SetLabel(human, "Your deck: " + (selection.DeckName(Seat.Human) ?? "Choose"));
            Ui.SetLabel(ai, "AI deck: " + (selection.DeckName(Seat.Ai) ?? "Choose"));
            choosing.text = editing == Seat.Human ? "Choose your deck" : "Choose the AI deck";
            Ui.Clear(rows);
            string selected = editing == Seat.Human ? selection.HumanPath : selection.AiPath;
            foreach (var deck in selection.Decks)
            {
                var row = Ui.Button(rows, deck.Path == selected ? "Selected: " + deck.Name : deck.Name, () =>
                {
                    if (!selection.Select(editing, deck.Path)) return;
                    status.text = "";
                    DrawChoices();
                }, 17, "Choose Standard deck");
                Ui.Size(row, -1, 42);
                ConfigureText(row);
                row.interactable = selection.CanEdit;
            }
            human.interactable = ai.interactable = refresh.interactable = selection.CanEdit;
            play.interactable = selection.CanLaunch;
        }

        static Func<string, string, (bool accepted, string notice)> WithNotice(Func<string, string, bool> launch)
        {
            if (launch == null) throw new ArgumentNullException(nameof(launch));
            return (human, ai) => (launch(human, ai), null);
        }

        void Play()
        {
            if (!selection.CanLaunch) return;
            string notice = null;
            bool accepted = selection.TryLaunch((human, ai) =>
            {
                var result = launch(human, ai);
                notice = result.notice;
                return result.accepted;
            });
            status.text = accepted
                ? "Starting Standard with Forge…"
                : notice ?? "Could not start. Both deck choices are still selected.";
            DrawChoices();
        }

        static void ConfigureText(Button button)
        {
            var label = button.GetComponentInChildren<TextMeshProUGUI>();
            label.richText = false;
            label.overflowMode = TextOverflowModes.Ellipsis;
        }
    }
}
