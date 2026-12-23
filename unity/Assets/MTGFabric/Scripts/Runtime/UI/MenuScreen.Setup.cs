using System;
using System.Collections.Generic;
using System.Linq;
using MTGFabric.Cards;
using MTGFabric.Engine;
using MTGFabric.Game;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace MTGFabric.UI
{
    /// <summary>Setting up a game beside its door: against the computer, against the boss, or a table with friends.</summary>
    public sealed partial class MenuScreen
    {
        const float Half = 412, RightColumn = 500, BodyTop = 210, BodyHeight = 590, HostTop = 152;
        RectTransform playPage, setupSlab, setupBody, boardList;
        TextMeshProUGUI setupTitle;
        string board; // Test table: the chosen board file (null = an empty table)

        void BuildSetup()
        {
            playPage = Ui.Stretch(Ui.Rect(root, "Play page"));
            Juice.Appear(playPage.gameObject, 0.985f);
            setupSlab = GateSlab(playPage, "", out setupBack);
            setupTitle = setupSlab.Find("Mode title").GetComponent<TextMeshProUGUI>();
            setupBody = Ui.Stretch(Ui.Rect(setupSlab, "Setup"));
            setupBody.SetSiblingIndex(setupBack.transform.GetSiblingIndex());
        }

        void DrawSetup()
        {
            // Rebuilt after every choice: put the keyboard's place back where it was.
            var es = EventSystem.current;
            var was = es == null ? null : es.currentSelectedGameObject;
            string name = null, group = null;
            if (was != null && was.transform.IsChildOf(setupBody)) { name = was.name; group = was.transform.parent.name; }
            Ui.Clear(setupBody);
            bool test = mode.Mode == PlayKind.Test && Preferences.DevMode, online = mode.IsTable && mode.WithFriends;
            setupTitle.text = test ? "Test table" : overlord ? "Overlord" : "Commander";
            if (test) DrawTest();
            else if (online) DrawHost();
            else if (overlord) DrawBattle();
            else if (mode.Mode == PlayKind.Commander) DrawMatch();
            if (name == null) return;
            foreach (var b in setupBody.GetComponentsInChildren<Button>())
                if (b.name == name && b.transform.parent.name == group) { FocusModeControl(b); break; }
        }

        /// <summary>Against the computer: you on the left, up to three opponents on the right.</summary>
        void DrawMatch()
        {
            Say(setupBody, "You", 24, Flat.Dim, Pad, 152, 200, 44);
            Say(setupBody, "Opponents", 24, Flat.Dim, RightColumn, 152, 200, 44);
            Tray(setupBody, "Commander opponent count", RightColumn + Half - 186, 152, 186, 44, new[] { "1", "2", "3" }, aiDecks.Count - 1, i => SetOpponents(i + 1));
            MySeat(BodyHeight);
            Stack(aiDecks.Count, RightColumn, BodyTop, BodyHeight, (i, y, h) =>
                DeckSeat("AI " + (i + 1), aiDecks[i], RightColumn, y, h, () => ChooseSeatDeck("AI " + (i + 1), aiDecks[i], d => { aiDecks[i] = d; Redraw(); })));
            SlabMain(setupBody, "Start match", Start, "Start game");
        }

        /// <summary>The boss: your side on the left, how strong it starts on the right.</summary>
        void DrawBattle()
        {
            Say(setupBody, "You", 24, Flat.Dim, Pad, 152, 120, 44);
            Say(setupBody, "Allies", 24, Flat.Dim, Pad + Half - 186 - 116, 152, 100, 44, TextAlignmentOptions.MidlineRight);
            Tray(setupBody, "AI ally count", Pad + Half - 186, 152, 186, 44, new[] { "0", "1", "2" }, allyDecks.Count, i => { SetAllies(i); Redraw(); });
            Stack(allyDecks.Count + 1, Pad, BodyTop, BodyHeight, (i, y, h) =>
            {
                if (i == 0) MySeat(h);
                else DeckSeat("Ally " + i, allyDecks[i - 1], Pad, y, h, () => ChooseSeatDeck("Ally " + i, allyDecks[i - 1], d => { allyDecks[i - 1] = d; Redraw(); }));
            });
            Say(setupBody, "The boss starts with", 24, Flat.Dim, RightColumn, 152, Half, 44);
            var levels = Ui.Rect(setupBody, "Overlord difficulty");
            Put(levels, RightColumn, BodyTop, Half, BodyHeight);
            float height = (BodyHeight - 2 * 16) / 3;
            DrawBossLevels(levels, Half, height, new Vector2(0, height + 16));
            SlabMain(setupBody, "Start match", Start, "Start Overlord");
        }

        void DrawBossLevels(RectTransform parent, float w, float h, Vector2 step)
        {
            int i = 0;
            foreach (var (level, cards) in GameSetup.OverlordDifficulties)
            {
                var emblems = cards.Select(e => e.Replace("Boss Emblem - ", "")).ToList();
                BigChoice(parent, level, emblems.Count == 0 ? "No emblems" : string.Join("\n", Pairs(emblems)), difficulty == level,
                    i * step.x, i * step.y, w, h, () => { difficulty = level; Redraw(); }, "overlord", emblems.Count);
                i++;
            }
        }

        static IEnumerable<string> Pairs(List<string> words)
        {
            for (int i = 0; i < words.Count; i += 2) yield return string.Join(", ", words.Skip(i).Take(2));
        }

        /// <summary>A level of difficulty: its name, what it means, and the door's signs on the hall's green marble.</summary>
        static Button BigChoice(RectTransform parent, string title, string detail, bool chosen, float x, float y, float w, float h, Action pick, string sign, int signs)
        {
            var b = Ui.Button(parent, title, () => pick(), 32, "Button " + title);
            Put(b, x, y, w, h);
            Craft.Paint(b, Craft.Kind.Quiet);
            if (b.TryGetComponent<ButtonJuice>(out var juice)) juice.Grow = 1; // it stands in the wall: the light answers the pointer
            bool above = h > 220, beside = !above && h > 120; // where the signs are; a low choice has only its words
            const float words = 116, side = 168;
            float left = beside ? side + 22 : 28;
            if (above || beside)
            {
                var wall = Ui.Rect(b.transform, "Marble").gameObject.AddComponent<RawImage>();
                wall.raycastTarget = false;
                if (greenMarble == null) greenMarble = Flat.RawTexture("Menu/green-marble", TextureWrapMode.Repeat);
                wall.texture = greenMarble;
                wall.color = wall.texture == null ? Flat.Field : chosen ? Color.white : new Color(.62f, .62f, .62f);
                var area = new Vector2(above ? w - 4 : side, above ? h - words - 2 : h - 4);
                Put(wall, 2, 2, area.x, area.y);
                wall.uvRect = new Rect(signs * .31f, signs * .17f, area.x / 640, area.y / 640); // each a different piece of the wall
                Signs(wall.rectTransform, area, sign, signs, chosen);
            }
            // Framed in ivory like a chosen deck: filled, it would outshine the main button.
            if (chosen) Craft.Frame(b.transform, 4);
            Ui.GetOrAdd<ChosenMark>(b.gameObject).On = chosen;
            var name = b.GetComponentInChildren<TextMeshProUGUI>();
            name.alignment = TextAlignmentOptions.BottomLeft;
            int lines = detail.Split('\n').Length;
            float block = 40 + 6 + lines * 28, top = above ? h - words + 8 : // names on one line, however much is under them
                (h - block) / 2;
            Ui.Stretch(name.rectTransform, left, h - top - 42, 16, top - 2);
            var t = Ui.Text(b.transform, detail, 21, Flat.Dim, TextAlignmentOptions.TopLeft, "Detail");
            t.raycastTarget = false;
            t.textWrappingMode = TextWrappingModes.NoWrap;
            t.enableAutoSizing = true; // two emblems stay on one line
            t.fontSizeMin = 17;
            t.fontSizeMax = 21;
            Ui.Stretch(t.rectTransform, left, 0, 12, top + 46);
            return b;
        }

        static Texture2D greenMarble;
        /// <summary>
        /// As many as the number says: two side by side, three with one on top and four in a square where there is room, else in a row.
        /// None is one empty place: the sign's shape, sunk in the dark.
        /// </summary>
        static void Signs(RectTransform wall, Vector2 area, string sign, int count, bool lit)
        {
            var face = Craft.Picture("Menu/sign-" + sign);
            if (face == null) return;
            float aspect = face.rect.width / face.rect.height;
            int all = Mathf.Max(1, count);
            bool rows = all > 2 && area.y >= area.x * .7f;
            int across = rows ? 2 : all;
            float tall = Mathf.Min(area.y * (rows ? .52f : all == 1 ? .8f : .7f), area.x * (all == 1 ? .8f : 1.02f / across) / aspect);
            float step = rows || all == 2 ? area.x * .47f : area.x * .92f / across;
            for (int i = 0; i < all; i++)
            {
                var one = Ui.Panel(wall, "Sign", count == 0 ? new Color(0, .04f, .02f, .5f) : lit ? Color.white : new Color(.72f, .72f, .72f), false);
                one.sprite = face;
                var rt = one.rectTransform;
                rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(.5f, .5f);
                rt.sizeDelta = new Vector2(tall * aspect, tall);
                bool alone = rows && all == 3 && i == 0;
                int column = rows ? (all == 3 ? i - 1 : i % 2) : i, row = rows ? (all == 3 ? Mathf.Min(1, i) : i / 2) : 0;
                rt.anchoredPosition = new Vector2(alone ? 0 : (column - (across - 1) / 2f) * step, rows ? (row == 0 ? 1 : -1) * tall * .42f : 0);
            }
        }

        /// <summary>Splits a column evenly between a few things.</summary>
        static void Stack(int count, float x, float y, float height, Action<int, float, float> draw)
        {
            const float gap = 16;
            float each = (height - gap * (count - 1)) / Mathf.Max(1, count);
            for (int i = 0; i < count; i++) draw(i, y + i * (each + gap), each);
        }

        void MySeat(float height) => DeckSeat("You", myDeck, Pad, BodyTop, height, () => ChooseSeatDeck("Your", myDeck, d =>
        {
            myDeck = d;
            PlayerPrefs.SetString("MyDeck", d);
            Redraw();
            DrawProfile();
        }));

        /// <summary>Who sits there and with which deck. Click it to change the deck.</summary>
        void DeckSeat(string role, string file, float x, float y, float height, Action choose) =>
            Put(DeckPlate(setupBody, "Seat " + role, file, Half, height, "Change deck", false, choose), x, y, Half, height);

        /// <summary>A deck as a picture of its commander with the names under it (beside it when low). Ivory edge = the chosen one.</summary>
        Image DeckPlate(Transform parent, string objectName, string file, float width, float height, string note, bool chosen, Action click)
        {
            var model = file == null ? null : Model(file);
            // A Standard deck has no commander: the spell it has most of stands for it.
            var commander = model == null ? null : model.Commanders.FirstOrDefault() ?? Face(model);
            var frame = Ui.Panel(parent, objectName, SeatHover.Rest);
            frame.rectTransform.sizeDelta = new Vector2(width, height);
            Ui.Clickable(frame.gameObject, click);
            float edge = chosen ? 4 : 1;
            var box = Ui.Stretch(Ui.Panel(frame.transform, "Body", Flat.Field, false).rectTransform, edge, edge, edge, edge);
            if (file == null)
            {
                // Nothing here yet: a dark niche in the stone that says what to do, over a face-down card where there is room for it.
                Flat.Textured(box.GetComponent<Image>(), Theme.Hex("#0D1210"));
                Ui.GetOrAdd<SeatHover>(frame.gameObject).Edge = frame;
                var back = height > 400 ? CommanderSleeveArt.For(null) : null;
                float card = back != null ? height - 190 : 0, middle = back != null ? card + 100 : height / 2 - 20;
                if (back != null)
                {
                    var down = Ui.Rect(box, "Face down").gameObject.AddComponent<RoundPicture>();
                    down.raycastTarget = false;
                    down.texture = back.texture;
                    down.color = new Color(.62f, .62f, .62f);
                    float wide = card / DeckParts.CardHeight(1);
                    Put(down, (width - wide) / 2, 44, wide, card);
                }
                Put(Flat.Title(box, "Choose a deck", 30, TextAlignmentOptions.Center, "Deck"), 0, middle - 24, width, 48);
                Flat.Rule(box, middle + 34, 260);
                return frame;
            }
            bool tall = height > 240; // art above the names, or beside them
            const float strip = 122;
            var window = Ui.Rect(box, "Window");
            window.gameObject.AddComponent<RectMask2D>();
            if (tall) Ui.Stretch(window, 0, strip - edge, 0, 0);
            else { Ui.Anchor(window, 0, 0, 0, 1); window.offsetMax = new Vector2(168, 0); }
            var art = CoverArt.Create(window, "Art", .7f);
            PlayerBanner.Art(art, commander?.Name, Standin.Kind.Art);
            var hover = Ui.GetOrAdd<SeatHover>(frame.gameObject);
            hover.Art = art;
            hover.Edge = frame;
            hover.Chosen = chosen;

            float left = (tall ? 20 : 188) - edge, words = width - left - 20, top = (tall ? height - strip + 12 : (height - 92) / 2) - edge;
            var name = Head(box, model.Title, 25, left, top, words, 34, "Deck");
            name.overflowMode = TextOverflowModes.Ellipsis;
            var who = Say(box, model.Commanders.FirstOrDefault()?.Name ?? "", 20, Flat.Dim, left, top + 36, words, 26, name: "Commander");
            who.overflowMode = TextOverflowModes.Ellipsis;
            if (chosen)
            {
                // The same tag as on the art in use in the art picker.
                var tag = Flat.At(Ui.Panel(box, "In use", Flat.Ivory, false), 0, 0, 104, 40);
                Ui.Stretch(Flat.Line(tag, "Current", 22, Theme.Hex("#131816"), TextAlignmentOptions.Center, "Words").rectTransform);
            }
            hover.Note = Say(box, note, 19, Flat.Jade, left, top + 62, words, 26, name: "Note");
            return frame;
        }

        static readonly HashSet<string> Basics = new HashSet<string> { "Plains", "Island", "Swamp", "Mountain", "Forest", "Wastes" };
        static DeckModel.Entry Face(DeckModel deck) => deck.Main.Where(e => !Basics.Contains(e.Name)).OrderByDescending(e => e.Count).FirstOrDefault();

        public static string SpokenName(string name) => DeckLibrary.SpokenName(name);

        /// <summary>A seat answers the pointer: its art comes forward and its edge turns ivory.</summary>
        sealed class SeatHover : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, ISelectHandler, IDeselectHandler
        {
            public RawImage Art;
            public Image Edge;
            public TextMeshProUGUI Note;
            public bool Chosen, NoteAnswers = true;
            public static readonly Color Rest = Theme.Hex("#46524D");
            bool over, focused;
            float shown;
            public void OnPointerEnter(PointerEventData e) => over = true;
            public void OnPointerExit(PointerEventData e) => over = false;
            public void OnSelect(BaseEventData e) => focused = true;
            public void OnDeselect(BaseEventData e) => focused = false;
            void LateUpdate()
            {
                shown = Mathf.MoveTowards(shown, over || focused ? 1 : 0, Anim.Dt * 8);
                Edge.color = Chosen ? Flat.Ivory : Color.Lerp(Rest, Flat.Ivory, shown);
                if (Art == null) return; // an empty place
                Art.color = Color.Lerp(new Color(.86f, .86f, .86f), Color.white, shown);
                if (!Anim.Reduced) Art.rectTransform.localScale = Vector3.one * (1 + .035f * shown);
                if (NoteAnswers) Note.color = Color.Lerp(Flat.Jade, Flat.Ivory, shown);
            }
        }

        // ---- With friends ----

        void DrawHost()
        {
            // Four seats at most. Against the boss it takes one, so computers here are your allies.
            float row = HostTop + 8;
            Say(setupBody, "Friends", 24, Flat.Dim, Pad, row, 110, 48);
            var friends = Enumerable.Range(1, mode.MaxOnlineFriends).Select(n => n.ToString()).ToList();
            Tray(setupBody, "Online friend seats", Pad + 114, row, friends.Count * 62 - 6, 48, friends, mode.OnlineFriendSeats - 1,
                i => { mode.SetOnlineFriendSeats(i + 1); Redraw(); });
            if (mode.MaxOnlineAi > 0)
            {
                var ai = Enumerable.Range(0, mode.MaxOnlineAi + 1).Select(n => n.ToString()).ToList();
                float width = ai.Count * 62 - 6;
                Say(setupBody, overlord ? "Computer allies" : "Computers", 24, Flat.Dim, SlabWidth - Pad - width - 186, row, 172, 48, TextAlignmentOptions.MidlineRight);
                Tray(setupBody, "Online computer seats", SlabWidth - Pad - width, row, width, 48, ai, mode.OnlineAiSeats,
                    i => { mode.SetOnlineAiSeats(i); Redraw(); });
            }
            float top = row + 48;
            if (overlord)
            {
                Say(setupBody, "The boss starts with", 24, Flat.Dim, Pad, row + 58, 400, 48);
                const float gap = 14, high = 250;
                var levels = Ui.Rect(setupBody, "Overlord difficulty");
                Put(levels, Pad, row + 108, SlabWidth - 2 * Pad, high);
                DrawBossLevels(levels, (SlabWidth - 2 * Pad - 2 * gap) / 3, high, new Vector2((SlabWidth - 2 * Pad + gap) / 3, 0));
                top = row + 108 + high;
            }

            // The table as it will be: you, an empty ring for each friend, the computers. In the middle of what is left.
            const float ring = 156, seat = 216, tall = 250;
            top += (SlabHeight - 130 - top - tall) / 2;
            int seats = 1 + mode.OnlineFriendSeats + mode.OnlineAiSeats;
            var profile = MyProfile.Load();
            for (int i = 0; i < seats; i++)
            {
                var place = Ui.Rect(setupBody, "Place " + (i + 1));
                Put(place, SlabWidth / 2 + (i - (seats - 1) / 2f) * seat - seat / 2, top, seat, tall);
                bool me = i == 0, friend = !me && i <= mode.OnlineFriendSeats;
                string own = string.IsNullOrEmpty(profile.picture?.card) ? CommanderOf(myDeck) : profile.picture.card;
                if (me) PlayerBanner.Portrait(place, own, profile.border, ring, new Vector2(0, -108));
                else if (friend) FriendPlace(place, ring);
                else PlayerBanner.Portrait(place, CommanderOf(Pick(i - mode.OnlineFriendSeats)), ProfileLook.Steel, ring, new Vector2(0, -108));
                Say(place, me ? "You" : friend ? "Friend" : overlord ? "Ally" : "Computer", 24, me ? Flat.Ivory : Flat.Dim, 0, 214, seat, 34, TextAlignmentOptions.Center);
            }
            SlabMain(setupBody, "Host game", Host, "Host game");
        }

        /// <summary>The same carved ring as everyone's, unlit, with a champion in the dark: a place for a friend.</summary>
        static void FriendPlace(RectTransform place, float size)
        {
            PlayerBanner.Portrait(place, null, ProfileLook.Steel, size, new Vector2(0, -108), someone: false);
            place.Find("Border").GetComponent<RawImage>().color = new Color(.6f, .6f, .6f);
        }

        // ---- Test table (developer mode) ----

        void DrawTest()
        {
            boardList = Ui.ScrollList(setupBody, "Board list", out var scroll);
            Put(scroll, Pad, 152, SlabWidth - 2 * Pad, 660);
            scroll.GetComponent<Image>().color = Color.clear;
            DrawBoards();
            SlabMain(setupBody, "Test", () => ChooseDeck("Test", StartTest), "Start test table");
        }
    }
}
