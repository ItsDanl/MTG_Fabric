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

    /// <summary>
    /// Standard against the computer: your deck and the AI's side by side, like the Commander page. Its owner draws the
    /// decks, opens the chooser and starts the game.
    /// </summary>
    public sealed class StandardQuickPlayPage
    {
        /// <summary>Draws one deck; a null path is an empty place.</summary>
        public delegate Button PlateOf(Transform parent, string path, float width, float height, Action click);
        /// <summary>Lets the player pick one of these paths.</summary>
        public delegate void Chooser(string title, IReadOnlyList<string> paths, string current, Action<string> picked);

        const float Pad = 48, Half = 412, RightColumn = 500, Top = 210, Height = 590; // as on the Commander page
        readonly Func<IEnumerable<Deck>> decks;
        readonly Func<string, string, (bool accepted, string notice)> launch;
        readonly Func<bool> canRefresh;
        readonly PlateOf plate;
        readonly Chooser choose;
        readonly StandardQuickPlaySelection selection = new StandardQuickPlaySelection();
        readonly TextMeshProUGUI status;
        readonly Button play;
        readonly Action import;
        Button human, ai;

        public RectTransform Root { get; }
        internal Button InitialFocus => human;

        public StandardQuickPlayPage(Transform parent, Func<IEnumerable<Deck>> decks,
            Func<string, string, (bool accepted, string notice)> launch, Func<bool> canRefresh, PlateOf plate, Chooser choose,
            Action import = null)
        {
            this.import = import;
            this.decks = decks ?? throw new ArgumentNullException(nameof(decks));
            this.launch = launch ?? throw new ArgumentNullException(nameof(launch));
            this.canRefresh = canRefresh;
            this.plate = plate ?? throw new ArgumentNullException(nameof(plate));
            this.choose = choose ?? throw new ArgumentNullException(nameof(choose));
            Root = Ui.Stretch(Ui.Rect(parent, "Standard vs AI page"));
            Flat.At(Flat.Line(Root, "You", 24, Flat.Dim, TextAlignmentOptions.MidlineLeft), Pad, 152, 200, 44);
            Flat.At(Flat.Line(Root, "AI", 24, Flat.Dim, TextAlignmentOptions.MidlineLeft), RightColumn, 152, 200, 44);
            status = Flat.Line(Root, "", 20, Flat.Dim, TextAlignmentOptions.MidlineLeft, "Standard status");
            status.textWrappingMode = TextWrappingModes.Normal;
            Flat.At(status, Pad + 170, 840, 340, 60);
            play = Flat.Main(Root, "Start match", Play, "Start Standard vs AI");
            play.GetComponentInChildren<TextMeshProUGUI>().fontSize = 32;
            Flat.At(play, 592, 830, 320, 76);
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
            if (!selection.CanEdit) return;
            Refresh(); // a deck saved a moment ago is offered too
            if (!Root.gameObject.activeInHierarchy || selection.Decks.Count == 0) return;
            choose(seat == Seat.Human ? "Choose your deck" : "Choose a deck for the AI", selection.Decks.Select(d => d.Path).ToList(),
                seat == Seat.Human ? selection.HumanPath : selection.AiPath, path =>
                {
                    if (!selection.Select(seat, path)) return;
                    status.text = "";
                    DrawChoices();
                });
        }

        void Refresh()
        {
            if (canRefresh?.Invoke() == false) return;
            try
            {
                selection.Refresh(decks());
                status.text = selection.Decks.Count == 0 ? "You have no Standard deck yet" : "";
            }
            catch (Exception error) when (error is IOException || error is UnauthorizedAccessException || error is ArgumentException)
            {
                selection.Refresh(Array.Empty<Deck>());
                status.text = "Your decks can't be read right now.";
            }
            DrawChoices();
        }

        void DrawChoices()
        {
            human = Seated(human, Seat.Human, selection.HumanPath, Pad, "Select your Standard deck");
            ai = Seated(ai, Seat.Ai, selection.AiPath, RightColumn, "Select the AI Standard deck");
            // Without a deck the way on is to get one.
            Ui.SetLabel(play, NeedsDeck ? "Import a deck" : "Start match");
            Craft.SetUsable(play, NeedsDeck || selection.CanLaunch);
        }

        /// <summary>Draws a seat again. The keyboard's place stays on it.</summary>
        Button Seated(Button old, Seat seat, string path, float x, string name)
        {
            var es = UnityEngine.EventSystems.EventSystem.current;
            bool focused = old != null && es != null && es.currentSelectedGameObject == old.gameObject;
            if (old != null)
            {
                old.gameObject.SetActive(false);
                UnityEngine.Object.Destroy(old.gameObject);
            }
            var b = plate(Root, path, Half, Height, () => ChooseFor(seat));
            b.name = name;
            b.interactable = selection.CanEdit;
            Flat.At(b, x, Top, Half, Height);
            if (focused) es.SetSelectedGameObject(b.gameObject);
            return b;
        }

        bool NeedsDeck => import != null && selection.Decks.Count == 0;

        void Play()
        {
            if (NeedsDeck) { import(); return; }
            if (!selection.CanLaunch) return;
            string notice = null;
            bool accepted = selection.TryLaunch((human, ai) =>
            {
                var result = launch(human, ai);
                notice = result.notice;
                return result.accepted;
            });
            status.text = accepted
                ? "Starting…"
                : notice ?? "Could not start. Try again.";
            DrawChoices();
        }
    }
}
