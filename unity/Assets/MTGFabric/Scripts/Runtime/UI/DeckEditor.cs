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
        CommanderDeckBackdrop.FileRevision savedDeck;
        readonly CommanderDeckBackdrop.Retirements retiredPlaymats = new CommanderDeckBackdrop.Retirements();
        bool checking;
        readonly CommanderDeckBackdrop.EditChoice playmatEdit = new CommanderDeckBackdrop.EditChoice();
        readonly Button[] playmatButtons = new Button[3];
        TextMeshProUGUI playmatHint;
        readonly Button[] sleeveButtons = new Button[5];
        TextMeshProUGUI sleeveHint;
        string savedSleeve, selectedSleeve;
        bool localSleeveFile, sleeveEditable, retrySleeve, unconfirmedSleeve;
        bool SleeveDirty => sleeveEditable && (savedSleeve != selectedSleeve || retrySleeve);
        static readonly string[] Sleeves = { null, CommanderSleeveChoice.Compass, CommanderSleeveChoice.Tideweave, CommanderSleeveChoice.Emberglass, CommanderSleeveChoice.Moonveil };
        static readonly string[] SleeveLabels = { "Inherit", "Compass", "Tideweave", "Emberglass", "Moonveil" };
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
                nameInput.text = restoredName;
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
            nameInput.text = deck.Name;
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

        void BuildDeckPlaymat(RectTransform parent)
        {
            var card = Ui.Round(Ui.Panel(parent, "Deck playmat", Theme.Panel, false)).rectTransform;
            Ui.Size(card, -1, 144);
            var body = Ui.Stretch(Ui.Rect(card, "Playmat choices"));
            Ui.VCol(body, 2, 7);
            var title = Ui.Text(body, "PLAYMAT", 18, Theme.TextDim, TextAlignmentOptions.MidlineLeft);
            title.characterSpacing = 2;
            Ui.Size(title, -1, 23);
            playmatHint = Ui.Text(body, "", 17, Theme.Text, TextAlignmentOptions.MidlineLeft, "Playmat status");
            Ui.Size(playmatHint, -1, 43);
            var choices = Ui.Rect(body, "Equip playmat");
            Ui.Size(choices, -1, 52);
            Ui.HRow(choices, 6, 0, expandWidth: true);
            for (int i = 0; i < playmatButtons.Length; i++)
            {
                int option = i;
                var button = Ui.Button(choices, "", () => ChooseDeckPlaymat(option), 18,
                    "Playmat " + MatName(MatFor(option)));
                Ui.Size(button, 0, 52, 1);
                playmatButtons[i] = button;
            }
        }

        void BuildDeckSleeve(RectTransform parent)
        {
            var card = Ui.Round(Ui.Panel(parent, "Deck library sleeve", Theme.Panel, false)).rectTransform;
            Ui.Size(card, -1, 148);
            var body = Ui.Stretch(Ui.Rect(card, "Sleeve choices"));
            Ui.VCol(body, 3, 6);
            sleeveHint = Ui.Text(body, "", 16, Theme.TextDim, TextAlignmentOptions.MidlineLeft, "Sleeve status");
            Ui.Size(sleeveHint, -1, 26);
            var row = Ui.Rect(body, "Equip library sleeve");
            Ui.Size(row, -1, 103);
            Ui.HRow(row, 4, 0, expandWidth: true);
            for (int i = 0; i < sleeveButtons.Length; i++)
            {
                int index = i;
                var button = Ui.Button(row, SleeveLabels[i], () =>
                {
                    if (!sleeveEditable || !PersonalPageOpen || PersonalInputBlocked()) return;
                    selectedSleeve = Sleeves[index];
                    RefreshSleeve();
                }, 16, "Sleeve " + SleeveLabels[i]);
                Ui.Size(button, 0, 101, 1);
                if (index != 0)
                {
                    var sample = Ui.Panel(button.transform, "Sleeve swatch", Color.white, false);
                    sample.sprite = CommanderSleeveArt.For(Sleeves[index]);
                    sample.preserveAspect = true;
                    Ui.Stretch(sample.rectTransform, 8, 29, 8, 5);
                }
                var label = button.GetComponentInChildren<TextMeshProUGUI>();
                Ui.Anchor(label.rectTransform, 0,0,1,index == 0 ? 1 : 0);
                label.rectTransform.offsetMin = new Vector2(4,2);
                label.rectTransform.offsetMax = new Vector2(-4,index == 0 ? -2 : 29);
                label.enableAutoSizing = true;
                label.fontSizeMin = 13;
                label.fontSizeMax = 16;
                sleeveButtons[i] = button;
            }
        }

        void RefreshSleeve()
        {
            if (sleeveHint == null) return;
            string profile = CommanderSleeveChoice.Label(Preferences.SleeveProfile.Selected);
            bool renameBecomesCopy = localSleeveFile && savedDeck?.SleeveIdentity == null &&
                !DeckLibrary.SameTarget(path, nameInput.text);
            sleeveHint.text = !sleeveEditable ? (renameBecomesCopy ? "New name saves a copy here"
                : localSleeveFile ? "Sleeve unavailable on this drive" : "Sleeve: save a local copy first")
                : unconfirmedSleeve ? "Sleeve save uncertain; retry"
                : retrySleeve ? "Sleeve not saved; retry Save"
                : SleeveDirty ? "Choose Save to equip this sleeve." : selectedSleeve == null ? "Sleeve: profile (" + profile + ")" : "Equipped on this deck: " + CommanderSleeveChoice.Label(selectedSleeve);
            for (int i = 0; i < sleeveButtons.Length; i++)
            {
                bool on = sleeveEditable && selectedSleeve == Sleeves[i];
                sleeveButtons[i].interactable = sleeveEditable;
                var label = sleeveButtons[i].GetComponentInChildren<TextMeshProUGUI>();
                label.text = SleeveLabels[i] + (on ? " · Selected" : "");
                label.color = on ? Theme.Gold : Theme.Text;
                label.fontStyle = on ? FontStyles.Bold : FontStyles.Normal;
                sleeveButtons[i].GetComponent<Image>().color = on ? Theme.PanelActive : Theme.Background;
            }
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
            RefreshSleeve();
            RefreshDeckPlaymat();
        }

        static DeckMat? MatFor(int option) => option == 0 ? null : option == 1 ? DeckMat.Stone : DeckMat.Astral;
        static string MatName(DeckMat? mat) => mat == DeckMat.Astral ? "Astral" : mat == DeckMat.Stone ? "Stone" : "Inherit";

        void RefreshDeckPlaymat()
        {
            if (playmatHint == null) return;
            bool stone = CommanderTableSurface.Stone != null;
            bool astral = stone && CommanderTableSurface.Astral != null;
            DeckMat? profile = CommanderDeckBackdrop.Parse(Preferences.CommanderBackdrop);
            var picked = playmatEdit.Selected;
            string selected = picked.HasValue ? MatName(picked) : "Inherit (" + MatName(profile) + ")";
            string detail = !stone ? "Built-in playmats unavailable."
                : !astral && (picked ?? profile) == DeckMat.Astral ? "Astral unavailable; using Stone."
                : "Your table in Commander Focus (3+ seats). Online, others see a small seat accent.";
            string status = playmatEdit.Failed ? "Not saved. Press Save to retry."
                : playmatEdit.Dirty ? selected + " · Save to equip."
                : picked.HasValue ? selected + " equipped." : "Profile default: " + MatName(profile) + ".";
            playmatHint.text = !playmatEdit.Editable ? "Save locally to choose a playmat.\nUsing your profile default."
                : status + "\n" + detail;
            for (int i = 0; i < playmatButtons.Length; i++)
            {
                var button = playmatButtons[i];
                var label = button.GetComponentInChildren<TextMeshProUGUI>();
                DeckMat? mat = MatFor(i);
                bool active = playmatEdit.Editable && picked == mat;
                button.interactable = playmatEdit.Editable && (i == 0 || (i == 1 ? stone : astral));
                label.text = MatName(mat) + (active ? "  (selected)" : "");
                label.color = active ? Theme.Gold : Theme.Text;
                label.fontStyle = active ? FontStyles.Bold : FontStyles.Normal;
                button.GetComponent<Image>().color = active ? Theme.PanelActive : Theme.Background;
            }
        }

        void ChooseDeckPlaymat(int option)
        {
            if (!PersonalPageOpen || PersonalInputBlocked() || !playmatButtons[option].IsInteractable()) return;
            if (!File.Exists(path)) { LoadDeckPlaymat(path, false); return; }
            if (playmatEdit.Select(MatFor(option))) RefreshDeckPlaymat();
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
                                               out RectTransform box, out RectTransform buttons)
        {
            var overlay = DismissibleBackdrop(parent, title, new Color(0, 0, 0, 0.78f), dismiss);
            box = PopupSurface.Style(Ui.Panel(overlay, "Box", Theme.Panel)).rectTransform;
            box.anchorMin = box.anchorMax = new Vector2(0.5f, 0.5f);
            box.sizeDelta = new Vector2(840, height);
            DeckPopupFrame.Fit(box, new Vector2(840, height));
            Ui.VCol(box, 12, 28);
            var t = Ui.Text(box, title + " deck", 32, Theme.Text, TextAlignmentOptions.MidlineLeft);
            if (Theme.Display != null) t.font = Theme.Display;
            Ui.Size(t, -1, 44, -1, 0);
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
            var box = TransferBox("Import", 640, out var buttons);
            var help = Ui.Text(box, "Add to the deck or replace its contents. Your changes stay in the editor until you save.", 20, Theme.TextDim, TextAlignmentOptions.MidlineLeft);
            Ui.Size(help, -1, 50, -1, 0);
            var input = DeckPasteControl.Build(box, "Paste or type a deck list (Moxfield, Archidekt, MTG Arena...)", out var importStatus);
            buttons.SetAsLastSibling();
            Ui.Size(buttons, -1, 52, -1, 0);
            Ui.HRow(buttons, 10, 0, TextAnchor.MiddleRight);
            var cancel = Ui.Button(buttons, "Cancel", CloseTransfer, 18);
            PopupSurface.Action(cancel, false);
            Ui.Size(cancel, 128);
            Ui.Size(Ui.Rect(buttons, "Separate cancel from import"), 16, -1, 1, 0);
            void Apply(bool replace)
            {
                var pasted = DeckModel.Parse(deck.Name, input.text ?? "");
                int cards = pasted.Total + pasted.Sideboard.Sum(e => e.Count);
                if (cards == 0) { importStatus.text = "Nothing to import. Use card lines such as \"1 Sol Ring\"."; return; }
                if (replace)
                {
                    note = pasted.ApplyCommanderImportFallback() ? "First deck card set as commander." : null;
                    deck.ReplaceCards(pasted);
                }
                else deck.AddCards(pasted);
                CloseTransfer();
                Redraw();
                Search();
                if (readerEntry == null || !deck.Main.Contains(readerEntry)) ReadCommander();
                UpdateSaved();
                Status((replace ? "Replaced with " : "Added ") + cards + (cards == 1 ? " card." : " cards.") + " Save to keep it.");
            }
            transferCancel = cancel;
            var add = Ui.Button(buttons, "Add to deck", () => Apply(false), 18, "Import: add");
            PopupSurface.Action(add, true);
            Ui.Size(add, 180);
            var replaceButton = Ui.Button(buttons, "Replace deck", () => Apply(true), 18, "Import: replace");
            PopupSurface.Action(replaceButton, false);
            Ui.Size(replaceButton, 200);
            input.ActivateInputField();
        }

        void OpenExport()
        {
            var box = TransferBox("Export", 220, out var buttons);
            var note = Ui.Text(box, "Exact editions include the set and collector number for each card.",
                20, Theme.Text, TextAlignmentOptions.MidlineLeft);
            Ui.Size(note, -1, 44, -1, 0);
            buttons.SetAsLastSibling();
            Ui.Size(buttons, -1, 52, -1, 0);
            Ui.HRow(buttons, 10, 0, TextAnchor.MiddleRight);
            var cancel = Ui.Button(buttons, "Cancel", CloseTransfer, 18);
            PopupSurface.Action(cancel, false);
            Ui.Size(cancel, 128);
            transferCancel = cancel;
            var names = Ui.Button(buttons, "Copy card names", () =>
            {
                GUIUtility.systemCopyBuffer = deck.ToText(false);
                CloseTransfer();
                Status("Copied (names only).");
            }, 18, "Export: names");
            PopupSurface.Action(names, false);
            Ui.Size(names, 250);
            var full = Ui.Button(buttons, "Copy exact editions", () =>
            {
                GUIUtility.systemCopyBuffer = deck.ToText(true);
                CloseTransfer();
                Status("Copied with printings.");
            }, 18, "Export: printings");
            PopupSurface.Action(full, true);
            Ui.Size(full, 250);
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
                if (wroteSleeve) { Status("Sleeve saved. Deck file unchanged."); return path; }
                if (!savedDeck.IsCurrent(path)) return DeckChangedExternally();
                Status("Already saved.");
                return path;
            }
            if (savedDeck != null && !savedDeck.IsCurrent(path)) return DeckChangedExternally();

            string name = nameInput.text.Trim().Length > 0 ? nameInput.text.Trim() : "New deck";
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
                Status(renameRequested ? "New file could not be verified; original kept. Reopen the deck."
                    : "Destination could not be verified. Reopen the deck.");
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
            nameInput.text = deck.Name;
            baseline = deck.ToText();
            LoadDeckPlaymat(target, true);
            if (sleeveFailed)
            {
                selectedSleeve = intendedSleeve;
                retrySleeve = true;
                unconfirmedSleeve = sleeveResult == CommanderDeckSleeve.Result.WriteUnconfirmed;
                RefreshSleeve();
            }
            if (!savedPlaymat)
            {
                playmatEdit.RetainAfterFailure(intended);
                RefreshDeckPlaymat();
                Status(sleeveFailed ? "Deck saved; retry playmat and sleeve." : "Deck saved. Playmat not saved; retry Save.");
                UpdateSaved();
                return null; // keep the editor open rather than silently discarding a failed preference write
            }
            if (sleeveFailed)
            {
                string warning = unconfirmedSleeve ? "Sleeve save uncertain; retry Save." : "Sleeve not saved; retry Save.";
                Status((keptSource ? "Copy saved; original kept. " : "Deck saved. ") + warning);
                UpdateSaved();
                return null;
            }
            Status(!keptSource ? "Saved." : !renameSupported
                ? "Copy saved; original kept on this drive."
                : "Copy saved; original could not be retired.");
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
                RefreshSleeve();
                return true;
            }
            retrySleeve = true;
            unconfirmedSleeve = result == CommanderDeckSleeve.Result.WriteUnconfirmed;
            RefreshSleeve();
            if (result == CommanderDeckSleeve.Result.Changed) DeckChangedExternally();
            else if (unconfirmedSleeve) Status("Sleeve disk save uncertain. Keeping the previous look; retry Save.");
            else Status("Sleeve not saved. Reopen the deck or retry Save.");
            return false;
        }

        string SavePlaymatOnly()
        {
            var result = CommanderDeckBackdrop.Local.SaveOnly(path, savedDeck, playmatEdit.Selected, retiredPlaymats);
            switch (result)
            {
                case CommanderDeckBackdrop.PreferenceSave.Saved:
                    LoadDeckPlaymat(path, true);
                    Status("Playmat saved. Deck file unchanged.");
                    return path;
                case CommanderDeckBackdrop.PreferenceSave.Changed:
                    return DeckChangedExternally();
                case CommanderDeckBackdrop.PreferenceSave.WriteFailed:
                    playmatEdit.RetainAfterFailure(playmatEdit.Selected);
                    RefreshDeckPlaymat();
                    Status("Playmat not saved. Press Save to retry.");
                    return null;
                default:
                    Status("Deck file unavailable. Reopen it or retry; playmat not saved.");
                    return null;
            }
        }

        string DeckChangedExternally()
        {
            Status("Deck changed outside Fabric. Reopen it; your edits were not saved.");
            return null;
        }

        bool DeckFileEdited => deck != null && (deck.ToText() != baseline ||
            nameInput.text.Trim() != (deck.Name ?? "").Trim());

        /// <summary>Cards, name or local playmat changed since opening or saving.</summary>
        bool Unsaved => deck != null && (playmatEdit.Dirty || SleeveDirty || DeckFileEdited);

        RectTransform leavePopup;

        /// <summary>Back: leave straight away, or first ask "Save changes?" when there are unsaved edits.</summary>
        void TryClose()
        {
            if (!Unsaved) { Close(); return; }
            if (leavePopup != null) UnityEngine.Object.Destroy(leavePopup.gameObject);
            leavePopup = Ui.Stretch(Ui.Panel(root, "Save Changes Popup", new Color(0, 0, 0, 0.7f)).rectTransform);
            Juice.Appear(leavePopup.gameObject);
            var box = PopupSurface.Style(Ui.Panel(leavePopup, "Box", Theme.Panel)).rectTransform;
            Ui.Anchor(box, 0.5f, 0.5f, 0.5f, 0.5f);
            box.sizeDelta = new Vector2(660, 280);
            DeckPopupFrame.Fit(box, new Vector2(660, 280));
            var title = Ui.Text(box, "Save changes?", 32, Theme.Text, TextAlignmentOptions.MidlineLeft, "Title");
            if (Theme.Display != null) title.font = Theme.Display;
            Ui.Anchor(title.rectTransform, 0, 1, 1, 1);
            title.rectTransform.offsetMin = new Vector2(30, -76);
            title.rectTransform.offsetMax = new Vector2(-30, -22);
            var changes = new List<string>(3);
            if (DeckFileEdited) changes.Add("deck list or name");
            if (playmatEdit.Dirty) changes.Add("deck playmat");
            if (SleeveDirty) changes.Add(unconfirmedSleeve ? "unconfirmed sleeve save" : "deck sleeve");
            string change = "Still open: " + string.Join(", ", changes) + ".";
            var msg = Ui.Text(box, change, 21, Theme.TextDim, TextAlignmentOptions.TopLeft, "Message");
            Ui.Anchor(msg.rectTransform, 0, 1, 1, 1);
            msg.rectTransform.offsetMin = new Vector2(30, -184);
            msg.rectTransform.offsetMax = new Vector2(-30, -92);
            var row = Ui.Rect(box, "Buttons");
            Ui.Anchor(row, 0, 0, 1, 0);
            row.offsetMin = new Vector2(30, 24);
            row.offsetMax = new Vector2(-30, 82);
            Ui.HRow(row, 10, 0, TextAnchor.MiddleRight);
            void Dismiss()
            {
                if (leavePopup != null)
                {
                    leavePopup.gameObject.SetActive(false);
                    UnityEngine.Object.Destroy(leavePopup.gameObject);
                }
                leavePopup = null;
                if (PersonalPageOpen) RestorePersonalScopeFocus();
            }
            var discard = Ui.Button(row, "Don't save", () => { Dismiss(); Close(); }, 17);
            PopupSurface.Action(discard, false);
            Ui.Size(discard, 140, 52);
            var cancel = Ui.Button(row, "Cancel", Dismiss, 17);
            PopupSurface.Action(cancel, false);
            Ui.Size(cancel, 120, 52);
            leaveCancel = cancel;
            var save = Ui.Button(row, "Save", () =>
            {
                Dismiss();
                if (Save() != null) Close(); // a failed save stays in the editor (the status line says why)
            }, 18);
            PopupSurface.Action(save, true);
            Ui.Size(save, 130, 52);
        }

        void Close()
        {
            Hide();
            onClose();
        }

        /// <summary>Unsaved edits, or a saved deck Forge hasn't judged in this exact form.</summary>
        bool Changed => deck == null || path == null || deck.ToText() != baseline || nameInput.text.Trim() != deck.Name;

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
