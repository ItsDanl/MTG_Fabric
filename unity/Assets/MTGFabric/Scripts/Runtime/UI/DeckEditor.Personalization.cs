using System;
using System.Collections.Generic;
using System.Linq;
using MTGFabric.Cards;
using MTGFabric.Game;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using DeckMat = MTGFabric.Game.CommanderDeckBackdrop.Mat;

namespace MTGFabric.UI
{
    /// <summary>
    /// The deck's looks: its sleeve and the mat it is played on, shown as they lie on the table. A click only shows a
    /// look; the main button uses it, for this deck or for every deck.
    /// </summary>
    public sealed partial class DeckEditor
    {
        Button personalEntry, editorBack;
        RectTransform personalPage, looksPile;
        RawImage looksMat, looksCard;
        Image looksBadge;
        Button looksBack, looksUse, looksThisDeck, looksEveryDeck;
        readonly List<(string kind, string id, GameObject frame)> lookTiles = new List<(string, string, GameObject)>();
        string sleeveLook, matLook, badgeLook;    // shown on the page
        string sleeveBefore, matBefore, badgeBefore; // in use when it opened
        bool looksForAll;
        int personalInputFrame;
        bool directionHeld;
        internal bool PersonalPageOpen => IsVisible(personalPage);
        internal bool EditorModalOpen => IsVisible(leavePopup) || IsVisible(transferPopup);
        static bool IsVisible(Component surface) => surface != null && surface.gameObject.activeInHierarchy;
        bool PersonalInputBlocked() => EditorModalOpen || IsVisible(busy) || EscapeMenu.HasKeyboard ||
            PrintingPicker.IsOpen || CardDetails.IsOpen;

        /// <summary>Only a deck that is a file of yours can have looks of its own.</summary>
        bool OwnLooks => sleeveEditable && playmatEdit.Editable;

        void TogglePersonalPage()
        {
            if (deck == null || PersonalInputBlocked()) return;
            if (PersonalPageOpen) { ClosePersonalPage(true); return; }
            if (personalPage != null) UnityEngine.Object.Destroy(personalPage.gameObject);
            string profileMat = Preferences.BackdropProfile.Selected;
            sleeveLook = sleeveBefore = selectedSleeve ?? Preferences.SleeveProfile.Selected;
            matLook = matBefore = CommanderBackdropChoice.Effective(
                playmatEdit.Selected == DeckMat.Astral ? CommanderBackdropChoice.Astral : playmatEdit.Selected == DeckMat.Stone ? CommanderBackdropChoice.Stone : profileMat,
                CommanderTableSurface.Stone != null, CommanderTableSurface.Astral != null);
            badgeLook = badgeBefore = Preferences.HeroIconProfile.Selected;
            BuildPersonalPage();
            looksForAll = !OwnLooks;
            PaintLooks();
        }

        void ClosePersonalPage(bool restore)
        {
            if (!PersonalPageOpen) return;
            personalPage.gameObject.SetActive(false);
            personalInputFrame = Time.frameCount;
            if (restore && EventSystem.current != null) EventSystem.current.SetSelectedGameObject(personalEntry.gameObject);
        }

