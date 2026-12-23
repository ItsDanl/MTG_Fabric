using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using MTGFabric.Cards;
using MTGFabric.Engine;
using MTGFabric.Game;
using MTGFabric.Protocol;
using Newtonsoft.Json.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using DeckMat = MTGFabric.Game.CommanderDeckBackdrop.Mat;

namespace MTGFabric.UI
{
    /// <summary>
    /// Deck editor. The deck lies on a stone table in lanes by mana value, or is shown as a list; below or beside it
    /// you find cards to add. While you edit, a quick check (<see cref="DeckRules"/>, over Forge's card index) marks
    /// problem cards; saving also runs Forge's own Commander check (mtgbridge.DeckCheck) on the saved deck.
    /// Decks are Moxfield-format text files.
    /// </summary>
    public sealed partial class DeckEditor
    {
        readonly RectTransform root;
        readonly Func<ForgeServerSettings> settings;
        readonly Action onClose;
        DeckModel deck;
        string path, baseline; // baseline: parsed deck as loaded or saved
        /// <summary>The open deck's file, if it was ever saved.</summary>
        internal string OpenedFile => path;
        CommanderDeckBackdrop.FileRevision savedDeck;
        readonly CommanderDeckBackdrop.Retirements retiredPlaymats = new CommanderDeckBackdrop.Retirements();
        bool checking;
        readonly CommanderDeckBackdrop.EditChoice playmatEdit = new CommanderDeckBackdrop.EditChoice();
        string savedSleeve, selectedSleeve;
        bool localSleeveFile, sleeveEditable, retrySleeve, unconfirmedSleeve;
        bool SleeveDirty => sleeveEditable && (savedSleeve != selectedSleeve || retrySleeve);
        static readonly string[] Sleeves = { CommanderSleeveChoice.Compass, CommanderSleeveChoice.Tideweave, CommanderSleeveChoice.Emberglass, CommanderSleeveChoice.Moonveil };
        string note; // said together with the next message (e.g. which card became the commander)
        List<DeckRules.Problem> problems = new List<DeckRules.Problem>();

        public DeckEditor(Transform parent, Func<ForgeServerSettings> settings, Action onClose)
        {
            this.settings = settings;
            this.onClose = onClose;
            var bg = Ui.Panel(parent, "Deck Editor", Color.white);
            bg.sprite = Theme.TableSurface();
            root = Ui.Stretch(bg.rectTransform);
            Juice.Appear(root.gameObject, 0.99f);
            Build();
            root.gameObject.SetActive(false);
            // Art picked anywhere (P, the art button): the deck's cards show it at once.
            PreferredPrintings.Changed += RefreshPrinting;
        }

        // What the pointer is on, for P (change art): a card of the deck, or a search result.
        DeckModel.Entry hoveredEntry;
        string hoveredName;

        /// <summary>Each frame while the editor is open: P over a card opens its art (as in games).</summary>
        public void Tick()
        {
            if (root == null || !root.gameObject.activeInHierarchy) return;
            // The visible dialog owns this frame; do not send its keys through to Personalize or the cards.
            if (TickDeckPopup()) return;
            TickLayout();
            finder.Tick();
            if (PersonalPageOpen) { TickPersonalPage(); return; }
            if (TickPersonalEntry()) return;
            if (!Input.GetKeyDown(KeyCode.P)) return;
            if (PrintingPicker.IsOpen) return;
            // Only while actually typing in a box: after a search the box stays "selected" (clicking a card doesn't
            // take that away), which used to turn P off for good.
            if (Ui.Typing()) return;
            if (hoveredEntry != null) PickArt(hoveredEntry);
            else if (hoveredName != null) PrintingPicker.Show(root.parent, hoveredName);
        }

        /// <summary>Closes the editor without saving (the menu is being reset).</summary>
        public void Hide()
        {
            previewGeneration++;
            hoveredEntry = null;
            hoveredName = null;
            ClosePersonalPage(false);
            ParkToolbar(); // Unity rejects reparenting inside the hovered row's OnDisable.
            root.gameObject.SetActive(false);
        }

