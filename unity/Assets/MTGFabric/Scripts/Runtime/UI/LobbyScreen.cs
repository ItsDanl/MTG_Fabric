using System;
using System.Collections.Generic;
using System.Linq;
using MTGFabric.App;
using MTGFabric.Cards;
using MTGFabric.Engine;
using MTGFabric.Game;
using MTGFabric.Protocol;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace MTGFabric.UI
{
    /// <summary>
    /// Before an online game: everyone waits here. A tall banner per seat (who sits there, their deck, ready or not),
    /// the chat beside them, your own deck below. An open seat is where the host invites someone. The host can put the computer in a seat, close it or
    /// open it again. The game starts when every open seat is taken and everyone is ready, or when the host presses
    /// Start now. The engine decides; this screen only shows and sends.
    /// </summary>
    public sealed class LobbyScreen
    {
        const float Margin = 64, Gap = 24, BannerTop = 150, BannerFoot = 228;
        const int MaxChat = 200;
        const string NoDeckArt = "Command Tower"; // a player without a picture who has not picked a deck yet
        const string BossHome = "Eye of Ugin";
        const string BossArt = "Emrakul, the Aeons Torn"; // the Overlord's deck has no commander to show

        static readonly Color Outline = Theme.Hex("#36423D");

        readonly RectTransform root, left, side, warning, chatBox, seats, chat;
        readonly TextMeshProUGUI title, warningText, deckName, status;
        readonly RawImage deckCard;
        readonly TMP_InputField say;
        readonly ScrollRect chatScroll;
        readonly TextMeshProUGUI noTalk;
        bool wasOff;
        readonly Button readyButton, notReadyButton, startButton, warningFix, changeDeck, personalize;
        readonly string repoRoot;
        readonly Func<string> invite;   // the host's invite code ("" while it's being made); null for players who joined
        readonly Action leave;
        readonly FriendTables friends;
        readonly Func<HostWarning> hostWarning;
        InvitePanel inviting;           // the friends list, while it's open
        GameSession session;
        LobbyMessage shown;
        LobbyDeckCheckMessage shownCheck;
        PersonalizeScreen profile;      // Personalize, while it's open
        RectTransform chooser;          // the deck list, while it's open
        List<string> decks;             // your playable decks, read when the lobby opens and when the list opens
        string myDeck, shownDeck;
        int chatShown, toBottom, removing;
        float shownWidth;
        bool sentFirst, sidePlaced;

        public bool Visible => root.gameObject.activeSelf;

        /// <summary>Something that keeps friends from reaching this PC, and what the button beside it does.</summary>
        public sealed class HostWarning
        {
            public string Text, Button;
            public Action Fix;
        }

        /// <param name="hostWarning">What keeps friends out right now; null when nothing does.</param>
        public LobbyScreen(Transform canvas, string repoRoot, Func<string> invite, Action leave, FriendTables friends, Func<HostWarning> hostWarning)
        {
            this.friends = friends;
            this.hostWarning = hostWarning;
            this.repoRoot = repoRoot;
            this.invite = invite;
            this.leave = leave;
            root = Ui.Stretch(Ui.Panel(canvas, "Lobby", Theme.Background).rectTransform);
            Stage.Layer(root, 85); // over the table and its views until the game starts (under the Esc menu)
            var hall = CoverArt.Create(root, "Hall", 0.5f);
            hall.texture = Resources.Load<Texture2D>("UI/EclipseHome");
            hall.enabled = hall.texture != null;
            hall.color = new Color(0.24f, 0.24f, 0.24f); // quiet: the banners lead
            PageAir.On(root, hall.rectTransform);

            // Left: what table this is, the seats, your deck and what everyone is waiting for.
            left = Ui.Rect(root, "Table");
            title = Flat.Title(left, "", 56);
            Flat.Across(title, 34, 80, Margin, Gap);
            seats = Ui.Rect(left, "Seats");
            Ui.Stretch(seats, Margin, BannerFoot, 40, BannerTop);
            var row = Ui.HRow(seats, Gap, 0, TextAnchor.UpperLeft, true);
            row.childForceExpandHeight = true;

            deckCard = CardPlace(left, "Your commander", 102, out var place);
            Foot(place, Margin, Flat.ScreenEdge, 102, 142);
            deckName = Flat.Title(left, "", 34, name: "Your deck");
            Flat.AcrossBottom(deckName, Flat.ScreenEdge + 76, 46, Margin + 126, 40);
            changeDeck = Flat.Quiet(left, "Change deck", () => OpenDecks(0), "Change deck");
            Foot(changeDeck, Margin + 126, Flat.ScreenEdge, 190, 54);
            personalize = Flat.Quiet(left, "Edit profile", OpenProfile, "Personalize");
            Foot(personalize, Margin + 332, Flat.ScreenEdge, 190, 54);
            status = Flat.Line(left, "", 24, Flat.Ivory, TextAlignmentOptions.MidlineLeft, "Status");
            status.textWrappingMode = TextWrappingModes.Normal;
            Flat.AcrossBottom(status, Flat.ScreenEdge - 8, 70, Margin + 552, 250);
            var back = Flat.Quiet(left, "Leave", () => leave?.Invoke(), "Leave lobby");
            var brt = (RectTransform)back.transform;
            brt.anchorMin = brt.anchorMax = brt.pivot = new Vector2(1, 0);
            brt.sizeDelta = new Vector2(170, 54);
            brt.anchoredPosition = new Vector2(-40, Flat.ScreenEdge);

            // Right: the chat and the one big button (and, above them, what keeps friends out).
            side = Flat.Textured(Ui.Panel(root, "Side", Flat.Side), Flat.Side).rectTransform;
            MenuScreen.Marble(side);
            warning = Ui.Rect(side, "Host warning");
            Flat.Across(warning, 28, 76, 28, 28);
            warningText = Flat.Line(warning, "", 23, Flat.Problem, TextAlignmentOptions.MidlineLeft, "Warning");
            warningText.textWrappingMode = TextWrappingModes.Normal;
            Ui.Stretch(warningText.rectTransform, 0, 0, 150, 0);
            warningFix = Flat.Quiet(warning, "Fix", () => hostWarning()?.Fix(), "Fix warning");
            var wrt = (RectTransform)warningFix.transform;
            wrt.anchorMin = wrt.anchorMax = wrt.pivot = new Vector2(1, 0.5f);
            wrt.sizeDelta = new Vector2(132, 56);

            chatBox = Ui.Rect(side, "Chat");
            Flat.Across(Flat.Title(chatBox, "Chat", 30), 0, 42, 0, 0);
            var under = Flat.Across(Ui.Rect(chatBox, "Separator"), 52, 20, 0, 0);
            Flat.Rule(under, 10, 320);
            chat = Ui.ScrollList(chatBox, "Chat lines", out chatScroll);
            Ui.Stretch((RectTransform)chatScroll.transform, 0, 80, 0, 52);
            var lines = chat.GetComponent<VerticalLayoutGroup>();
            lines.spacing = 0;
            lines.padding = new RectOffset(0, 0, 0, 8);
            noTalk = Flat.Line(chatBox, "No messages yet", 22, Flat.Dim, TextAlignmentOptions.TopLeft, "No messages");
            Ui.Stretch(noTalk.rectTransform, 0, 80, 0, 82);
            say = Flat.Input(chatBox, "Say something", MaxChat);
            Flat.AcrossBottom(say, 0, 60, 0, 0);
            say.onSubmit.AddListener(Say);

            readyButton = Flat.Main(side, "Ready", () => SetReady(true), "Ready");
            Flat.AcrossBottom(readyButton, 28, 142, 28, 28);
            startButton = Flat.Main(side, "Start now", () =>
            {
                if (session == null) return;
                session.SendLobbyStart();
                startButton.interactable = false; // until the engine answers
                Sfx.Play("confirm");
            }, "Start game");
            Flat.AcrossBottom(startButton, 90, 80, 28, 28);
            notReadyButton = Flat.Quiet(side, "I'm not ready", () => SetReady(false), "Not ready");
            Flat.AcrossBottom(notReadyButton, 28, 50, 28, 28);
            root.gameObject.SetActive(false);
        }

        /// <summary>Places something from the bottom left corner.</summary>
        static void Foot(Component c, float x, float y, float width, float height)
        {
            var rt = (RectTransform)c.transform;
            rt.anchorMin = rt.anchorMax = rt.pivot = Vector2.zero;
            rt.anchoredPosition = new Vector2(x, y);
            rt.sizeDelta = new Vector2(width, height);
        }

        /// <summary>Every frame while connecting: shows the lobby when the engine sends one, hides it once the game has a state.</summary>
        public void Tick(GameSession s)
        {
            bool want = s != null && s.Lobby != null && s.State == null && s.FatalError == null;
            if (!want)
            {
                if (Visible) root.gameObject.SetActive(false);
                CloseOverlay();
                session = null;
                shown = null;
                return;
            }
            if (session != s)
            {
                session = s;
                shown = null;
                sentFirst = false;
                chatShown = removing = 0;
                shownDeck = null;
                decks = MyDecks();
                Ui.Clear(chat);
                say.text = "";
            }
            if (!Visible) { root.gameObject.SetActive(true); root.SetAsLastSibling(); }
            Fit();
            ShowWarning();
            inviting?.Tick();
            ShowTalk();
            FitSide();
            var check = s.LobbyDeckCheck(s.Lobby.you);
            if (ReferenceEquals(s.Lobby, shown) && check == shownCheck) return;
            shown = s.Lobby;
            shownCheck = check;
            Redraw();
        }

        /// <summary>The side column takes a quarter of the screen, within reason; the seats get the rest.</summary>
        void Fit()
        {
            float width = root.rect.width;
            if (Mathf.Abs(width - shownWidth) < 0.5f) return;
            shownWidth = width;
            shown = null; // the banners' pictures depend on their width
            float column = Mathf.Clamp(width * 0.24f, 466, 586);
            Ui.Stretch(left, 0, 0, column, 0);
            side.anchorMin = new Vector2(1, 0);
            side.anchorMax = Vector2.one;
            sideShown = 0;
            side.offsetMin = new Vector2(16 - column, Flat.ScreenEdge + 15);
            side.offsetMax = new Vector2(-Flat.ScreenEdge - 15, -Flat.ScreenEdge - 15);
        }

        float sideShown;
        /// <summary>The column stands at the bottom and is only as tall as the talk in it: an empty chat takes no room from the players.</summary>
        void FitSide()
        {
            float most = root.rect.height - 2 * (Flat.ScreenEdge + 15);
            float around = 190 + 80 + 52 + (warning.gameObject.activeSelf ? 120 : 24);
            float want = !chatBox.gameObject.activeSelf ? around - 80 : Mathf.Min(most, around + Mathf.Max(110, chat.rect.height + 12));
            sideShown = sideShown == 0 || Anim.Reduced ? want : Mathf.Lerp(sideShown, want, Anim.Smooth(14));
            if (Mathf.Abs(sideShown - want) < .5f) sideShown = want;
            float top = sideShown - most - Flat.ScreenEdge - 15;
            if (Mathf.Abs(side.offsetMax.y - top) > .1f) side.offsetMax = new Vector2(side.offsetMax.x, top);
            noTalk.enabled = chatShown == 0;
        }

        // ---- The side column --------------------------------------------------------------------------------------

        void ShowWarning()
        {
            var news = hostWarning?.Invoke();
            bool talk = session.LobbyV2;
            if (!sidePlaced || warning.gameObject.activeSelf != (news != null) || chatBox.gameObject.activeSelf != talk)
            {
                sidePlaced = true;
                warning.gameObject.SetActive(news != null);
                chatBox.gameObject.SetActive(talk); // a host with an older engine has no chat
                Ui.Stretch(chatBox, 28, 190, 28, news != null ? 120 : 24);
            }
            if (news == null || warningText.text == news.Text) return;
            warningText.text = news.Text;
            Ui.SetLabel(warningFix, news.Button);
        }

        /// <summary>One press for someone new; with friends to pick from, their list.</summary>
        void OpenInvite(Button pressed)
        {
            if (friends.Book.People.Count == 0) { CopyLink(pressed); return; }
            inviting?.Close();
            inviting = new InvitePanel(left, friends, CopyLink, () => inviting = null);
        }

        bool CopyLink(Button pressed)
        {
            string code = invite?.Invoke();
            if (string.IsNullOrEmpty(code)) return false; // still being made (a few seconds at most)
            GUIUtility.systemCopyBuffer = InviteLink.For(code);
            Ui.SetLabel(pressed, "Link copied");
            Sfx.Play("confirm");
            return true;
        }

        void Say(string text)
        {
            // Unity also "submits" when the box loses the keyboard on some paths: only send what was typed.
            if (string.IsNullOrWhiteSpace(text)) return;
            session?.SendLobbyChat(text.Trim());
            say.text = "";
            say.ActivateInputField(); // keep talking
        }

        void ShowTalk()
        {
            // New lines need a layout pass before the list knows how far down the bottom is.
            if (toBottom > 0 && --toBottom == 0) chatScroll.verticalNormalizedPosition = 0;
            var talk = session.LobbyTalk;
            if (chatShown == talk.Count) return;
            // Someone reading back isn't pulled down by a new line.
            bool atBottom = chatShown == 0 || chatScroll.verticalNormalizedPosition < 0.02f || chat.rect.height <= chatScroll.viewport.rect.height;
            for (; chatShown < talk.Count; chatShown++)
            {
                if (talk[chatShown] is LobbyChatMessage said)
                {
                    var who = ChatLine(CommanderLobbyStyle.DisplayLabel(said.name, "Player " + said.seat),
                        said.seat == session.Lobby.you ? Flat.Jade : Flat.Ivory, 10);
                    who.fontStyle = FontStyles.Bold;
                    ChatLine(said.text, Flat.Ivory, 0);
                }
                else if (talk[chatShown] is LobbyNoteMessage news) ChatLine(NoteText(news), Flat.Dim, 10);
            }
            if (atBottom) toBottom = 2;
        }

        TextMeshProUGUI ChatLine(string text, Color color, float above)
        {
            var line = Flat.Line(chat, text, 23, color, name: "Chat line");
            line.textWrappingMode = TextWrappingModes.Normal;
            line.overflowMode = TextOverflowModes.Overflow;
            line.margin = new Vector4(0, above, 12, 0);
            return line;
        }

        static string NoteText(LobbyNoteMessage news)
        {
            string who = CommanderLobbyStyle.DisplayLabel(news.name, "Someone");
            switch (news.note)
            {
                case "joined": return who + " joined";
                case "left": return who + " left";
                case "removed": return who + " was removed by the host";
                case "tableChanged": return "Something changed. Everyone needs to ready up again.";
                default: return "";
            }
        }

        void SetReady(bool ready)
        {
            if (session == null || myDeck == null) return;
            session.SendReady(ready); // the button changes when the engine says so
            Sfx.Play(ready ? "confirm" : "click");
        }

        // ---- The table --------------------------------------------------------------------------------------------

        bool Hosting => shown.host > 0 ? shown.host == shown.you : invite?.Invoke() != null;

        List<string> MyDecks() =>
            DeckLibrary.List(repoRoot).Where(d => DeckLegality.Playable(d, repoRoot) && (Preferences.DevMode || !DeckLegality.IsDevDeck(d, repoRoot))).ToList();

        void Redraw()
        {
            var lobby = shown;
            var mine = lobby.seats.FirstOrDefault(x => x.seat == lobby.you);
            bool host = Hosting;
            bool overlord = lobby.mode != null && lobby.mode.IndexOf("Overlord", StringComparison.OrdinalIgnoreCase) >= 0;
            title.text = overlord ? "Eldrazi Overlord" : "Commander night";

            // The first time, the deck you last played is sent, so Ready is one click away.
            bool selected = myDeck != null && decks.Contains(myDeck);
            if (!selected || !CommanderLobbyStyle.AppliesTo(lobby.mode) || mine == null || !mine.connected || mine.ai)
                session.ClearLocalLobbyBackdrop();
            if (!selected)
            {
                string last = PlayerPrefs.GetString("MyDeck", null);
                myDeck = decks.Contains(last) ? last : decks.FirstOrDefault();
            }
            if (!sentFirst && myDeck != null) { sentFirst = true; SendDeck(myDeck); }

            Ui.Clear(seats);
            float width = (shownWidth - side.rect.width - Margin - 40 - Gap * (lobby.seats.Count - 1)) / Mathf.Max(1, lobby.seats.Count);
            foreach (var seat in lobby.seats) Seat(seat, width, host);
            if (!lobby.seats.Any(s => s.seat == removing && CommanderLobbyStyle.StateOf(s) == "player")) removing = 0;

            ShowMyDeck();
            status.text = CommanderLobbyStyle.StatusLine(lobby, host, myDeck != null,
                shownCheck != null && !shownCheck.ok ? shownCheck.problems.FirstOrDefault() : null);
            bool off = lobby.canStart && lobby.seats.All(s => CommanderLobbyStyle.StateOf(s) != "open"); // the game is about to begin
            status.fontSize = off ? 34 : 24;
            status.fontStyle = off ? FontStyles.Bold : FontStyles.Normal;
            if (off && !wasOff) Juice.Punch(status.transform);
            wasOff = off;
            status.color = mine?.deckState == "problem" || myDeck == null ? Flat.Problem : Flat.Ivory;

            // One main button: Ready, then (for the host, when the table can go) Start now.
            bool ready = mine != null && mine.ready;
            bool start = host && ready && lobby.canStart && lobby.seats.Any(s => CommanderLobbyStyle.StateOf(s) == "open");
            if (start && !startButton.gameObject.activeSelf) Juice.Punch(startButton.transform);
            readyButton.gameObject.SetActive(!ready);
            bool checking = mine?.deckState == "checking"; // Forge may still refuse the deck: nothing to say yes to yet
            Ui.SetLabel(readyButton, checking ? "Checking deck" : "Ready");
            Flat.SetUsable(readyButton, myDeck != null && !checking && mine?.deckState != "problem");
            startButton.gameObject.SetActive(start);
            startButton.interactable = true;
            notReadyButton.gameObject.SetActive(ready);
            Flat.AcrossBottom(notReadyButton, 40, start ? 50 : 64, 48, 48);
        }

        void ShowMyDeck()
        {
            changeDeck.interactable = decks.Count > 0;
            personalize.gameObject.SetActive(session.LobbyV2); // an older engine wouldn't pass it on
            if (shownDeck == myDeck) return;
            shownDeck = myDeck;
            deckCard.enabled = false;
            deckCard.transform.parent.gameObject.SetActive(myDeck != null);
            deckName.text = "";
            if (myDeck == null) return;
            try
            {
                var model = DeckModel.Load(myDeck);
                deckName.text = CommanderLobbyStyle.DisplayLabel(model.Title, "Unnamed deck");
                Card(deckCard, model.Commanders.FirstOrDefault(), () => shownDeck);
            }
            catch (Exception e) { Debug.LogWarning("[MTG Fabric] Lobby deck: " + e.Message); }
        }

        /// <summary>A place for a whole card, with a real card's round corners (the pictures have white ones).</summary>
        static RawImage CardPlace(Transform parent, string name, float width, out Image place)
        {
            place = Ui.Panel(parent, name, Flat.Field, false);
            Ui.RoundCorners(place, width);
            var picture = Ui.Rect(place.transform, "Picture").gameObject.AddComponent<RawImage>();
            picture.raycastTarget = false;
            picture.enabled = false;
            picture.uvRect = new Rect(0.012f, 0.009f, 0.976f, 0.982f); // without the last sliver of white
            Ui.Stretch(picture.rectTransform);
            return picture;
        }

        /// <summary>Puts a card's picture in place when it arrives, unless the place shows something else by then.</summary>
        static void Card(RawImage view, DeckModel.Entry card, Func<string> now = null)
        {
            if (card == null) return;
            string then = now?.Invoke();
            Standin.Load(view, Standin.Kind.Card, card.Name, card.Printing, () => now?.Invoke() == then);
        }

        /// <summary>One seat's banner: who sits there, their deck, and a foot that says how far they are. The art is dim until they are ready.</summary>
        void Seat(LobbySeat s, float width, bool host)
        {
            string state = CommanderLobbyStyle.StateOf(s);
            bool person = state == "player", me = s.seat == shown.you, taken = person || state == "ai";
            // The outline: ivory is you, everyone else a quiet one.
            var frame = Flat.Panel(seats, "Seat " + s.seat, me ? Flat.Ivory : taken ? Outline : Flat.Raised, raycast: true);
            var banner = Flat.Panel(frame, "Banner", taken ? Flat.PanelColor : Flat.Side);
            float edge = me ? 3 : 2;
            Ui.Stretch(banner, edge, edge, edge, edge);
            if (!taken) { EmptySeat(banner, s, state, host); return; }

            bool ready = CommanderLobbyStyle.IsReady(s);
            string face = !string.IsNullOrEmpty(s.commander) ? s.commander : s.boss ? BossArt : NoDeckArt;
            var look = person ? s.profile : new PlayerProfile { border = ProfileLook.Steel };
            if (s.boss) look.banner = new PlayerProfile.CardArt { card = BossHome };
            PlayerBanner.Head(banner, look, CommanderLobbyStyle.DisplayLabel(s.name, "Player " + s.seat),
                s.boss ? "The boss" : !me && s.seat == shown.host ? "Host" : "", face, width - 2 * edge, ready || !person);

            string news = CommanderLobbyStyle.SeatNews(s);
            const float row = PlayerBanner.HeadHeight;
            if (!s.boss && !string.IsNullOrEmpty(s.deckName)) // the boss's deck is a file of ours, not something to read
            {
                var card = CardPlace(banner, "Commander card", 64, out var place);
                Flat.At(place, 24, row, 64, 89);
                bool known = !string.IsNullOrEmpty(s.commander);
                place.gameObject.SetActive(known);
                if (known) Card(card, new DeckModel.Entry { Name = s.commander });
                float x = known ? 104 : 24;
                var deck = Flat.Line(banner, CommanderLobbyStyle.DisplayLabel(DeckLibrary.SpokenName(s.deckName)), 24, Flat.Ivory, TextAlignmentOptions.BottomLeft, "Deck");
                deck.fontStyle = FontStyles.Bold;
                Flat.Across(deck, row + 10, 34, x, 14);
                // A computer's foot holds the host's buttons, so news about its deck goes here.
                string details = !person && news.Length > 0 ? news : s.bracket > 0 ? "Bracket " + s.bracket : "";
                Flat.Across(Flat.Line(banner, details, 22, !person && s.deckState == "problem" ? Flat.Problem : Flat.Dim, name: "Bracket"), row + 46, 32, x, 14);
            }

            // Words and a mark, no fill: only things you can press look like buttons. Not ready is said by the dimmed art.
            if (person && news.Length > 0)
            {
                var label = Flat.Line(banner, news, 26, ready ? Flat.Jade : s.deckState == "problem" ? Flat.Problem : Flat.Dim, TextAlignmentOptions.Center, "State");
                label.fontStyle = FontStyles.Bold;
                Flat.AcrossBottom(label, 10, 48, 8, 8);
                if (ready) Flat.Tick(label, Flat.Jade);
            }
            if (host && session.LobbyV2 && !me && !s.boss) HostButtons(frame, banner, s, person);
        }

        /// <summary>What the host can do with a taken seat, along its foot. A person's button shows on hover and asks twice.</summary>
        void HostButtons(RectTransform frame, RectTransform banner, LobbySeat s, bool person)
        {
            int seat = s.seat;
            string name = CommanderLobbyStyle.DisplayLabel(s.name, "this player");
            Button remove = null;
            remove = Flat.Quiet(banner, person && removing == seat ? "Click again to remove" : "Remove", () =>
            {
                if (person && removing != seat)
                {
                    removing = seat;
                    Ui.SetLabel(remove, "Click again to remove");
                    return;
                }
                removing = 0;
                session?.SendLobbySeat(seat, "open");
            }, "Remove " + name);
            if (person)
            {
                Flat.AcrossBottom(remove, 12, 46, 14, 14);
                var hover = frame.gameObject.AddComponent<ShowOnHover>();
                hover.Target = remove.gameObject;
                hover.Left = () => { removing = 0; Ui.SetLabel(remove, "Remove"); };
                remove.gameObject.SetActive(removing == seat);
                return;
            }
            var change = Flat.Quiet(banner, "Change deck", () => OpenDecks(seat), "Computer deck " + seat);
            Half(change, 0, 0.56f);
            Half(remove, 0.56f, 1);
        }

        static void Half(Button b, float from, float to)
        {
            var rt = Flat.AcrossBottom(b, 12, 46);
            rt.anchorMin = new Vector2(from, 0);
            rt.anchorMax = new Vector2(to, 0);
            rt.offsetMin = new Vector2(from == 0 ? 14 : 5, 12);
            rt.offsetMax = new Vector2(to == 1 ? -14 : -5, 58);
            b.GetComponentInChildren<TextMeshProUGUI>().fontSize = 21;
        }

        void EmptySeat(RectTransform banner, LobbySeat s, string state, bool host)
        {
            bool open = state == "open";
            int seat = s.seat;
            bool mine = host && session.LobbyV2 && !s.boss; // the host's to fill
            PlayerBanner.EmptyMark(banner, new Vector2(0, -230), open);
            Flat.Across(Flat.Title(banner, open ? "Open seat" : "Closed", 34, TextAlignmentOptions.Center), 392, 50, 12, 12);
            Flat.Rule(banner, 472, 260);
            if (!mine) return;
            if (open)
            {
                Button ask = null;
                ask = Flat.Quiet(banner, friends.Book.People.Count > 0 ? "Invite a friend" : "Copy invite link", () => OpenInvite(ask), "Invite to seat " + seat);
                Flat.AcrossBottom(ask, 134, 58, 24, 24);
            }
            if (decks.Count > 0)
                Flat.AcrossBottom(Flat.Quiet(banner, "Add computer", () => OpenDecks(seat), "Add computer " + seat), 68, 58, 24, 24);
            var toggle = Flat.Quiet(banner, open ? "Close seat" : "Open seat",
                () => session?.SendLobbySeat(seat, open ? "closed" : "open"), (open ? "Close seat " : "Open seat ") + seat);
            if (open) toggle.GetComponent<Image>().color = Color.clear; // rarely wanted: it stays in the background
            Flat.AcrossBottom(toggle, 12, 48, 24, 24);
        }

        // ---- Picking a deck --------------------------------------------------------------------------------------

        /// <summary>The friends list, the deck list or Personalize is open.</summary>
        public bool OverlayOpen => root.gameObject.activeInHierarchy && (inviting != null || profile != null || chooser != null);

        /// <summary>Closes the friends list, the deck list or Personalize (Esc). False if neither was open.</summary>
        public bool CloseOverlay()
        {
            if (inviting != null) { inviting.Close(); return true; }
            if (profile != null) { profile.Close(); return true; }
            if (chooser == null) return false;
            CloseDecks();
            return true;
        }

        void OpenProfile()
        {
            if (session == null || profile != null) return;
            string Commander(string file)
            {
                try { return file == null ? null : DeckModel.Load(file).Commanders.FirstOrDefault()?.Name; }
                catch (Exception) { return null; } // a deck that can't be read has no picture to offer
            }
            profile = new PersonalizeScreen(root, Commander(myDeck), decks.Select(Commander),
                () => session?.SendLobbyProfile(MyProfile.Load(), MyProfile.Name), () => profile = null);
        }

        void CloseDecks()
        {
            if (chooser == null) return;
            chooser.gameObject.SetActive(false);
            UnityEngine.Object.Destroy(chooser.gameObject);
            chooser = null;
        }

        /// <summary>Your decks, over the seats (the chat stays). For seat 0 you pick your own, otherwise the computer's.</summary>
        void OpenDecks(int computerSeat)
        {
            CloseDecks();
            decks = MyDecks();
            chooser = Flat.Textured(Ui.Panel(left, "Deck chooser", Flat.Side), Flat.Side).rectTransform;
            Ui.Stretch(chooser);
            Flat.Across(Flat.Title(chooser, computerSeat > 0 ? "The computer's deck" : "Your deck", 56), 34, 80, Margin, 240);
            var back = Flat.Quiet(chooser, "Back", CloseDecks, "Close decks");
            var brt = (RectTransform)back.transform;
            brt.anchorMin = brt.anchorMax = brt.pivot = Vector2.one;
            brt.sizeDelta = new Vector2(150, 54);
            brt.anchoredPosition = new Vector2(-40, -54);

            var content = Ui.ScrollList(chooser, "Decks", out var scroll);
            Ui.Stretch((RectTransform)scroll.transform, Margin - 8, 32, 32, BannerTop);
            UnityEngine.Object.DestroyImmediate(content.GetComponent<VerticalLayoutGroup>());
            var grid = content.gameObject.AddComponent<GridLayoutGroup>();
            grid.cellSize = new Vector2(212, 380);
            grid.spacing = new Vector2(20, 24);
            grid.padding = new RectOffset(8, 8, 8, 16);
            foreach (string file in decks) DeckTile(content, file, computerSeat);
        }

        void DeckTile(RectTransform parent, string file, int computerSeat)
        {
            DeckModel model;
            try { model = DeckModel.Load(file); } catch { return; }
            bool current = computerSeat == 0 && file == myDeck;
            var tile = Ui.Rect(parent, "Deck " + model.Name);
            var hit = tile.gameObject.AddComponent<Image>();
            hit.color = current ? Flat.Ivory : Color.clear; // the outline of the one you have
            var face = Ui.Panel(tile, "Face", Flat.Side, false).rectTransform;
            Ui.Stretch(face, 4, 4, 4, 4);
            var card = CardPlace(face, "Card", 196, out var place);
            Flat.At(place, 4, 4, 196, 273);
            Card(card, model.Commanders.FirstOrDefault());
            var name = Flat.Line(face, CommanderLobbyStyle.DisplayLabel(model.Title, "Unnamed deck"), 22, Flat.Ivory, name: "Name");
            name.fontStyle = FontStyles.Bold;
            name.textWrappingMode = TextWrappingModes.Normal;
            Flat.Across(name, 282, 58, 6, 6);
            Flat.Across(Flat.Line(face, (current ? "Picked, bracket " : "Bracket ") + CommanderBracket.Estimate(model).level, 20,
                current ? Flat.Ivory : Flat.Dim, name: "Bracket"), 340, 28, 6, 6);
            Juice.HoverGrow(tile.gameObject, 1.03f);
            Ui.Clickable(tile.gameObject, () =>
            {
                CloseDecks();
                Sfx.Play("confirm");
                if (computerSeat > 0) SendComputer(computerSeat, file);
                else if (file != myDeck)
                {
                    myDeck = file;
                    PlayerPrefs.SetString("MyDeck", file);
                    SendDeck(file); // the engine marks you not ready again: a new deck, a new "ready"
                    ShowMyDeck();
                }
            });
        }

        void SendComputer(int seat, string file)
        {
            try
            {
                string text = System.IO.File.ReadAllText(file);
                var model = DeckModel.Parse(System.IO.Path.GetFileNameWithoutExtension(file), text);
                session?.SendLobbyComputer(seat, text, model.Name, model.Commanders.FirstOrDefault()?.Name, CommanderBracket.Estimate(model).level);
            }
            catch (Exception e) { Debug.LogWarning("[MTG Fabric] Computer's deck: " + e.Message); }
        }

        void SendDeck(string file)
        {
            session?.ClearLocalLobbyBackdrop();
            var slots = CommanderLobbyStyle.AppliesTo(shown?.mode) ? CommanderDeckBackdrop.Local : null;
            bool sameHostSlot = slots?.TakeInitialHostSlot(session, file) == true;
            var initialRevision = session?.LocalHostSleeveRevision;
            if (session != null)
            {
                session.LocalHostSleeveRevision = null;
                if (slots == null) session.LocalHostDeckSlot = null;
            }
            try
            {
                var snapshot = CommanderDeckBackdrop.FileRevision.Read(file);
                bool sameHostRevision = sameHostSlot && snapshot.SamePhysicalRevision(initialRevision);
                var model = DeckModel.Parse(snapshot.Name, snapshot.Text);
                string commander = model.Commanders.FirstOrDefault()?.Name;
                int bracket = CommanderBracket.Estimate(model).level;
                double beforeSend = Latency.Clock;
                var publicStyle = session?.Hello?.seatCosmeticsV1 == true ? PublicCosmeticSelection.Read(file, snapshot) : null;
                bool sent = session?.SendLobbyDeck(snapshot.Text, model.Name, commander, bracket, publicStyle) == true;
                if (sent) slots?.BindVerifiedLobby(session, shown, file, snapshot, sent, beforeSend,
                    sameHostSlot, sameHostRevision);
            }
            catch (Exception e) { Debug.LogWarning("[MTG Fabric] Lobby deck: " + e.Message); }
        }

    }

    /// <summary>Shows something only while the mouse is over this (its children included).</summary>
    sealed class ShowOnHover : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
    {
        public GameObject Target;
        public Action Left;
        public void OnPointerEnter(PointerEventData e) => Target.SetActive(true);
        public void OnPointerExit(PointerEventData e) { Target.SetActive(false); Left?.Invoke(); }
    }
}