        void BuildPersonalPage()
        {
            lookTiles.Clear();
            personalPage = Ui.Stretch(Ui.Panel(root, "Deck looks", DeckParts.Well).rectTransform);
            personalPage.SetAsLastSibling();
            float h = laidHeight, w = Wide ? 560 : 480, m = Flat.ScreenEdge, inner = w - m - 32;

            // What you chose, lying on the table.
            looksMat = CoverArt.Create(personalPage, "Mat preview", 0.5f);
            Ui.Stretch(looksMat.rectTransform, w, 0, 0, 0);
            float room = laidWidth - w, card = Mathf.Min(420, (room - 220) / 2), height = DeckParts.CardHeight(card);
            float left = w + (room - 2 * card - 72) / 2, top = (h - height) / 2;
            looksCard = DeckParts.CardFace(personalPage, "Commander", card);
            Flat.At(Shade(left, top, card, height), left - 10, top + 6, card + 26, height + 22);
            var leader = deck.Commanders.FirstOrDefault() ?? deck.Main.FirstOrDefault();
            var place = Flat.At(looksCard.transform.parent, left, top, card, height);
            place.SetAsLastSibling();
            if (leader != null)
            {
                var view = looksCard;
                CardImages.Instance.Get(leader.Name, PreferredPrintings.Resolve(leader.Name, leader.Printing), tex =>
                {
                    if (view == null) return;
                    view.texture = tex;
                    view.enabled = true;
                });
            }
            float pile = left + card + 72;
            Flat.At(Shade(pile, top, card, height), pile - 10, top + 6, card + 30, height + 34);
            looksPile = Flat.At(Ui.Rect(personalPage, "Library preview"), pile, top, card, height);
            const int Layers = 9;
            for (int i = Layers - 1; i >= 0; i--)
            {
                var sleeve = Ui.Rect(looksPile, i == 0 ? "Top" : "Under").gameObject.AddComponent<RoundPicture>();
                sleeve.raycastTarget = false;
                Flat.At(sleeve, i * 0.7f, i * 2f, card, height);
                float lit = i == 0 ? 1 : i % 2 == 0 ? 0.42f : 0.3f; // the edges of the cards below
                sleeve.color = new Color(lit, lit, lit);
            }

            var side = Flat.Textured(Ui.Panel(personalPage, "Looks column", Flat.PanelColor), Flat.PanelColor).rectTransform;
            Flat.At(side, 0, 0, w, h);
            Flat.At(Flat.Title(side, "Deck look", 40), m, 40, inner, 56);
            float y = 118;
            void Row(string words, string kind, float tileHeight, params (string id, string name, Texture art)[] options)
            {
                Flat.At(DeckParts.Words(side, words, 24, Flat.Ivory, bold: true, name: words), m, y, inner, 32);
                y += 44;
                float gap = 16, width = (inner - gap * (options.Length - 1)) / options.Length;
                for (int i = 0; i < options.Length; i++)
                {
                    var (id, name, art) = options[i];
                    var tile = Ui.Panel(side, kind + " " + name, new Color(0, 0, 0, 0.001f));
                    float size = tileHeight > 0 ? tileHeight : width * CommanderSleeveArt.Height / CommanderSleeveArt.Width;
                    Flat.At(tile, m + i * (width + gap), y, width, size + 36);
                    var box = Flat.At(Ui.Rect(tile.transform, "Sample"), 0, 0, width, size);
                    if (kind == "Badge")
                    {
                        Ui.Stretch(Ui.Panel(box, "Plate", Flat.Raised, false).rectTransform);
                        if (id == CommanderHeroIconChoice.Plain)
                        {
                            // Nothing worn: an empty setting with a stroke through it.
                            var ring = Ui.Panel(box, "Empty setting", Flat.Dim, false);
                            ring.sprite = Theme.Circle;
                            var hole = Ui.Panel(ring.transform, "Hole", Flat.Raised, false);
                            hole.sprite = Theme.Circle;
                            Ui.Stretch(hole.rectTransform, 4, 4, 4, 4);
                            var stroke = Ui.Panel(ring.transform, "Stroke", Flat.Dim, false).rectTransform;
                            foreach (var rt in new[] { ring.rectTransform, stroke })
                                rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
                            ring.rectTransform.sizeDelta = new Vector2(48, 48);
                            stroke.sizeDelta = new Vector2(46, 4);
                            stroke.localRotation = Quaternion.Euler(0, 0, 45);
                        }
                        if (id == CommanderHeroIconChoice.Owl && CommanderHeroIcon.Pin(box) is Image pin)
                        {
                            pin.rectTransform.anchorMin = pin.rectTransform.anchorMax = pin.rectTransform.pivot = new Vector2(0.5f, 0.5f);
                            pin.rectTransform.anchoredPosition = Vector2.zero;
                            pin.rectTransform.sizeDelta = new Vector2(size - 16, size - 16);
                        }
                    }
                    else if (id == CommanderBackdropChoice.Astral && art != null)
                    {
                        // Whole, its moons would be specks: the sample shows the piece with them.
                        var sky = Ui.Stretch(Ui.Rect(box, "Art")).gameObject.AddComponent<RawImage>();
                        sky.texture = art;
                        sky.raycastTarget = false;
                        float tall = .42f, across = tall * width / size * art.height / art.width;
                        sky.uvRect = new Rect(.5f - across / 2, 1 - tall, across, tall);
                    }
                    else
                    {
                        var view = CoverArt.Create(box, "Art", 0.5f);
                        view.texture = art;
                        view.enabled = art != null;
                    }
                    var frame = DeckParts.ChosenOnStone(box).gameObject;
                    var label = DeckParts.Words(tile.transform, name, 20, Flat.Dim, TextAlignmentOptions.Center, name: "Label");
                    Flat.AcrossBottom(label, 0, 30, -8, -8);
                    lookTiles.Add((kind, id, frame));
                    var b = Ui.Clickable(tile.gameObject, () => PickLook(kind, id));
                    b.transition = Selectable.Transition.None;
                    b.interactable = kind != "Mat" || art != null;
                    Juice.HoverGrow(box.gameObject, 1.02f);
                }
                y += (tileHeight > 0 ? tileHeight : width * CommanderSleeveArt.Height / CommanderSleeveArt.Width) + 36 + 28;
            }
            var sleeves = Sleeves.Select(id => (id, CommanderSleeveChoice.Label(id), (Texture)CommanderSleeveArt.For(id)?.texture)).ToArray();
            Row("Sleeve", "Sleeve", 0, sleeves);
            Row("Mat", "Mat", 120, (CommanderBackdropChoice.Stone, "Stone", CommanderTableSurface.Stone?.texture),
                (CommanderBackdropChoice.Astral, "Astral", CommanderTableSurface.Astral?.texture));
            Row("Badge on your seat", "Badge", 84, (CommanderHeroIconChoice.Plain, "None", null), (CommanderHeroIconChoice.Owl, "Owl", null));

            var well = Flat.At(Ui.Panel(side, "Where to use it", DeckParts.Well, false), m, h - 200, inner, 64);
            looksThisDeck = Flat.At(Flat.Quiet(well, "This deck", () => LooksFor(false), "This deck"), 6, 6, inner / 2 - 6, 52).GetComponent<Button>();
            looksEveryDeck = Flat.At(Flat.Quiet(well, "Every deck", () => LooksFor(true), "Every deck"), inner / 2, 6, inner / 2 - 6, 52).GetComponent<Button>();
            Small(looksThisDeck);
            Small(looksEveryDeck);
            looksThisDeck.interactable = OwnLooks;
            if (!OwnLooks) Tooltip.Attach(looksThisDeck.GetComponent<Image>(), "Save the deck first");
            looksBack = Small(Flat.Quiet(side, "Back", () => ClosePersonalPage(true), "Looks back"));
            Flat.At(looksBack, m, h - Flat.ScreenEdge - 72, 118, 72);
            looksUse = Flat.Main(side, "Use these", UseLooks, "Use looks");
            Flat.At(looksUse, m + 134, h - Flat.ScreenEdge - 72, inner - 134, 72);
        }