        /// <summary>Shows a deck. <paramref name="check"/>: also run Forge's check once the cards are looked up.</summary>
        public void Open(string file, bool check = false, string note = null)
        {
            ClosePersonalPage(false);
            root.gameObject.SetActive(true);
            root.SetAsLastSibling();
            this.note = note;
            var snapshot = file != null && File.Exists(file) ? CommanderDeckBackdrop.FileRevision.Read(file) : null;
            retiredPlaymats.Clear(); // opening a deck discards the old editor draft, including any failed migration
            if (deck != null && savedDeck != null &&
                savedDeck.ReuseEditor(snapshot, path, file, baseline, deck.ToText(), out string restoredName))
            {
                deck.Name = restoredName;
                nameInput.text = deck.Title;
                LoadDeckPlaymat(file, true);
                Status("");
                UpdateSaved();
                if (check) Validate();
                return;
            }
            path = file;
            savedDeck = snapshot;
            deck = snapshot != null ? DeckModel.Parse(snapshot.Name, snapshot.Text) : new DeckModel { Name = "New deck" };
            baseline = deck.ToText();
            nameInput.text = deck.Title;
            LoadDeckPlaymat(file, snapshot != null);
            Status("");
            ParkToolbar();
            hoveredEntry = null;
            hoveredName = null;
            ghost = null;
            role = null; // a question asked about the last deck doesn't carry over
            shownQuery = null;
            PaintRoles();
            CloseFilters();
            Arrange();
            var names = deck.Commanders.Concat(deck.Main).Select(e => e.Name).ToList();
            // Group by type once Scryfall's card facts are known; the overlay shows only while something is fetched.
            CardData.Instance.Ensure(names, () =>
            {
                busy.gameObject.SetActive(false);
                Redraw();
                ReadCommander();
                Search(); // the commander's colours are known now
                if (check) Validate();
            }, (done, total) =>
            {
                busy.gameObject.SetActive(true);
                busyText.text = $"Looking up cards\n<color=#BDB7A8>{done} of {total}</color>";
            });
        }

        void LoadDeckPlaymat(string file, bool saved)
        {
            var slots = CommanderDeckBackdrop.Local;
            bool local = saved && slots.IsLocalSlot(file);
            playmatEdit.Open(local, local ? slots.Read(file) : null);
            localSleeveFile = local;
            sleeveEditable = local && savedDeck?.SleeveIdentity != null;
            var sleeves = CommanderDeckSleeve.Local;
            savedSleeve = selectedSleeve = sleeveEditable ? sleeves.Read(file, savedDeck) : null;
            retrySleeve = unconfirmedSleeve = sleeveEditable && sleeves.HasUnconfirmedSave(savedDeck);
        }

        // ------------------------------------------------------------------
        //  Import (replace the deck, or add to it) and export (with or without printings), as EDHPlay has
        // ------------------------------------------------------------------

        RectTransform transferPopup;
        readonly PopupNavigation deckPopupNav = new PopupNavigation();
        Button transferCancel, leaveCancel;
        bool popupWasTyping;
        internal bool OverlayOpen => root != null && root.gameObject.activeInHierarchy
            && ((transferPopup != null && transferPopup.gameObject.activeInHierarchy)
                || (leavePopup != null && leavePopup.gameObject.activeInHierarchy));

