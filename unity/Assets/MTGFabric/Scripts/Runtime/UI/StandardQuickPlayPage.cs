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

        static bool LocalDrive(string root) => new DriveInfo(root).DriveType is DriveType.Fixed or DriveType.Removable or DriveType.Ram;

        public static IReadOnlyList<Deck> Read(string directory) => Collect(directory, LocalDrive,
            File.GetAttributes, folder => Directory.EnumerateFiles(folder, "*", SearchOption.TopDirectoryOnly));

        internal static string LocalFolder(string directory) => LocalFolder(directory, LocalDrive, File.GetAttributes);

        static string LocalFolder(string directory, Func<string, bool> localDrive, Func<string, FileAttributes> attributes)
        {
            if (!StandardQuickPlaySelection.TryNormalizeLocalPath(directory, out string folder))
                return null;
            string root = Path.GetPathRoot(folder);
            if (string.IsNullOrEmpty(root) || !localDrive(root)) return null;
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
                        return null;
                }
            }
            catch (Exception error) when (error is FileNotFoundException || error is DirectoryNotFoundException)
            { return null; }
            return folder;
        }

        // The metadata operations are explicit so path policy tests can use inert, non-filesystem fixtures.
        static IReadOnlyList<Deck> Collect(string directory, Func<string, bool> localDrive,
            Func<string, FileAttributes> attributes, Func<string, IEnumerable<string>> enumerate)
        {
            string folder = LocalFolder(directory, localDrive, attributes);
            if (folder == null) return Array.Empty<Deck>();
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
        readonly RectTransform list, rows, pasteForm;
        readonly TextMeshProUGUI choosing, status;
        readonly Button human, ai, refresh, play, paste, cancel, save;
        readonly TMP_InputField pasteName, pasteText;
        readonly string pasteDirectory;
        bool saving, previewQueued;
        string previousNotice;
        bool Pasting => pasteForm != null && pasteForm.gameObject.activeSelf;
        Seat editing = Seat.Human;

        public RectTransform Root { get; }

        public StandardQuickPlayPage(Transform parent, Func<IEnumerable<Deck>> decks, Func<string, string, bool> launch,
            Func<bool> canRefresh = null, string pasteDirectory = null)
            : this(parent, decks, WithNotice(launch), canRefresh, pasteDirectory) { }

        internal StandardQuickPlayPage(Transform parent, Func<IEnumerable<Deck>> decks,
            Func<string, string, (bool accepted, string notice)> launch, Func<bool> canRefresh, string pasteDirectory)
        {
            this.pasteDirectory = pasteDirectory;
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
            list = Ui.Rect(Root, "Local deck list");
            Ui.Size(list, -1, 80, -1, 1);
            rows = Ui.ScrollList(list, "Local Standard decks", out var scroll);
            Ui.Stretch(scroll.GetComponent<RectTransform>());

            if (pasteDirectory != null)
            {
                pasteForm = Ui.Rect(Root, "Standard paste form");
                Ui.VCol(pasteForm, 8, 0);
                Ui.Size(pasteForm, -1, 140, -1, 1);
                pasteName = PasteField("Standard deck name", "New deck name (without .txt)", false, StandardDeckPaste.MaxName);
                pasteText = PasteField("Standard deck text", "Paste a list here, e.g. 24 Mountain. Use a Sideboard header for reserves.",
                    true, StandardDeckPaste.MaxCharacters);
                pasteForm.gameObject.SetActive(false);
            }

            status = Ui.Text(Root, "", 16, Theme.TextDim, name: "Standard status");
            Ui.Size(status, -1, 42);
            var actions = Ui.Rect(Root, "Standard actions");
            Ui.HRow(actions, 10, 0, TextAnchor.MiddleRight);
            Ui.Size(actions, -1, 52);
            if (pasteDirectory != null)
            {
                paste = Ui.Button(actions, "Paste list", BeginPaste, 18, "Paste Standard list");
                cancel = Ui.Button(actions, "Cancel", CancelPaste, 18, "Cancel Standard paste");
                save = Ui.Primary(Ui.Button(actions, "Save & select", SavePaste, 18, "Save Standard deck"));
                Ui.Size(paste, 142, 45);
                Ui.Size(cancel, 120, 45);
                Ui.Size(save, 190, 50);
                cancel.gameObject.SetActive(false);
                save.gameObject.SetActive(false);
            }
            refresh = Ui.Button(actions, "Refresh", Refresh, 18, "Refresh Standard decks");
            Ui.Size(refresh, 120, 45);
            play = Ui.Primary(Ui.Button(actions, "Play", Play, 22, "Start Standard vs AI"));
            Ui.Size(play, 164, 50);
            play.interactable = false;
            Root.gameObject.SetActive(false);
        }

        TMP_InputField PasteField(string name, string hint, bool multiline, int limit)
        {
            var field = MenuScreen.Input(pasteForm, hint, multiline);
            field.name = name;
            field.richText = field.textComponent.richText = false;
            field.textComponent.parseCtrlCharacters = false;
            // Keep an extra character so an oversize paste cannot be accepted as a valid truncated list.
            field.characterLimit = limit + 1;
            Ui.Size(field, -1, multiline ? 90 : 42, -1, multiline ? 1 : 0);
            field.onValueChanged.AddListener(_ => QueuePreview());
            return field;
        }

        void SetPasteMode(bool open)
        {
            pasteForm.gameObject.SetActive(open);
            list.gameObject.SetActive(!open);
            paste.gameObject.SetActive(!open);
            refresh.gameObject.SetActive(!open);
            play.gameObject.SetActive(!open);
            cancel.gameObject.SetActive(open);
            save.gameObject.SetActive(open);
            human.interactable = ai.interactable = !open && selection.CanEdit;
        }

        void BeginPaste()
        {
            if (Pasting || saving || !selection.CanEdit || !Root.gameObject.activeInHierarchy) return;
            previousNotice = status.text;
            SetPasteMode(true);
            choosing.text = (editing == Seat.Human ? "Paste your deck." : "Paste the AI deck.") + " Forge checks legality on Play.";
            PreviewPaste();
        }

        // TMP raises one change per character during a paste. Reparse once per frame,
        // not once per prefix of a large list. Save always checks the current fields again.
        void QueuePreview()
        {
            if (previewQueued || !Pasting || saving) return;
            previewQueued = true;
            save.interactable = false;
            MainThread.Post(() =>
            {
                previewQueued = false;
                if (Root != null && Root.gameObject.activeInHierarchy) PreviewPaste();
            });
        }

        void PreviewPaste()
        {
            if (!Pasting || saving) return;
            bool valid = StandardDeckPaste.TryPreview(pasteText.text, out var draft, out string error);
            string nameError = StandardDeckPaste.NameError(pasteName.text);
            save.interactable = valid && nameError == null;
            status.text = valid
                ? $"{draft.Main} main / {draft.Sideboard} sideboard. " + (nameError ?? "Save a new .txt file in Decks.")
                : error;
        }

        void CancelPaste()
        {
            if (!Pasting || saving) return;
            SetPasteMode(false); // keep unsaved text if the player returns
            status.text = previousNotice;
            DrawChoices();
        }

        void SavePaste()
        {
            if (!Pasting || saving || !save.IsInteractable() || !selection.CanEdit || !Root.gameObject.activeInHierarchy) return;
            saving = true;
            try
            {
                if (!StandardDeckPaste.TryPreview(pasteText.text, out var draft, out string error)
                    || !draft.TrySave(pasteDirectory, pasteName.text, out var saved, out error))
                {
                    status.text = error;
                    return;
                }
                selection.Refresh(new[] { saved }.Concat(selection.Decks));
                bool selected = selection.Select(editing, saved.Path);
                SetPasteMode(false);
                pasteName.SetTextWithoutNotify("");
                pasteText.SetTextWithoutNotify("");
                status.text = selected ? "Saved and selected. Forge checks legality on Play." : "Saved to Decks. Refresh to select it.";
                DrawChoices();
            }
            finally { saving = false; }
        }

        /// <summary>Opens the page and loads its current rows; only the finished launch's restore unlocks play.</summary>
        public void Show()
        {
            Root.gameObject.SetActive(true);
            if (Pasting) SetPasteMode(false);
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
            if (Pasting || saving || !selection.CanEdit) return;
            editing = seat;
            DrawChoices();
        }

        void Refresh()
        {
            if (Pasting || saving || !selection.CanEdit || canRefresh?.Invoke() == false) return;
            try
            {
                selection.Refresh(decks());
                status.text = selection.Decks.Count > 0 ? "" : paste != null
                    ? "Paste a Standard list, or put .txt files in your Decks folder and refresh."
                    : "Place saved Standard .txt deck lists in your Decks folder, then Refresh.";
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
                    if (Pasting || saving || !selection.Select(editing, deck.Path)) return;
                    status.text = "";
                    DrawChoices();
                }, 17, "Choose Standard deck");
                Ui.Size(row, -1, 42);
                ConfigureText(row);
                row.interactable = selection.CanEdit;
            }
            human.interactable = ai.interactable = refresh.interactable = selection.CanEdit;
            if (paste != null) paste.interactable = selection.CanEdit;
            play.interactable = selection.CanLaunch;
        }

        static Func<string, string, (bool accepted, string notice)> WithNotice(Func<string, string, bool> launch)
        {
            if (launch == null) throw new ArgumentNullException(nameof(launch));
            return (human, ai) => (launch(human, ai), null);
        }

        void Play()
        {
            if (Pasting || saving || !selection.CanLaunch) return;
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