        /// <summary>A soft dark patch under a card lying on the mat.</summary>
        Image Shade(float x, float y, float width, float height)
        {
            var shade = Ui.Panel(personalPage, "Shadow", new Color(0, 0, 0, 0.55f), false);
            shade.sprite = Theme.Soft;
            shade.type = Image.Type.Sliced;
            return shade;
        }

        void PickLook(string kind, string id)
        {
            if (kind == "Sleeve") sleeveLook = id;
            else if (kind == "Mat") matLook = id;
            else badgeLook = id;
            PaintLooks();
        }

        void LooksFor(bool everyDeck)
        {
            looksForAll = everyDeck || !OwnLooks;
            PaintLooks();
        }

        void PaintLooks()
        {
            foreach (var (kind, id, frame) in lookTiles)
                frame.SetActive(id == (kind == "Sleeve" ? sleeveLook : kind == "Mat" ? matLook : badgeLook));
            var back = CommanderSleeveArt.For(sleeveLook)?.texture;
            foreach (var layer in looksPile.GetComponentsInChildren<RoundPicture>()) layer.texture = back;
            looksMat.texture = CommanderTableSurface.Backdrop(matLook)?.texture;
            looksMat.enabled = looksMat.texture != null;
            Craft.Chosen(looksThisDeck, !looksForAll);
            Craft.Chosen(looksEveryDeck, looksForAll);
            bool changed = sleeveLook != sleeveBefore || matLook != matBefore || badgeLook != badgeBefore;
            // "Every deck" also takes back what only this deck had.
            bool spread = looksForAll && (selectedSleeve != null || playmatEdit.Selected.HasValue);
            Flat.SetUsable(looksUse, changed || spread);
        }