        bool TickDeckPopup()
        {
            RectTransform scope = !OverlayOpen || EscapeMenu.HasKeyboard || PrintingPicker.IsOpen || CardDetails.IsOpen
                ? null : leavePopup != null && leavePopup.gameObject.activeInHierarchy ? leavePopup
                : transferPopup;
            Button first = scope == leavePopup ? leaveCancel : transferCancel;
            bool wasTyping = popupWasTyping;
            popupWasTyping = scope != null && Ui.Typing();
            bool cancelPersonalLeave = scope != null && scope == leavePopup && PersonalPageOpen &&
                Application.isFocused && Input.GetButtonDown("Cancel");
            if (scope != null && !popupWasTyping && !wasTyping &&
                (Input.GetKeyDown(KeyCode.Escape) || cancelPersonalLeave))
            {
                PopupNavigation.ClaimFrame();
                if (scope == transferPopup) CloseTransfer();
                else leaveCancel.onClick.Invoke(); // the same safe path as the visible Cancel button
                return true;
            }
            deckPopupNav.Tick(scope, first);
            return scope != null || PrintingPicker.IsOpen || EscapeMenu.HasKeyboard || CardDetails.IsOpen;
        }

        /// <summary>A centred box over the editor: title, the content, a button row. A click outside closes it.</summary>
        RectTransform TransferBox(string title, float height, out RectTransform buttons)
        {
            CloseTransfer();
            transferPopup = BuildTransferPopup(root, title, height, CloseTransfer, out var box, out buttons);
            return box;
        }

        static RectTransform DismissibleBackdrop(Transform parent, string name, Color color, Action dismiss)
        {
            var overlay = Ui.Stretch(Ui.Rect(parent, name));
            // Only this sibling owns dismissal. Surfaces inside the box never bubble to it.
            var scrim = Ui.Panel(overlay, "Dismiss backdrop", color);
            Ui.Stretch(scrim.rectTransform);
            DeckPopupFrame.PointerOnly(Ui.Clickable(scrim.gameObject, dismiss));
            return overlay;
        }

        internal static RectTransform BuildTransferPopup(Transform parent, string title, float height, Action dismiss,
                                               out RectTransform box, out RectTransform buttons, float width = 840)
        {
            var overlay = DismissibleBackdrop(parent, title, new Color(0, 0, 0, 0.78f), dismiss);
            box = Flat.Textured(Ui.Panel(overlay, "Box", Flat.PanelColor), Flat.PanelColor).rectTransform;
            DeckPopupFrame.Fit(box, new Vector2(width, height));
            Ui.VCol(box, 16, 32);
            var rim = DeckParts.Frame(box, 2, Theme.Hex("#59635E"), "Rim");
            rim.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
            var t = Flat.Title(box, title, 40, TextAlignmentOptions.Left);
            t.overflowMode = TextOverflowModes.Overflow;
            Ui.Size(t, -1, 52, -1, 0);
            buttons = Ui.Rect(box, "Buttons");
            Juice.Appear(overlay.gameObject);
            return overlay;
        }

        void CloseTransfer()
        {
            if (transferPopup != null) UnityEngine.Object.Destroy(transferPopup.gameObject);
            transferPopup = null;
        }

        void OpenImport()
        {
            CloseTransfer();
            DeckImportBox box = null;
            void Apply(bool replace)
            {
                var pasted = box.Read(deck.Name, out bool guessed);
                int cards = pasted.Total + pasted.Sideboard.Sum(e => e.Count);
                if (cards == 0) { box.Problem("No cards found"); return; }
                if (replace)
                {
                    note = guessed ? CardData.Front(pasted.Commanders[0].Name) + " is the commander." : null;
                    deck.ReplaceCards(pasted);
                }
                else deck.AddCards(DeckModel.Parse(deck.Name, box.List.text)); // your commander stays: nothing is guessed
                CloseTransfer();
                Redraw();
                Search();
                if (readerEntry == null || !deck.Main.Contains(readerEntry)) ReadCommander();
                UpdateSaved();
                Status((replace ? "Replaced with " : "Added ") + cards + (cards == 1 ? " card" : " cards"));
            }
            box = new DeckImportBox(root, null, CloseTransfer, ("Replace deck", "Import: replace", false, () => Apply(true)),
                ("Add to deck", "Import: add", true, () => Apply(false)));
            transferPopup = box.Root;
            transferCancel = box.Cancel;
        }

