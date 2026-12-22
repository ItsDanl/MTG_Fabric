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
    /// <summary>Setting up a game beside its gate: against the computer, against the boss, or a table with friends.</summary>
    public sealed partial class MenuScreen
    {
        const float Half = 412, RightColumn = 500, BodyTop = 210, BodyHeight = 590, HostTop = 352;
        RectTransform playPage, setupSlab, setupBody, joinBand, boardList;
        TextMeshProUGUI setupTitle, joinStatus;
        TMP_InputField inviteField;
        Button joinButton, hostButton;
        string board; // Test table: the chosen board file (null = an empty table)

        void BuildSetup()
        {
            playPage = Ui.Stretch(Ui.Rect(root, "Play page"));
            Juice.Appear(playPage.gameObject, 0.985f);
            setupSlab = GateSlab(playPage, "", out setupBack);
            setupTitle = setupSlab.Find("Mode title").GetComponent<TextMeshProUGUI>();
            setupBody = Ui.Stretch(Ui.Rect(setupSlab, "Setup"));
            setupBody.SetSiblingIndex(setupBack.transform.GetSiblingIndex());
            BuildJoinBand();
        }

        void DrawSetup()
        {
            // Rebuilt after every choice: put the keyboard's place back where it was.
            var es = EventSystem.current;
            var was = es == null ? null : es.currentSelectedGameObject;
            string name = null, group = null;
            if (was != null && was.transform.IsChildOf(setupBody)) { name = was.name; group = was.transform.parent.name; }
            Ui.Clear(setupBody);
            hostButton = null;
            bool test = mode.Mode == PlayKind.Test && Preferences.DevMode, online = mode.IsTable && mode.WithFriends;
            setupTitle.text = test ? "Test table" : overlord ? "Eldrazi Overlord" : "Commander";
            joinBand.gameObject.SetActive(online);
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
            var all = GameSetup.OverlordDifficulties.ToList();
            float height = (BodyHeight - 16 * (all.Count - 1)) / all.Count;
            for (int i = 0; i < all.Count; i++)
            {
                string level = all[i].Key;
                var emblems = all[i].Value.Select(e => e.Replace("Boss Emblem - ", "")).ToList();
                BigChoice(levels, level, emblems.Count == 0 ? "No emblems" : string.Join("\n", Pairs(emblems)), difficulty == level,
                    0, i * (height + 16), Half, height, () => { difficulty = level; Redraw(); }, framed: true);
            }
            SlabMain(setupBody, "Start battle", Start, "Start Overlord");
        }

        static IEnumerable<string> Pairs(List<string> words)
        {
            for (int i = 0; i < words.Count; i += 2) yield return string.Join("  ·  ", words.Skip(i).Take(2));
        }

        /// <summary>A large choice: its name, and what it means under it.</summary>
        static Button BigChoice(RectTransform parent, string title, string detail, bool chosen, float x, float y, float w, float h, Action pick, bool framed = false)
        {
            var b = Ui.Button(parent, title, () => pick(), 32, "Button " + title);
            Put(b, x, y, w, h);
            // A big one is framed in ivory like a chosen deck: filled, it would outshine the main button.
            Craft.Chosen(b, chosen && !framed);
            if (chosen && framed) Craft.Frame(b.transform, 4);
            Ui.GetOrAdd<ChosenMark>(b.gameObject).On = chosen;
            var name = b.GetComponentInChildren<TextMeshProUGUI>();
            if (Theme.Display != null) name.font = Theme.Display;
            name.alignment = TextAlignmentOptions.BottomLeft;
            int lines = detail.Split('\n').Length;
            float block = 40 + 6 + lines * 28, top = (h - block) / 2;
            Ui.Stretch(name.rectTransform, 28, h - top - 42, 16, top - 2);
            var t = Ui.Text(b.transform, detail, 21, chosen && !framed ? Theme.Hex("#201C15") : Flat.Dim, TextAlignmentOptions.TopLeft, "Detail");
            t.raycastTarget = false;
            Ui.Stretch(t.rectTransform, 28, 0, 16, top + 46);
            return b;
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
                // Nothing here yet: a dark niche in the stone that says what to do.
                Flat.Textured(box.GetComponent<Image>(), Theme.Hex("#0D1210"));
                Flat.Rule(box, height / 2 + 34, 260);
                Ui.GetOrAdd<SeatHover>(frame.gameObject).Edge = frame;
                Ui.Stretch(Flat.Title(box, "Choose a deck", 30, TextAlignmentOptions.Center, "Deck").rectTransform, 0, 40, 0, 0);
                return frame;
            }
            bool tall = height > 240; // art above the names, or beside them
            const float strip = 122;
            var window = Ui.Rect(box, "Window");
            window.gameObject.AddComponent<RectMask2D>();
            if (tall) Ui.Stretch(window, 0, strip - edge, 0, 0);
            else { Ui.Anchor(window, 0, 0, 0, 1); window.offsetMax = new Vector2(168, 0); }
            var art = CoverArt.Create(window, "Art", .7f);
            PlayerBanner.Art(art, commander?.Name);
            var hover = Ui.GetOrAdd<SeatHover>(frame.gameObject);
            hover.Art = art;
            hover.Edge = frame;
            hover.Chosen = chosen;

            float left = (tall ? 20 : 188) - edge, words = width - left - 20, top = (tall ? height - strip + 12 : (height - 92) / 2) - edge;
            var name = Head(box, SpokenName(model.Name), 25, left, top, words, 34, "Deck");
            name.overflowMode = TextOverflowModes.Ellipsis;
            var who = Say(box, model.Commanders.FirstOrDefault()?.Name ?? "", 20, Flat.Dim, left, top + 36, words, 26, name: "Commander");
            who.overflowMode = TextOverflowModes.Ellipsis;
            hover.Note = Say(box, note, 19, Flat.Jade, left, top + 62, words, 26, name: "Note");
            return frame;
        }

        static readonly HashSet<string> Basics = new HashSet<string> { "Plains", "Island", "Swamp", "Mountain", "Forest", "Wastes" };
        static DeckModel.Entry Face(DeckModel deck) => deck.Main.Where(e => !Basics.Contains(e.Name)).OrderByDescending(e => e.Count).FirstOrDefault();

        /// <summary>A deck named like a file ("green-omnath") reads like a name; any other name stays as its owner wrote it.</summary>
        public static string SpokenName(string name) => name.Any(char.IsUpper) || name.Contains(' ') ? name
            : System.Globalization.CultureInfo.InvariantCulture.TextInfo.ToTitleCase(name.Replace('-', ' ').Replace('_', ' '));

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
            Head(setupBody, "Open a table", 32, Pad, HostTop, 400, 48);
            float row = HostTop + 66;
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
            float top = row + 104;
            if (overlord)
            {
                Say(setupBody, "Boss", 24, Flat.Dim, Pad, row + 60, 110, 48);
                var levels = GameSetup.OverlordDifficulties.Keys.ToList();
                Tray(setupBody, "Overlord difficulty", Pad + 114, row + 60, 480, 48, levels, levels.IndexOf(difficulty),
                    i => { difficulty = levels[i]; Redraw(); }, tips: levels.Select(TipDifficulty).ToList());
                var emblems = GameSetup.OverlordDifficulties[difficulty].Select(e => e.Replace("Boss Emblem - ", "")).ToList();
                Say(setupBody, emblems.Count == 0 ? "The boss starts with no emblems" : "The boss starts with " + string.Join(", ", emblems), 20, Flat.Dim, Pad + 114, row + 112, SlabWidth - 2 * Pad - 114, 30, name: "Boss start");
                top = row + 150;
            }

            // The table as it will be: you, an empty ring for each friend, the computers.
            int seats = 1 + mode.OnlineFriendSeats + mode.OnlineAiSeats;
            var profile = MyProfile.Load();
            for (int i = 0; i < seats; i++)
            {
                var place = Ui.Rect(setupBody, "Place " + (i + 1));
                Put(place, SlabWidth / 2 + (i - (seats - 1) / 2f) * 208 - 104, top, 208, 196);
                bool me = i == 0, friend = !me && i <= mode.OnlineFriendSeats;
                string own = string.IsNullOrEmpty(profile.picture?.card) ? CommanderOf(myDeck) : profile.picture.card;
                if (me) PlayerBanner.Portrait(place, own, profile.border, 108, new Vector2(0, -88));
                else if (friend) FriendPlace(place);
                else PlayerBanner.Portrait(place, CommanderOf(Pick(i - mode.OnlineFriendSeats)), ProfileLook.Steel, 108, new Vector2(0, -88));
                Say(place, me ? "You" : friend ? "Friend" : overlord ? "Ally" : "Computer", 22, me ? Flat.Ivory : Flat.Dim, 0, 166, 208, 30, TextAlignmentOptions.Center);
            }
            hostButton = SlabMain(setupBody, "Open table", Host, "Host game");
            PaintJoin();
        }

        /// <summary>The same carved ring as everyone's, empty and unlit.</summary>
        static void FriendPlace(RectTransform place)
        {
            PlayerBanner.Portrait(place, null, ProfileLook.Steel, 108, new Vector2(0, -88));
            place.Find("Border").GetComponent<RawImage>().color = new Color(.6f, .6f, .6f);
        }

        /// <summary>Joining stays put while the choices above it are redrawn, so a half-typed link is never lost.</summary>
        void BuildJoinBand()
        {
            joinBand = JoinBand(setupSlab, out inviteField);
            joinButton = Flat.Quiet(joinBand, "Join", Join, "Join game");
            Put(joinButton, Pad + 676, 62, SlabWidth - 2 * Pad - 676, 60);
            joinStatus = Say(joinBand, "", 20, Flat.Problem, Pad, 128, SlabWidth - 2 * Pad, 30, name: "Status");
            inviteField.onValueChanged.AddListener(_ => { joinStatus.text = ""; PaintJoin(); });
        }

        /// <summary>Joining looks the same whatever is played: the link, and help beside the heading. The page adds its Join button.</summary>
        RectTransform JoinBand(RectTransform slab, out TMP_InputField field)
        {
            var band = Ui.Rect(slab, "Join a friend");
            Put(band, 0, 146, SlabWidth, HostTop - 146);
            Head(band, "Join a friend", 32, Pad, 0, 400, 48);
            field = Input(band, "Paste an invite link", false);
            field.name = "Invite link";
            field.textComponent.fontSize = ((TextMeshProUGUI)field.placeholder).fontSize = 22;
            Put(field, Pad, 62, 660, 60);
            var help = Flat.Quiet(band, "How to connect", () => OnlineHelp.Show(canvasRoot), "How to connect");
            help.GetComponentInChildren<TextMeshProUGUI>().fontSize = 22;
            Put(help, SlabWidth - Pad - 220, 0, 220, 48);
            Flat.Rule(band, 178, SlabWidth - 2 * Pad);
            return band;
        }

        /// <summary>The one main button is Open table, until there is a link to join with.</summary>
        void PaintJoin()
        {
            bool link = inviteField.text.Trim().Length > 0;
            joinButton.interactable = link;
            Craft.Paint(joinButton, link ? Craft.Kind.Main : Craft.Kind.Quiet).GetComponentInChildren<TextMeshProUGUI>().color = link ? Flat.OnJade : Flat.Dim;
            if (hostButton != null) Craft.Paint(hostButton, link ? Craft.Kind.Quiet : Craft.Kind.Main);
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