        void UseLooks()
        {
            if (!PersonalPageOpen || PersonalInputBlocked()) return;
            bool kept = true;
            if (looksForAll)
            {
                kept &= Preferences.SleeveProfile.TryEquip(sleeveLook);
                if (matLook != null) Preferences.BackdropProfile.Equip(matLook);
                if (kept && sleeveEditable) selectedSleeve = null;
                playmatEdit.Select(null);
            }
            else
            {
                if (sleeveLook != sleeveBefore) selectedSleeve = sleeveLook;
                if (matLook != matBefore) playmatEdit.Select(matLook == CommanderBackdropChoice.Astral ? DeckMat.Astral : DeckMat.Stone);
            }
            if (badgeLook != badgeBefore) kept &= Preferences.HeroIconProfile.TryEquip(badgeLook, true);
            ClosePersonalPage(true);
            if (!kept) Status(Wrong("The new look could not be saved. Try again."));
            else if (!DeckFileEdited && (SleeveDirty || playmatEdit.Dirty)) Save();
            else Status(SleeveDirty || playmatEdit.Dirty ? "Save the deck to keep its new look" : "Done");
            UpdateSaved();
        }

        // The app disables uGUI navigation globally. Route only focused editor actions here;
        // never intercept text fields, input behind another overlay, or unrelated menu controls.
        bool ReadPersonalNavigation(out bool backwards, out bool submit)
        {
            bool tab = Input.GetKeyDown(KeyCode.Tab);
            float x = Input.GetAxisRaw("Horizontal"), y = Input.GetAxisRaw("Vertical");
            bool axis = Mathf.Max(Mathf.Abs(x), Mathf.Abs(y)) > .65f;
            bool moving = tab || (axis && !directionHeld);
            directionHeld = axis;
            backwards = tab ? Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift)
                : Mathf.Abs(x) >= Mathf.Abs(y) ? x < 0 : y > 0;
            submit = !moving && Input.GetButtonDown("Submit");
            return moving;
        }

        bool CanRoutePersonalNavigation() => Application.isFocused && !PersonalInputBlocked() &&
            !Ui.Typing() && string.IsNullOrEmpty(Input.compositionString) &&
            EventSystem.current != null && !EventSystem.current.sendNavigationEvents;

        bool TickPersonalEntry()
        {
            if (deck == null || !CanRoutePersonalNavigation()) return false;
            bool move = ReadPersonalNavigation(out _, out bool submit);
            if (Time.frameCount == personalInputFrame) return move || submit;
            var current = EventSystem.current.currentSelectedGameObject;
            if (move && personalEntry.IsInteractable() && current != personalEntry.gameObject)
            {
                personalEntry.Select();
                return true;
            }
            if (!move && submit && current == personalEntry.gameObject && personalEntry.IsInteractable())
            {
                TogglePersonalPage();
                return true;
            }
            return false;
        }

        void TickPersonalPage()
        {
            if (!CanRoutePersonalNavigation()) return;
            if (Input.GetButtonDown("Cancel")) { ClosePersonalPage(true); return; }
            bool move = ReadPersonalNavigation(out bool reverse, out bool submit);
            if (Time.frameCount == personalInputFrame || (!move && !submit)) return;
            var es = EventSystem.current;
            var current = es.currentSelectedGameObject;
            var valid = personalPage.GetComponentsInChildren<Button>(false).Where(b => b.isActiveAndEnabled && b.IsInteractable()).ToList();
            int index = valid.IndexOf(current != null ? current.GetComponent<Button>() : null);
            if (index < 0) { looksBack.Select(); return; } // restoring focus never submits a choice
            if (!move) { ExecuteEvents.Execute(current, new BaseEventData(es), ExecuteEvents.submitHandler); return; }
            valid[(index + (reverse ? -1 : 1) + valid.Count) % valid.Count].Select();
        }
    }
}