        void OpenExport()
        {
            var box = TransferBox("Export", 204, out var buttons);
            buttons.SetAsLastSibling();
            Ui.Size(buttons, -1, 72, -1, 0);
            Ui.HRow(buttons, 16, 0, TextAnchor.MiddleRight);
            transferCancel = Flat.Quiet(buttons, "Cancel", CloseTransfer, "Button Cancel");
            Ui.Size(transferCancel, 160, 72);
            Ui.Size(Ui.Rect(buttons, "Space"), 0, -1, 1, 0);
            void Copy(bool printings)
            {
                GUIUtility.systemCopyBuffer = deck.ToText(printings);
                CloseTransfer();
                Status("Copied");
            }
            Ui.Size(Flat.Quiet(buttons, "Names only", () => Copy(false), "Export: names"), 200, 72);
            var full = Flat.Main(buttons, "Copy with art", () => Copy(true), "Export: printings");
            full.GetComponentInChildren<TextMeshProUGUI>().fontSize = 30;
            Ui.Size(full, 280, 72);
        }

        /// <summary>The art picker for a card of this deck: for this deck only, or for every deck.</summary>
        void PickArt(DeckModel.Entry e)
        {
            PrintingPicker.Show(root.parent, e.Name, e.Printing, printing =>
            {
                if (!deck.Main.Contains(e) && !deck.Commanders.Contains(e)) return;
                int hash = printing.IndexOf('#');
                e.Set = printing.Substring(0, hash);
                e.Number = printing.Substring(hash + 1);
                UpdateSaved();
            });
        }

        /// <summary>Saves to your decks folder (a repo test deck is saved as your own copy).</summary>
        string Save()
        {
            var slots = CommanderDeckBackdrop.Local;
            bool local = slots.IsLocalSlot(path);
            if (local && savedDeck != null && !DeckFileEdited)
            {
                bool wroteSleeve = SleeveDirty;
                if (wroteSleeve && !SaveSleeveOnly()) return null;
                if (playmatEdit.Dirty) return SavePlaymatOnly();
                if (wroteSleeve) { Status("Saved."); return path; }
                if (!savedDeck.IsCurrent(path)) return DeckChangedExternally();
                Status("Already saved.");
                return path;
            }
            if (savedDeck != null && !savedDeck.IsCurrent(path)) return DeckChangedExternally();

            string name = TypedName.Length > 0 ? TypedName : "New deck";
            bool copy = savedDeck != null && !local;
            string text = copy && !DeckFileEdited ? savedDeck.Text : deck.ToText();
            // Changing names, a new deck, or copying a built-in is never permission
            // to replace an occupied local deck or its cosmetics.
            bool fresh = !local || savedDeck == null || !DeckLibrary.SameTarget(path, name);
            string target = DeckLibrary.SaveEditor(name, text, fresh, savedDeck,
                out string error, out bool existed, out var newRevision);
            if (target == null) { Status(Wrong(error)); return null; }
            bool renameRequested = local && savedDeck != null && fresh;
            bool equipped = SleeveDirty;
            var sleeves = CommanderDeckSleeve.Local;
            // A just-saved filename may already name a different file. Treat the source
            // as retired only while the exact destination is held against write and delete.
            // Storage without provable identities can save a copy, never remove the source.
            bool canProveDestination = newRevision?.SleeveIdentity != null;
            using var destination = canProveDestination ? sleeves.HoldDestination(target, newRevision) : null;
            if ((canProveDestination && destination == null) ||
                (!canProveDestination && (newRevision == null || !newRevision.IsCurrent(target))))
            {
                Status(renameRequested ? "The renamed copy may be damaged. Your old deck is still there. Open it again."
                    : "The deck may not be saved. Open it again.");
                return null;
            }
            bool renameSupported = renameRequested && savedDeck.SleeveIdentity != null && destination != null;
            bool renamed = renameSupported;
            string intendedSleeve = equipped ? selectedSleeve : renamed && !existed ? savedSleeve : null;
            var sleeveResult = equipped ? sleeves.SaveOnly(target, newRevision, intendedSleeve) :
                sleeves.CarryTo(savedSleeve, target, newRevision, renamed, existed);
            bool sleeveFailed = sleeveResult != CommanderDeckSleeve.Result.Saved;
            // If the preference could not migrate, preserve the original deck and its sleeve.
            // Never retire an old-name file edited or replaced after the initial save check.
            bool retired = renamed && !sleeveFailed && destination.TryRetireSource(path, savedDeck);
            bool keptSource = renameRequested && !retired;
            if (renamed && keptSource && !equipped && intendedSleeve != null && !sleeveFailed)
            {
                // It became a copy. A copy never inherits a pin from a different file.
                intendedSleeve = null;
                sleeveResult = sleeves.SaveOnly(target, newRevision, null);
                sleeveFailed = sleeveResult != CommanderDeckSleeve.Result.Saved;
            }
            renamed = retired;
            bool hasPlaymatEdit = playmatEdit.Dirty;
            DeckMat? intended = hasPlaymatEdit ? playmatEdit.Selected
                : renamed && !existed ? playmatEdit.Saved : null;
            bool savedPlaymat = slots.Saved(path, target, existed, renamed,
                hasPlaymatEdit, playmatEdit.Selected, retiredPlaymats);
            path = target;
            savedDeck = newRevision;
            deck.Name = savedDeck.Name;
            nameInput.text = deck.Title;
            baseline = deck.ToText();
            LoadDeckPlaymat(target, true);
            if (sleeveFailed)
            {
                selectedSleeve = intendedSleeve;
                retrySleeve = true;
                unconfirmedSleeve = sleeveResult == CommanderDeckSleeve.Result.WriteUnconfirmed;
            }
            if (!savedPlaymat)
            {
                playmatEdit.RetainAfterFailure(intended);
                Status(sleeveFailed ? "Deck saved, but not the playmat and sleeve. Press Save again." : "Deck saved, but not the playmat. Press Save again.");
                UpdateSaved();
                return null; // keep the editor open rather than silently discarding a failed preference write
            }
            if (sleeveFailed)
            {
                string warning = unconfirmedSleeve ? "The sleeve may not be saved. Press Save again." : "The sleeve isn't saved. Press Save again.";
                Status((keptSource ? "Saved as a copy. The old deck is still there. " : "Deck saved. ") + warning);
                UpdateSaved();
                return null;
            }
            Status(!keptSource ? "Saved." : !renameSupported
                ? "Saved as a copy. The old deck is still there."
                : "Saved as a copy. The old deck couldn't be removed.");
            UpdateSaved();
            return target;
        }

