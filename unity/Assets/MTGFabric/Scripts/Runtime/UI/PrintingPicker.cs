using System;
using System.Collections.Generic;
using System.Linq;
using MTGFabric.Cards;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace MTGFabric.UI
{
    /// <summary>
    /// Choose a card's art (P while hovering it, or "Change art" in the deck editor). On the right one tile per
    /// picture; on the left the art you have now beside the one you are looking at, and that picture's printings.
    /// A click only selects; "Use this art" applies it: to every deck or, when opened from a deck, to that deck alone.
    /// </summary>
    public sealed class PrintingPicker : MonoBehaviour
    {
        const float Left = 64, LeftWidth = 820, WallX = 940, Gap = 46, Label = 84, Edge = 44;
        const float ReaderWidth = 400, ReaderY = 112, SmallWidth = 104, SmallStep = 122;

        sealed class Tile
        {
            public CardPicture picture;
            public RectTransform box, frame, art;
            public TextMeshProUGUI artist;
            public readonly List<RawImage> behind = new List<RawImage>();
        }

        static PrintingPicker open;
        readonly PopupNavigation nav = new PopupNavigation();
        readonly List<Tile> tiles = new List<Tile>();
        string card, inUse;
        Action<string> forDeck;
        bool everyDeck;
        List<CardPicture> pictures = new List<CardPicture>();
        CardInfo chosen;
        RectTransform root, wall, versions, waiting, pick;
        ScrollRect wallScroll;
        Button back, use, thisDeck, allDecks;
        RawImage newFace;
        TextMeshProUGUI nowArtist, nowSet, newArtist, newSet;
        float laidOut, tileWidth, rowHeight;
        int columns;

        public static bool IsOpen => open != null;

        public static void Close()
        {
            if (open == null) return;
            var closing = open;
            open = null;
            EscapeMenu.MarkClosed(); // a keyboard selection must not also confirm a match action underneath
            closing.gameObject.SetActive(false);
            Destroy(closing.gameObject);
        }

        /// <param name="printing">The printing the card shows without a preference of yours ("set#number"), if known.</param>
        /// <param name="forDeck">Opened from a deck: puts the chosen printing in that deck.</param>
        public static void Show(Transform canvas, string cardName, string printing = null, Action<string> forDeck = null)
        {
            if (string.IsNullOrEmpty(cardName)) return;
            Close();
            var root = Ui.Stretch(Ui.Rect(canvas, "Printing Picker"));
            var c = root.gameObject.AddComponent<Canvas>();
            c.overrideSorting = true;
            c.sortingOrder = 250; // above the table, its decisions and hover preview (tooltips are 200)
            root.gameObject.AddComponent<GraphicRaycaster>();
            open = root.gameObject.AddComponent<PrintingPicker>();
            open.root = root;
            open.card = CardData.Front(cardName);
            open.inUse = PreferredPrintings.Resolve(cardName, printing);
            open.forDeck = forDeck;
            open.Build();
            Sfx.Play("open");
            open.Load();
        }

        void Build()
        {
            Ui.Stretch(Flat.Textured(Ui.Panel(root, "Choose art", Flat.PanelColor), Flat.PanelColor).rectTransform);
            bool ownArt = PreferredPrintings.Get(card) != null;
            var title = Flat.Title(root, card, 46, TextAlignmentOptions.Left, "Card name");
            title.enableAutoSizing = true;
            title.fontSizeMin = 26;
            title.fontSizeMax = 46;
            Flat.At(title, Left, 32, ownArt ? LeftWidth - 200 : LeftWidth, 60);
            if (ownArt)
                Flat.At(Flat.Quiet(root, "Original art", () =>
                {
                    Sfx.Play("confirm");
                    PreferredPrintings.Set(card, null);
                    Close();
                }, "Original art"), Left + LeftWidth - 184, 38, 184, 48);

            var now = Reader(Left, "Current", Flat.Dim, out nowArtist, out nowSet);
            Standin.Load(now, Standin.Kind.Card, card, inUse, exact: true);
            newFace = Reader(Left + LeftWidth - ReaderWidth, "New", Flat.Ivory, out newArtist, out newSet);
            newFace.transform.parent.GetComponent<RoundPicture>().color = DeckParts.Well;
            // Until you pick one: a dark niche that says what to do.
            pick = Ui.Stretch(Ui.Rect(newFace.transform.parent, "Nothing picked"));
            Ui.Stretch(Flat.Title(pick, "Pick a picture", 30, TextAlignmentOptions.Center).rectTransform, 0, 40, 0, 0);
            Flat.Rule(pick, DeckParts.CardHeight(ReaderWidth) / 2 + 34, 260);

            var line = Ui.Rect(root, "Separator place");
            Flat.At(line, Left, 0, LeftWidth, 10);
            Flat.Rule(line, 776, 560);

            versions = Ui.Rect(root, "Printings of this picture");
            Flat.At(versions, Left - 6, 804, LeftWidth + 12, 164);

            float backX = Left;
            if (forDeck != null)
            {
                var well = Flat.At(Ui.Panel(root, "Where to use it", DeckParts.Well, false), Left, 988, 280, 64);
                thisDeck = Flat.At(Flat.Quiet(well, "This deck", () => Scope(false), "This deck"), 6, 6, 134, 52).GetComponent<Button>();
                allDecks = Flat.At(Flat.Quiet(well, "Every deck", () => Scope(true), "Every deck"), 140, 6, 134, 52).GetComponent<Button>();
                foreach (var b in new[] { thisDeck, allDecks }) b.GetComponentInChildren<TextMeshProUGUI>().fontSize = 22;
                Scope(false);
                backX += 296;
            }
            back = Flat.Quiet(root, "Back", Close, "Close art picker");
            Flat.At(back, backX, 988, 114, 64);
            use = Flat.Main(root, "Use this art", Use, "Use this art");
            Flat.At(use, backX + 130, 988, Left + LeftWidth - backX - 130, 64);
            Flat.SetUsable(use, false);

            var stone = Ui.Stretch(DeckParts.Wall(root, "Wall"), WallX - 40, 0, 0, 0);
            DeckParts.Shade(stone, false);
            wall = DeckParts.PlainScroll(root, "Pictures", out wallScroll);
            Ui.Stretch(wallScroll.viewport, WallX - 24, 0, 12, 0);
        }

        RawImage Reader(float x, string label, Color color, out TextMeshProUGUI artist, out TextMeshProUGUI set)
        {
            var face = DeckParts.CardFace(root, label + " card", ReaderWidth);
            Flat.At(face.transform.parent, x, ReaderY, ReaderWidth, DeckParts.CardHeight(ReaderWidth));
            var head = Flat.Title(root, label, 28, TextAlignmentOptions.TopLeft, label);
            head.color = color;
            Flat.At(head, x, 686, 124, 40);
            artist = DeckParts.Words(root, "", 24, Flat.Ivory, bold: true, name: label + " artist");
            Flat.At(artist, x + 132, 684, ReaderWidth - 132, 32);
            set = DeckParts.Words(root, "", 20, Flat.Dim, name: label + " printing");
            Flat.At(set, x + 132, 716, ReaderWidth - 132, 28);
            return face;
        }

        void Load()
        {
            if (waiting != null) Destroy(waiting.gameObject);
            waiting = Ui.Stretch(Ui.Rect(root, "Waiting"), WallX, 0, 0, 0);
            var spinner = Ui.Spinner(waiting, 56);
            Ui.Anchor(spinner, 0.5f, 0.5f, 0.5f, 0.5f);
            spinner.sizeDelta = new Vector2(56, 56);
            // A card no deck or preference names a printing for shows Scryfall's own choice: find out which that is.
            if (inUse == null) CardData.Instance.DefaultPrinting(card, p => { inUse = p; LoadPrintings(); });
            else LoadPrintings();
        }

        void LoadPrintings()
        {
            if (this == null || open != this) return;
            CardData.Instance.Printings(card, found =>
            {
                if (this == null || open != this) return;
                Destroy(waiting.gameObject);
                if (found.Count == 0) { Nothing(); return; }
                pictures = CardPictures.Group(found, inUse);
                var mine = pictures[0].Find(inUse);
                if (mine != null) Describe(mine, nowArtist, nowSet);
                chosen = mine;
                if (mine != null) ShowVersions(pictures[0]);
                LayWall();
                if (pictures.Count == 1) pick.GetComponentInChildren<TextMeshProUGUI>().text = found.Count == 1 ? "No other art" : "Pick a printing";
            });
        }

        void Nothing()
        {
            waiting = Ui.Stretch(Ui.Rect(root, "Waiting"), WallX, 0, 0, 0);
            var none = Flat.Title(waiting, "No other art found", 32, TextAlignmentOptions.Center);
            none.color = DeckParts.Ink;
            Ui.Anchor(none.rectTransform, 0, 0.5f, 1, 0.5f);
            none.rectTransform.sizeDelta = new Vector2(0, 48);
            var again = Flat.Quiet(waiting, "Try again", Load, "Try again");
            var rt = Ui.Anchor((RectTransform)again.transform, 0.5f, 0.5f, 0.5f, 0.5f);
            rt.sizeDelta = new Vector2(180, 56);
            rt.anchoredPosition = new Vector2(0, -72);
        }

        static void Describe(CardInfo p, TextMeshProUGUI artist, TextMeshProUGUI set)
        {
            artist.text = p.artist ?? "";
            int year = CardPictures.Year(p);
            set.text = (p.set_name ?? p.set.ToUpperInvariant()) + (year > 0 ? ", " + year : "");
        }

        // ---- the wall of pictures ----

        void LayWall()
        {
            float width = wallScroll.viewport.rect.width - 24 - 32;
            laidOut = wallScroll.viewport.rect.width;
            float artHeight = 0, tall = wallScroll.viewport.rect.height - Edge;
            // Few pictures are shown larger: the fewest columns that fit without scrolling.
            int most = width > 1300 ? 4 : 3;
            for (columns = pictures.Count == 1 ? 1 : 2; ; columns++)
            {
                tileWidth = (width - Gap * (columns - 1)) / columns;
                artHeight = tileWidth / 1.37f;
                rowHeight = artHeight + Label;
                if (columns == most || (pictures.Count + columns - 1) / columns * rowHeight <= tall) break;
            }
            foreach (var t in tiles) Destroy(t.box.gameObject);
            tiles.Clear();
            for (int i = 0; i < pictures.Count; i++)
            {
                var picture = pictures[i];
                var box = Ui.Rect(wall, "Picture by " + picture.Artist);
                Flat.At(box, 24 + i % columns * (tileWidth + Gap), Edge + i / columns * rowHeight, tileWidth, artHeight);
                var tile = new Tile { picture = picture, box = box };
                // More printings of the same picture lie behind it, like a small pile.
                for (int k = Mathf.Min(2, picture.Printings.Count - 1); k > 0; k--)
                {
                    // The upper edge of the same picture, darker the deeper it lies.
                    var strip = FadeIn.Add(Ui.Rect(box, "Behind"));
                    strip.color = k == 2 ? new Color(0.26f, 0.26f, 0.26f) : new Color(0.45f, 0.45f, 0.45f);
                    strip.uvRect = new Rect(0, 0.96f, 1, 0.04f);
                    tile.behind.Add(strip);
                    var under = strip.rectTransform;
                    Ui.Anchor(under, 0, 1, 1, 1);
                    under.offsetMin = new Vector2(8 * k, 0);
                    under.offsetMax = new Vector2(-8 * k, 7 * k);
                    // The dark gap under each sheet keeps them apart, whatever the art's colour.
                    Flat.AcrossBottom(Ui.Panel(box, "Gap", Theme.Hex("#0B100E"), false), 0, 2, 8 * k - 8, 8 * k - 8).anchoredPosition += new Vector2(0, artHeight + 7 * k - 7);
                }
                var pit = Ui.Stretch(DeckParts.Pit(box, "Niche").rectTransform, -DeckParts.PitRim, -DeckParts.PitRim, -DeckParts.PitRim, -DeckParts.PitRim);
                pit.SetAsFirstSibling();
                var face = Ui.Panel(box, "Face", Flat.Field);
                Ui.Stretch(face.rectTransform);
                tile.frame = DeckParts.ChosenOnStone(box);
                tile.artist = DeckParts.Words(box, picture.Artist ?? "", 21, DeckParts.Ink, name: "Artist");
                Flat.At(tile.artist, 0, artHeight + 20, tileWidth - (picture.Printings.Count > 1 ? 138 : 0), 28);
                if (picture.Printings.Count > 1)
                    Flat.At(DeckParts.Words(box, picture.Printings.Count + " printings", 21, DeckParts.Ink, TextAlignmentOptions.TopRight, name: "Printings"),
                        tileWidth - 130, artHeight + 20, 130, 28);
                if (picture.Find(inUse) != null)
                {
                    var mark = Flat.At(Ui.Panel(box, "In use", DeckParts.Well, false), 0, 0, 98, 38);
                    Ui.Stretch(DeckParts.Words(mark, "Current", 22, Flat.Ivory, TextAlignmentOptions.Center, true, "Words").rectTransform);
                }
                Ui.Clickable(face.gameObject, () => Choose(picture, picture.Find(inUse) ?? picture.Best));
                Hover.Attach(face.gameObject, () => tile.artist.fontStyle = FontStyles.Bold, () => PaintTile(tile));
                PaintTile(tile);
                tiles.Add(tile);
            }
            int rows = (pictures.Count + columns - 1) / columns;
            wall.sizeDelta = new Vector2(0, Edge + rows * rowHeight + 8);
        }

        void PaintTile(Tile tile)
        {
            bool on = chosen != null && tile.picture.Printings.Contains(chosen);
            tile.frame.gameObject.SetActive(on && !CardPictures.Same(chosen, inUse)); // the frame is for a new choice
            tile.artist.fontStyle = on || tile.picture.Find(inUse) != null ? FontStyles.Bold : FontStyles.Normal;
        }

        /// <summary>Only the pictures on (or next to) the screen are loaded and kept: a basic land has hundreds.</summary>
        void ShowNearby()
        {
            if (tiles.Count == 0) return;
            float top = wall.anchoredPosition.y, height = wallScroll.viewport.rect.height;
            foreach (var tile in tiles)
            {
                float y = -tile.box.anchoredPosition.y;
                bool near = y + rowHeight > top - rowHeight && y < top + height + rowHeight;
                if (near == (tile.art != null)) continue;
                if (!near) { Destroy(tile.art.gameObject); tile.art = null; continue; }
                var holder = tile.art = Ui.Stretch(Ui.Rect(tile.box.Find("Face"), "Art"));
                var picture = FadeIn.Add(Ui.Rect(holder, "Picture"));
                picture.gameObject.AddComponent<CoverArt>().Focus = 0.5f;
                Show(tile.picture.Best, picture, Standin.Kind.Art, PrintingThumbnail.Size.Art, () =>
                {
                    foreach (var strip in tile.behind)
                    {
                        if (strip == null || picture == null) continue;
                        strip.texture = picture.texture;
                        strip.enabled = true;
                    }
                });
            }
        }

        /// <summary>Loads one printing's picture, with a stand-in that says whether it is still on its way.</summary>
        static void Show(CardInfo printing, RawImage view, Standin.Kind kind, PrintingThumbnail.Size size, Action loaded = null)
        {
            var standin = Standin.Behind(view, kind);
            CardImages.Instance.BindPrintingThumbnail(printing, view, () =>
            {
                if (view != null && view.texture != null) loaded?.Invoke();
                else if (standin != null) standin.Missing();
            }, size);
        }

        // ---- choosing ----

        void Choose(CardPicture picture, CardInfo printing)
        {
            Sfx.Play("click");
            chosen = printing;
            foreach (var tile in tiles) PaintTile(tile);
            Describe(printing, newArtist, newSet);
            // A fresh view each time, so an earlier slower download can never land on this card.
            var holder = newFace.transform.parent;
            Destroy(newFace.gameObject);
            pick.gameObject.SetActive(false);
            newFace = DeckParts.Picture(holder);
            Show(printing, newFace, Standin.Kind.Card, PrintingThumbnail.Size.Card);
            ShowVersions(picture);
            PaintUse();
        }

        void ShowVersions(CardPicture picture)
        {
            Ui.Clear(versions);
            if (picture.Printings.Count < 2) return;
            var view = Ui.Panel(versions, "View", new Color(0, 0, 0, 0.001f));
            Ui.Stretch(view.rectTransform);
            var cut = view.gameObject.AddComponent<RectMask2D>();
            var row = Ui.Rect(view.transform, "Row");
            Flat.At(row, 0, 0, picture.Printings.Count * SmallStep, 164);
            var scroll = view.gameObject.AddComponent<ScrollRect>();
            scroll.content = row;
            scroll.viewport = view.rectTransform;
            scroll.vertical = false;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.scrollSensitivity = Ui.ScrollSpeed;
            if (picture.Printings.Count * SmallStep > versions.rect.width)
            {
                // The row goes on past the edge: what the edge cuts through fades out, at the left only once it was scrolled.
                const int fade = 64;
                row.sizeDelta += new Vector2(fade, 0); // so the last one can be scrolled clear of it
                cut.softness = new Vector2Int(fade, 0);
                void Edges() => cut.padding = new Vector4(row.anchoredPosition.x < -1 ? 0 : -fade, 0, 0, 0);
                scroll.onValueChanged.AddListener(_ => Edges());
                Edges();
            }
            for (int i = 0; i < picture.Printings.Count; i++)
            {
                var p = picture.Printings[i];
                var face = DeckParts.CardFace(row, p.set_name ?? p.set, SmallWidth);
                var box = Flat.At(face.transform.parent, 6 + i * SmallStep, 8, SmallWidth, DeckParts.CardHeight(SmallWidth));
                Show(p, face, Standin.Kind.Card, PrintingThumbnail.Size.Small);
                if (p == chosen)
                {
                    var on = Flat.At(Ui.Panel(row, "On", Flat.Ivory, false), 6 + i * SmallStep, 157, SmallWidth, 4);
                    on.SetAsLastSibling();
                }
                Ui.Clickable(box.gameObject, () => Choose(picture, p));
            }
        }

        void Scope(bool every)
        {
            everyDeck = every;
            Craft.Chosen(thisDeck, !every);
            Craft.Chosen(allDecks, every);
            if (use != null) PaintUse();
        }

        /// <summary>Something to do: another art, or the art in use for every deck instead of this one.</summary>
        void PaintUse()
        {
            string printing = chosen == null ? null : CardImages.Printing(chosen.set, chosen.collector_number);
            bool already = CardPictures.Same(chosen, inUse) && (forDeck == null || !everyDeck ||
                string.Equals(PreferredPrintings.Get(card), printing, StringComparison.OrdinalIgnoreCase));
            Flat.SetUsable(use, chosen != null && !already);
        }

        void Use()
        {
            if (chosen == null) return;
            string printing = CardImages.Printing(chosen.set.ToUpperInvariant(), chosen.collector_number);
            Sfx.Play("confirm");
            forDeck?.Invoke(printing);
            if (forDeck == null || everyDeck) PreferredPrintings.Set(card, printing);
            else PreferredPrintings.KeepInDeck(card, printing);
            Close();
        }

        // Called after the app handles match hotkeys. Opening/closing with Submit cannot pass in the same frame.
        void LateUpdate()
        {
            if (open != this) return;
            if (pictures.Count > 0 && !Mathf.Approximately(laidOut, wallScroll.viewport.rect.width)) LayWall();
            ShowNearby();
            if (EscapeMenu.HasKeyboard) { nav.Tick(null); return; }
            if (Input.GetKeyDown(KeyCode.Escape)) { Close(); return; }
            nav.Tick(root, back);
        }

        void OnDestroy()
        {
            if (open == this) open = null;
        }
    }
}
