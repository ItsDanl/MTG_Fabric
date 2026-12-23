using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using MTGFabric.Cards;
using MTGFabric.Game;
using MTGFabric.Protocol;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace MTGFabric.UI
{
    /// <summary>
    /// Personalize: how friends see you. On the left what you can change, in the middle the choices, on the right your
    /// banner as it will look. Nothing changes until Save. Everything is free and any card's art can be used.
    /// </summary>
    public sealed class PersonalizeScreen
    {
        enum Part { Picture, Border, Banner, Title }
        const float Margin = 64, Head = 132, Foot = Flat.ScreenEdge, WallLeft = 330;
        const int MaxFound = 40;

        // Shown before you search: commanders people know, and places that look good wide.
        static readonly string[] Faces =
        {
            "Atraxa, Praetors' Voice", "Krenko, Mob Boss", "Kaalia of the Vast", "Meren of Clan Nel Toth", "The Ur-Dragon",
            "Edgar Markov", "Talrand, Sky Summoner", "Avacyn, Angel of Hope", "Omnath, Locus of Creation", "Nekusar, the Mindrazer",
            "Selvala, Heart of the Wilds", "Muldrotha, the Gravetide", "Niv-Mizzet, Parun", "Yuriko, the Tiger's Shadow",
            "Marrow-Gnawer", "Rhys the Redeemed", "Sliver Overlord", "Kenrith, the Returned King",
        };
        static readonly string[] Places =
        {
            "Yavimaya, Cradle of Growth", "Nykthos, Shrine to Nyx", "Cabal Coffers", "Boseiju, Who Endures", "Command Tower",
            "Urborg, Tomb of Yawgmoth", "Reliquary Tower", "Ancient Tomb", "Gaea's Cradle", "Rogue's Passage", "Bojuka Bog",
            "Reflecting Pool", "Otawara, Soaring City", "Takenuma, Abandoned Mire",
        };

        readonly RectTransform root, nav, middle, preview;
        readonly TMP_InputField nameField;
        readonly PlayerProfile draft;
        readonly string fallbackArt;
        readonly List<string> mine;
        readonly Action saved, closed;
        Part part;
        string search = "";
        RectTransform results;
        readonly Typed typed;

        /// <param name="commander">The art your banner shows if you never picked a picture (may be null).</param>
        /// <param name="myCommanders">Your decks' commanders: offered first.</param>
        /// <param name="saved">After Save: tell the table.</param>
        public PersonalizeScreen(Transform parent, string commander, IEnumerable<string> myCommanders, Action saved, Action closed)
        {
            this.saved = saved;
            this.closed = closed;
            fallbackArt = commander;
            mine = myCommanders.Where(c => !string.IsNullOrEmpty(c)).Distinct().ToList();
            draft = MyProfile.Load();
            // Start from the commander your banner already shows.
            if (draft.picture == null && !string.IsNullOrEmpty(commander)) draft.picture = new PlayerProfile.CardArt { card = commander };

            root = Ui.Stretch(Flat.Textured(Ui.Panel(parent, "Personalize", Flat.PanelColor), Flat.PanelColor).rectTransform);
            const float side = 440;
            PageAir.On(root);
            var wall = Ui.Stretch(DeckParts.Wall(root, "Wall"), WallLeft, Foot, side + 2 * Margin, Head);
            DeckParts.Shade(wall, true);
            Flat.Across(Flat.Title(root, "Profile", 52), 34, 80, Margin, 400);
            typed = root.gameObject.AddComponent<Typed>();
            nav = Ui.Rect(root, "Parts");
            Flat.At(nav, Margin, Head - 12, 230, 400);

            middle = Ui.Stretch(Ui.Rect(root, "Choices"), WallLeft + 24, Foot, side + 2 * Margin, Head);

            // The preview keeps its size on every screen, so the choices get the extra width.
            var right = Ui.Rect(root, "Preview column");
            right.anchorMin = new Vector2(1, 0);
            right.anchorMax = Vector2.one;
            right.offsetMin = new Vector2(-side - Margin, Foot);
            right.offsetMax = new Vector2(-Margin, -Head);
            var frame = Flat.Panel(right, "Your banner", Flat.Ivory); // the lobby frames your own banner the same way
            Flat.Across(frame, 0, PlayerBanner.HeadHeight + 6);
            preview = Ui.Stretch(Flat.Panel(frame, "Banner", Flat.PanelColor), 3, 3, 3, 3);
            Flat.Across(Flat.Line(right, "Your name", 22, Flat.Dim), 566, 30);
            nameField = Flat.Input(right, "Enter your name", MyProfile.MaxName);
            Flat.Across(nameField, 600, 60);
            nameField.text = MyProfile.Name;
            nameField.onValueChanged.AddListener(_ => Preview());
            var save = Flat.Main(right, "Save", Save, "Save profile");
            Flat.AcrossBottom(save, 0, 76);
            save.GetComponentInChildren<TextMeshProUGUI>().fontSize = 32;

            var back = Flat.Quiet(root, "Back", Close, "Close personalize");
            var brt = (RectTransform)back.transform;
            brt.anchorMin = brt.anchorMax = brt.pivot = Vector2.zero;
            brt.sizeDelta = new Vector2(150, 60);
            brt.anchoredPosition = new Vector2(Margin, Foot);
            Show(Part.Picture);
            Preview();
        }

        public bool Open => root != null;

        public void Close()
        {
            if (root == null) return;
            root.gameObject.SetActive(false);
            UnityEngine.Object.Destroy(root.gameObject);
            closed?.Invoke();
        }

        void Save()
        {
            string name = nameField.text.Trim();
            if (name.Length > 0) MyProfile.Name = name;
            MyProfile.Save(draft);
            Sfx.Play("confirm");
            saved?.Invoke();
            Close();
        }

        void Preview()
        {
            Ui.Clear(preview);
            string name = nameField.text.Trim();
            PlayerBanner.Head(preview, draft, CommanderLobbyStyle.DisplayLabel(name, "Your name"), "", fallbackArt, preview.rect.width);
        }

        void Show(Part which)
        {
            part = which;
            search = "";
            typed.StopAllCoroutines();
            Ui.Clear(nav);
            float y = 0;
            foreach (Part p in Enum.GetValues(typeof(Part)))
            {
                var to = p;
                bool here = p == part;
                var entry = Ui.Rect(nav, "Part " + p);
                Flat.At(entry, 0, y, 230, 62);
                entry.gameObject.AddComponent<Image>().color = Color.clear;
                var label = Flat.Title(entry, p.ToString(), 34, TextAlignmentOptions.MidlineLeft);
                label.color = here ? Flat.Ivory : Flat.Dim;
                Ui.Stretch(label.rectTransform);
                if (here) Flat.AcrossBottom(Ui.Panel(entry, "Here", Flat.Ivory, false), 2, 3, 0, 230 - label.GetPreferredValues(p.ToString()).x);
                Ui.Clickable(entry.gameObject, () => { if (part != to) { Sfx.Play("click"); Show(to); } });
                y += 68;
            }

            Ui.Clear(middle);
            bool cards = part == Part.Picture || part == Part.Banner;
            if (cards)
            {
                var field = Flat.Input(middle, part == Part.Picture ? "Search a card, like Krenko" : "Search a card, like Command Tower", 60);
                Flat.Across(field, 38 - Head, 56, -24, 0); // up beside the title
                field.onValueChanged.AddListener(t => { search = t.Trim(); typed.StopAllCoroutines(); typed.StartCoroutine(SearchSoon()); });
            }
            results = Ui.ScrollList(middle, "Results", out var scroll);
            Ui.Stretch((RectTransform)scroll.transform, -8, 0, 0, 0);
            Craft.FadeEnd(scroll, 60);
            UnityEngine.Object.DestroyImmediate(results.GetComponent<VerticalLayoutGroup>());
            var grid = results.gameObject.AddComponent<GridLayoutGroup>();
            grid.cellSize = part == Part.Picture ? new Vector2(190, 218) : part == Part.Border ? new Vector2(236, 290)
                : part == Part.Banner ? new Vector2(318, 240) : new Vector2(484, 76);
            grid.spacing = part == Part.Title ? new Vector2(16, 12) : new Vector2(part == Part.Picture ? 8 : 16, 16);
            // As many columns as come closest to that width; together they fill the wall.
            float room = middle.rect.width - 8 - 24, step = grid.cellSize.x + grid.spacing.x;
            int columns = Mathf.Max(1, Mathf.RoundToInt((room + grid.spacing.x) / step));
            grid.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
            grid.constraintCount = columns;
            grid.cellSize = new Vector2(Mathf.Floor((room + grid.spacing.x) / columns - grid.spacing.x), grid.cellSize.y);
            grid.padding = new RectOffset(8, 8, 32, 64);
            Results();
        }

        /// <summary>Waits for a pause in the typing: every search asks for up to 40 pictures.</summary>
        IEnumerator SearchSoon()
        {
            yield return Anim.Wait(0.35f);
            Results();
        }

        sealed class Typed : MonoBehaviour { }

        void Results()
        {
            Ui.Clear(results);
            switch (part)
            {
                case Part.Border:
                    foreach (var (id, label) in ProfileLook.Borders) BorderChoice(id, label);
                    break;
                case Part.Title:
                    TitleChoice(null, "No title");
                    foreach (var (id, label) in ProfileLook.Titles) TitleChoice(id, label);
                    break;
                default:
                    var cards = Cards().ToList();
                    foreach (string card in cards) CardChoice(card, cards.Count(c => Short(c) == Short(card)) > 1);
                    break;
            }
        }

        IEnumerable<string> Cards()
        {
            var chosen = part == Part.Picture ? draft.picture?.card : PlayerBanner.Place(draft, fallbackArt);
            if (search.Length == 0)
                return new[] { chosen }.Concat(part == Part.Picture ? mine.Concat(Faces) : Places.Concat(mine)).Where(c => !string.IsNullOrEmpty(c)).Distinct().Take(MaxFound);
            var index = CardIndexFile.Current;
            // Forge's card list is still being made (the first minutes of a new version): only a full name can be found.
            return index == null ? new[] { search } : Find(index.Cards, search);
        }

        /// <summary>Cards whose name has these letters: names that start with them first, then short names.</summary>
        public static List<string> Find(IEnumerable<IndexCard> cards, string search) =>
            cards.Where(c => c.Name != null && c.Name.IndexOf(search, StringComparison.OrdinalIgnoreCase) >= 0)
                .OrderBy(c => c.Name.StartsWith(search, StringComparison.OrdinalIgnoreCase) ? 0 : 1).ThenBy(c => c.Name.Length).ThenBy(c => c.Name, StringComparer.Ordinal)
                .Select(c => c.Name).Distinct().Take(MaxFound).ToList();

        /// <summary>"Kozilek" is enough beside its picture.</summary>
        static string Short(string card) => card.Split(',')[0];

        /// <param name="twin">Another picture here has the same first name: this one goes by the rest of its name.</param>
        void CardChoice(string card, bool twin)
        {
            bool picture = part == Part.Picture;
            bool current = card == (picture ? draft.picture?.card : PlayerBanner.Place(draft, fallbackArt));
            var tile = Choice("Art " + card, () =>
            {
                var art = new PlayerProfile.CardArt { card = card };
                if (picture) draft.picture = art; else draft.banner = art;
            });
            if (picture)
            {
                var at = new Vector2(0, -92);
                PlayerBanner.Portrait(tile, card, current ? "ivory" : ProfileLook.Steel, 136, at); // the carved ring also hides the mask's hard edge
            }
            else
            {
                var box = Ui.Panel(tile, "Picture", Flat.Field, false);
                Flat.Across(box, 0, 198);
                PlayerBanner.Art(CoverArt.Create(box.transform, "Face"), card, Standin.Kind.Art);
                if (current) Craft.Frame(box.transform, 4);
            }
            Label(tile, !picture ? card : twin && card.Contains(", ") ? card.Substring(card.IndexOf(',') + 2) : Short(card), current);
        }

        void BorderChoice(string id, string label)
        {
            bool current = id == (draft.border ?? "ivory");
            var tile = Choice("Border " + id, () => draft.border = id);
            PlayerBanner.Portrait(tile, draft.picture?.card, id, 146, new Vector2(0, -124));
            Label(tile, label, current);
        }

        void TitleChoice(string id, string label)
        {
            bool current = id == draft.title;
            var b = Flat.Quiet(results, label, () => Pick(() => draft.title = id), "Title " + (id ?? "none"));
            b.GetComponentInChildren<TextMeshProUGUI>().fontSize = 24;
            if (current) Craft.Frame(b.transform, 4);
        }

        RectTransform Choice(string name, Action pick)
        {
            var tile = Ui.Rect(results, name);
            tile.gameObject.AddComponent<Image>().color = Color.clear;
            Ui.Clickable(tile.gameObject, () => { Sfx.Play("click"); Pick(pick); });
            return tile;
        }

        void Pick(Action pick)
        {
            pick();
            Preview();
            Results();
        }

        void Label(RectTransform tile, string text, bool current)
        {
            var label = Flat.Line(tile, CommanderLobbyStyle.DisplayLabel(text), 20, DeckParts.Ink, TextAlignmentOptions.Center, "Name");
            Flat.AcrossBottom(label, 4, 34, -8, -8); // a long name may use the gap
            if (!current) return;
            label.fontStyle = FontStyles.Bold;
            if (part == Part.Banner) return; // its picture has the frame
            float wide = Mathf.Min(label.GetPreferredValues(label.text).x, ((GridLayoutGroup)results.GetComponent<LayoutGroup>()).cellSize.x - 8);
            var mark = Ui.Panel(tile, "Chosen", DeckParts.Ink, false).rectTransform;
            mark.anchorMin = mark.anchorMax = new Vector2(.5f, 0);
            mark.sizeDelta = new Vector2(wide, 3);
            mark.anchoredPosition = new Vector2(0, 3);
        }
    }
}