        bool SaveSleeveOnly()
        {
            var result = CommanderDeckSleeve.Local.SaveOnly(path, savedDeck, selectedSleeve);
            if (result == CommanderDeckSleeve.Result.Saved)
            {
                savedSleeve = selectedSleeve;
                retrySleeve = unconfirmedSleeve = false;
                return true;
            }
            retrySleeve = true;
            unconfirmedSleeve = result == CommanderDeckSleeve.Result.WriteUnconfirmed;
            if (result == CommanderDeckSleeve.Result.Changed) DeckChangedExternally();
            else if (unconfirmedSleeve) Status("The sleeve may not be saved. Press Save again.");
            else Status("The sleeve isn't saved. Press Save again.");
            return false;
        }

        string SavePlaymatOnly()
        {
            var result = CommanderDeckBackdrop.Local.SaveOnly(path, savedDeck, playmatEdit.Selected, retiredPlaymats);
            switch (result)
            {
                case CommanderDeckBackdrop.PreferenceSave.Saved:
                    LoadDeckPlaymat(path, true);
                    Status("Saved.");
                    return path;
                case CommanderDeckBackdrop.PreferenceSave.Changed:
                    return DeckChangedExternally();
                case CommanderDeckBackdrop.PreferenceSave.WriteFailed:
                    playmatEdit.RetainAfterFailure(playmatEdit.Selected);
                    Status("The playmat isn't saved. Press Save again.");
                    return null;
                default:
                    Status("The deck file can't be found. The playmat isn't saved.");
                    return null;
            }
        }

        string DeckChangedExternally()
        {
            Status("Another program changed this deck, so your edits weren't saved. Open it again.");
            return null;
        }

        bool DeckFileEdited => deck != null && (deck.ToText() != baseline ||
            TypedName != (deck.Name ?? "").Trim());

        /// <summary>Cards, name or local playmat changed since opening or saving.</summary>
        public bool IsOpen => root != null && root.gameObject.activeInHierarchy;
        public bool HasUnsavedChanges => IsOpen && Unsaved;
        bool Unsaved => deck != null && (playmatEdit.Dirty || SleeveDirty || DeckFileEdited);

        RectTransform leavePopup;

        /// <summary>Back: leave straight away, or first ask "Save changes?" when there are unsaved edits.</summary>
        void TryClose()
        {
            if (!Unsaved) { Close(); return; }
            if (leavePopup != null) UnityEngine.Object.Destroy(leavePopup.gameObject);
            leavePopup = BuildTransferPopup(root, "Save changes?", 204, Dismiss, out _, out var row, 780);
            leavePopup.name = "Save Changes Popup";
            Ui.Size(row, -1, 72, -1, 0);
            Ui.HRow(row, 16, 0, TextAnchor.MiddleRight);
            void Dismiss()
            {
                if (leavePopup != null)
                {
                    leavePopup.gameObject.SetActive(false);
                    UnityEngine.Object.Destroy(leavePopup.gameObject);
                }
                leavePopup = null;
            }
            leaveCancel = Flat.Quiet(row, "Cancel", Dismiss, "Button Cancel");
            Ui.Size(leaveCancel, 160, 72);
            Ui.Size(Ui.Rect(row, "Space"), 0, -1, 1, 0);
            Ui.Size(Flat.Quiet(row, "Don't save", () => { Dismiss(); Close(); }, "Button Don't save"), 200, 72);
            var save = Flat.Main(row, "Save", () =>
            {
                Dismiss();
                if (Save() != null) Close(); // a failed save stays in the editor (the status line says why)
            }, "Button Save");
            Ui.Size(save, 220, 72);
        }

        void Close()
        {
            Hide();
            onClose();
        }

        /// <summary>The name in the field. Untouched it stays the deck's own, however the field spells it: opening a deck is no renaming.</summary>
        string TypedName => deck != null && nameInput.text.Trim() == deck.Title ? deck.Name : nameInput.text.Trim();

        /// <summary>Unsaved edits, or a saved deck Forge hasn't judged in this exact form.</summary>
        bool Changed => deck == null || path == null || deck.ToText() != baseline || TypedName != deck.Name;

        /// <summary>Saves, then lets Forge judge the saved deck: its answer replaces the quick check's.</summary>
        void SaveAndCheck()
        {
            string file = Save();
            if (file != null && deck.Total == DeckRules.DeckSize && deck.Commanders.Count > 0) CheckWithForge(file);
        }

        void Validate()
        {
            string file = Unsaved || path == null ? Save() : path;
            if (file != null) CheckWithForge(file);
        }

        void CheckWithForge(string file)
        {
            if (checking) return;
            checking = true;
            UpdateSaved();
            var s = settings();
            ForgeTool.Run(s, "mtgbridge.DeckCheck", new[] { s.ForgeGuiDirectory + Path.DirectorySeparatorChar + "res", file }, line => MainThread.Post(() =>
            {
                checking = false;
                try
                {
                    var r = JObject.Parse(line ?? "{}");
                    DeckLegality.Record(r); // the play menu offers only decks Forge accepted
                    var said = r["problems"]?.Select(p => (string)p).ToList() ?? new List<string>();
                    if ((bool?)r["ok"] != true) Status(Wrong(string.Join("\n", said.Take(4))));
                }
                catch (Newtonsoft.Json.JsonException)
                {
                    Status(Wrong("Forge couldn't check the deck"));
                }
                UpdateSaved();
            }));
        }
    }
}
