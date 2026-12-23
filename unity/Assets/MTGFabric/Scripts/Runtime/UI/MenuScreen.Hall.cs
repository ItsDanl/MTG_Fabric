using System;
using System.Collections.Generic;
using System.Linq;
using MTGFabric.Engine;
using MTGFabric.Game;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace MTGFabric.UI
{
    /// <summary>The two first pages (Singleplayer or Multiplayer, then what to play), and the rail at the left that every page shares.</summary>
    public sealed partial class MenuScreen
    {
        /// <summary>Where a page may start, right of the rail.</summary>
        const float RailWidth = 388, SlabLeft = 900, SlabWidth = 960, SlabHeight = 940, Pad = 48;

        readonly PlayMenuSelection mode = new PlayMenuSelection();
        readonly Dictionary<PlayKind, Button> modeCards = new Dictionary<PlayKind, Button>();
        MenuHall hall;
        RectTransform rail, startPage, hallPage;
        Button singleAudience, multiAudience, hallBack, setupBack, campaignBack, standardBack;

        // ---- Placing things ----

        /// <summary>Places something by its top left corner, in units from its parent's.</summary>
        static RectTransform Put(Component c, float x, float y, float w, float h)
        {
            var rt = (RectTransform)c.transform;
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0, 1);
            rt.anchoredPosition = new Vector2(x, -y);
            rt.sizeDelta = new Vector2(w, h);
            return rt;
        }

        static TextMeshProUGUI Say(Transform parent, string text, float size, Color color, float x, float y, float w, float h,
            TextAlignmentOptions align = TextAlignmentOptions.MidlineLeft, string name = "Text")
        {
            var t = Flat.Line(parent, text, size, color, align, name);
            Put(t, x, y, w, h);
            return t;
        }

        static TextMeshProUGUI Head(Transform parent, string text, float size, float x, float y, float w, float h, string name = "Heading")
        {
            var t = Flat.Title(parent, text, size, TextAlignmentOptions.MidlineLeft, name);
            Put(t, x, y, w, h);
            return t;
        }

        /// <summary>The dark stone a page is laid out on. A page of its own is set in the doors' marble; a small bar isn't.</summary>
        internal static RectTransform Slab(RectTransform page, string name, bool framed = true)
        {
            var edge = Ui.Panel(page, name, Theme.Hex("#46524D"));
            var shadow = Ui.Glow(edge.rectTransform, new Color(0, 0, 0, .7f), framed ? 40 : 22, new Vector2(0, -10));
            shadow.raycastTarget = false;
            var body = Flat.Textured(Ui.Panel(edge.transform, "Stone", Color.white, false), Flat.PanelColor);
            Ui.Stretch(body.rectTransform, 1, 1, 1, 1);
            if (framed) Marble(edge.transform);
            return edge.rectTransform;
        }

        /// <summary>The hall's marble round a panel. Every box that opens over the game has it.</summary>
        internal static void Marble(Transform panel, float rim = 16)
        {
            var marble = Craft.Picture("Menu/frame", .031f);
            if (marble == null) return;
            var frame = Ui.Panel(panel, "Marble", Color.white, false);
            frame.sprite = marble;
            frame.type = Image.Type.Sliced;
            frame.fillCenter = false;
            frame.pixelsPerUnitMultiplier = marble.border.x / rim;
            frame.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
            Ui.Stretch(frame.rectTransform, 1 - rim, 1 - rim, 1 - rim, 1 - rim); // around the panel, not over it
        }

        /// <summary>A slab beside the close-up gate, at the same place for every way to play.</summary>
        RectTransform GateSlab(RectTransform page, string title, out Button back)
        {
            var slab = Slab(page, "Slab");
            slab.anchorMin = slab.anchorMax = slab.pivot = new Vector2(0, .5f);
            slab.sizeDelta = new Vector2(SlabWidth, SlabHeight);
            hall.KeepBesideGate(slab, SlabLeft);
            Head(slab, title, 46, Pad, 34, SlabWidth - 2 * Pad, 64, "Mode title");
            Flat.Rule(slab, 118, SlabWidth - 2 * Pad);
            Say(slab, "", 24, Flat.Dim, SlabWidth - Pad - 300, 44, 300, 48, TextAlignmentOptions.MidlineRight, "Audience chosen");
            back = Flat.Quiet(slab, "Back", () => ShowPage(hallPage), "Back to modes");
            Put(back, Pad, SlabHeight - 100, 150, 60);
            return slab;
        }

        /// <summary>The page's one main button: always the same corner.</summary>
        static Button SlabMain(RectTransform slab, string label, Action onClick, string name)
        {
            var b = Flat.Main(slab, label, () => onClick(), name);
            b.GetComponentInChildren<TextMeshProUGUI>().fontSize = 32;
            Put(b, SlabWidth - Pad - 320, SlabHeight - 110, 320, 76);
            return b;
        }

        /// <summary>A few choices side by side, one of them chosen.</summary>
        static RectTransform Tray(Transform parent, string name, float x, float y, float w, float h, IList<string> labels, int chosen,
            Action<int> pick, IList<string> names = null, IList<string> tips = null)
        {
            var row = Ui.Rect(parent, name);
            Put(row, x, y, w, h);
            Ui.HRow(row, 6, 0, TextAnchor.MiddleLeft, true);
            for (int i = 0; i < labels.Count; i++)
            {
                int index = i;
                var b = Ui.Button(row, labels[i], () => pick(index), 22, names != null ? names[i] : "Button " + labels[i]);
                Craft.Chosen(b, i == chosen);
                if (b.TryGetComponent<ButtonJuice>(out var juice)) juice.Grow = 1;
                Ui.GetOrAdd<ChosenMark>(b.gameObject).On = i == chosen;
                if (tips != null && tips[i] != null) Tooltip.Attach(b.GetComponent<Image>(), tips[i]);
            }
            return row;
        }

        // ---- The rail ----

        RectTransform profileBlock;
        WovenBanner banner;
        Button updateReady;
        PersonalizeScreen personalize;
        bool personalizeWasTyping;

        void BuildRail()
        {
            rail = Ui.Rect(root, "Nav");
            Ui.Anchor(rail, 0, 0, 0, 1);
            rail.offsetMax = new Vector2(RailWidth, 0);

            banner = WovenBanner.Create(rail);
            if (!banner.Ready) Head(rail, "MTG Fabric", 34, WovenBanner.Left, 50, 240, 60, "Title");
            NavTab("Play", 3.80f, .62f, () => ShowPage(startPage));
            NavTab("Decks", 4.46f, .74f, () => ShowPage(decksPage));
            NavTab("Settings", 5.12f, .92f, () => ShowPage(settingsPage));

            updateReady = Flat.Quiet(rail, "Update ready", () => { ShowPage(settingsPage); settings.OpenTab(SettingsPage.System); }, "Update ready");
            updateReady.GetComponentInChildren<TextMeshProUGUI>().fontSize = 21;
            Put(updateReady, WovenBanner.Left + 47, WovenBanner.Top + 580, 180, 48);
            banner.Hang((RectTransform)updateReady.transform, new Vector2(WovenBanner.Wide / 2, 6.0f));
            updateReady.gameObject.SetActive(false);

            profileBlock = Ui.Rect(rail, "Your profile");
            Put(profileBlock, WovenBanner.Left + 24, WovenBanner.Top + 638, 226, 212);
            banner.Hang(profileBlock, new Vector2(WovenBanner.Wide / 2, 7.2f));
            FpsCounter.SetMenuRail(rail);
        }

        /// <param name="y">Where the word's middle lies on the banner, in its units.</param>
        /// <param name="half">Half the room the word takes; its marks stand beyond it.</param>
        void NavTab(string label, float y, float half, Action open)
        {
            var b = Craft.Tab(rail, label, 30, open, "Nav " + label);
            Put(b, WovenBanner.Left + 26, WovenBanner.Top + y * WovenBanner.Unit - 32, WovenBanner.Wide * WovenBanner.Unit - 52, 64);
            var word = BannerWord.Create(banner, b.gameObject, label, y, half);
            if (word.Ready)
            {
                // The word is in the cloth: the button only listens.
                b.GetComponentInChildren<TextMeshProUGUI>().alpha = 0;
                UnityEngine.Object.Destroy(b.GetComponent<TabLook>());
                if (b.TryGetComponent<ButtonJuice>(out var juice)) UnityEngine.Object.Destroy(juice);
            }
            navButtons[label] = b;
        }

        static void SetTab(Button tab, bool on)
        {
            if (tab.TryGetComponent<BannerWord>(out var word) && word.Ready) word.On = on;
            else Craft.SetTab(tab, on);
        }

        /// <summary>Your picture and name; click to change how others see you.</summary>
        void DrawProfile()
        {
            Ui.Clear(profileBlock);
            var hit = Ui.Panel(profileBlock, "Nav Personalize", Color.clear);
            Ui.Stretch(hit.rectTransform);
            Ui.Clickable(hit.gameObject, OpenPersonalize);
            Juice.HoverGrow(hit.gameObject, 1.03f);
            var profile = MyProfile.Load();
            var face = Ui.Rect(hit.transform, "Face");
            Ui.Anchor(face, 0, 1, 1, 1);
            face.offsetMin = new Vector2(0, -160);
            string card = profile.picture?.card;
            PlayerBanner.Portrait(face, string.IsNullOrEmpty(card) ? CommanderOf(myDeck) : card, profile.border, 106, new Vector2(0, -80));
            string name = MyProfile.Name;
            var who = Flat.Line(hit.transform, name.Length > 0 ? name : "Your name", 27, name.Length > 0 ? Flat.Ivory : Flat.Dim, TextAlignmentOptions.Center, "Name");
            if (Theme.Woven != null) who.font = Theme.Woven;
            who.enableAutoSizing = true;
            who.fontSizeMin = 18;
            who.fontSizeMax = 27;
            Ui.Anchor(who.rectTransform, 0, 0, 1, 0);
            who.rectTransform.offsetMin = new Vector2(4, 6);
            who.rectTransform.offsetMax = new Vector2(-4, 48);
        }

        string CommanderOf(string deck)
        {
            try { return deck == null ? null : Model(deck).Commanders.FirstOrDefault()?.Name; }
            catch (Exception) { return null; } // a deck that can't be read has no picture to offer
        }

        void OpenPersonalize()
        {
            if (personalize != null) return;
            personalizeWasTyping = false;
            personalize = new PersonalizeScreen(root, CommanderOf(myDeck), decks.Select(CommanderOf), DrawProfile, () => { personalize = null; DrawProfile(); });
        }

        // ---- The doors ----

        void BuildHall()
        {
            hall = MenuHall.Create(root);
            startPage = DoorPage("Start page", MenuHall.Single, MenuHall.Multi);
            singleAudience = Door(MenuHall.Single, () => ChooseAudience(PlayAudience.SinglePlayer), "Audience Single Player");
            multiAudience = Door(MenuHall.Multi, () => ChooseAudience(PlayAudience.Multiplayer), "Audience Multiplayer");
            Link(singleAudience, null, null, null, multiAudience);
            Link(multiAudience, null, null, singleAudience, null);
            BuildRejoin();
            var kinds = new[] { (PlayKind.Commander, "Mode Commander"), (PlayKind.Overlord, "Mode Eldrazi Overlord"), (PlayKind.Campaign, "Mode Campaign") };
            hallPage = DoorPage("Play page hall", kinds.Select(k => MenuHall.Door(k.Item1)).ToArray());
            foreach (var (kind, name) in kinds) modeCards[kind] = Door(MenuHall.Door(kind), () => OpenMode(kind), name);
        }

        RectTransform DoorPage(string name, params string[] doors)
        {
            var page = Ui.Stretch(Ui.Rect(root, name));
            page.gameObject.SetActive(false);
            var shown = page.gameObject.AddComponent<HallPage>();
            shown.Hall = hall;
            shown.Doors = doors;
            return page;
        }

        /// <summary>The whole door is its button; its name is cut into the stone of the picture.</summary>
        Button Door(string door, Action open, string name)
        {
            var b = Ui.Button(hall.Spot(door), "", () => open(), 25, name);
            var face = b.GetComponent<Image>();
            face.sprite = null;
            face.color = Color.clear;
            b.transition = Selectable.Transition.None;
            UnityEngine.Object.Destroy(b.GetComponent<ButtonJuice>()); // stone doesn't wobble
            Ui.Stretch((RectTransform)b.transform);
            var gate = b.gameObject.AddComponent<GateButton>();
            gate.Hall = hall;
            gate.Door = door;
            return b;
        }

        /// <summary>The doors stand in the hall, not in the page: both show and hide together.</summary>
        sealed class HallPage : MonoBehaviour
        {
            public MenuHall Hall;
            public string[] Doors;
            void OnEnable() => Set(true);
            void OnDisable() => Set(false);
            void Set(bool on)
            {
                if (Hall == null) return;
                foreach (string door in Doors) Hall.Spot(door).gameObject.SetActive(on);
            }
        }

        static string AudienceName(bool multiplayer) => multiplayer ? "Multiplayer" : "Singleplayer";

        void ChooseAudience(PlayAudience audience)
        {
            if (!startPage.gameObject.activeInHierarchy) return;
            mode.ChooseAudience(audience);
            ShowPage(hallPage);
        }

        /// <summary>Esc on a page about playing: one step back. False where there is nothing to go back to.</summary>
        public bool StepBack()
        {
            if (!root.gameObject.activeInHierarchy) return false;
            if (hallPage.gameObject.activeSelf) { ShowPage(startPage); return true; }
            if (playPage.gameObject.activeSelf || campaignPage.gameObject.activeSelf || standardPage != null && standardPage.gameObject.activeSelf)
            {
                ShowPage(hallPage);
                return true;
            }
            return false;
        }

        RectTransform hallFoot;
        TMP_InputField inviteField;
        Button joinButton;
        TextMeshProUGUI joinStatus;

        /// <summary>Under the three doors: the way back, who you play with, and what else there is to do there.</summary>
        void RefreshHall()
        {
            string link = inviteField != null ? inviteField.text : "";
            if (hallFoot != null) { hallFoot.gameObject.SetActive(false); UnityEngine.Object.Destroy(hallFoot.gameObject); }
            modeCards.Remove(PlayKind.Standard);
            modeCards.Remove(PlayKind.Test);
            joinButton = null;
            inviteField = null;
            joinStatus = null;

            hallFoot = Slab(hallPage, "Ways to play", framed: false);
            Marble(hallFoot, 11);
            hallFoot.anchorMin = hallFoot.anchorMax = hallFoot.pivot = new Vector2(.5f, 0);
            float x = 14;
            RectTransform Next(Component c, float width, float gap = 14)
            {
                var rt = Put(c, x, 14, width, 56);
                x += width + gap;
                return rt;
            }
            hallBack = Flat.Quiet(hallFoot, "Back", () => ShowPage(startPage), "Back to start");
            Next(hallBack, 130, 28);
            var chosen = Say(hallFoot, AudienceName(mode.WithFriends), 30, Flat.Ivory, 0, 0, 10, 10, name: "Audience chosen");
            chosen.fontStyle = FontStyles.Bold;
            Next(chosen, Mathf.Ceil(chosen.preferredWidth), 32);

            var extras = new List<Button>();
            if (mode.WithFriends)
            {
                inviteField = Input(hallFoot, "Paste an invite link", false);
                inviteField.name = "Invite link";
                inviteField.textComponent.fontSize = ((TextMeshProUGUI)inviteField.placeholder).fontSize = 22;
                Next(inviteField, 400);
                joinButton = Flat.Quiet(hallFoot, "Join", Join, "Join game");
                Next(joinButton, 120);
                var help = Flat.Quiet(hallFoot, "How to connect", () => OnlineHelp.Show(canvasRoot), "How to connect");
                help.GetComponentInChildren<TextMeshProUGUI>().fontSize = 22;
                Next(help, 200);
                joinStatus = Say(hallFoot, "", 20, Flat.Problem, 14, 74, 10, 30, name: "Status");
                inviteField.text = link;
                inviteField.onValueChanged.AddListener(_ => JoinProblem(""));
                extras.Add(joinButton);
                extras.Add(help);
            }
            else
            {
                void Extra(PlayKind kind, string label, string name, float width)
                {
                    if (!PlayMenuSelection.Offered(mode.Audience, kind, OffersStandard(), Preferences.DevMode)) return;
                    var b = Flat.Quiet(hallFoot, label, () => OpenMode(kind), name);
                    b.GetComponentInChildren<TextMeshProUGUI>().fontSize = 22;
                    Next(b, width);
                    modeCards[kind] = b;
                    extras.Add(b);
                }
                Extra(PlayKind.Standard, "Standard vs AI", "Open Standard vs AI", 190);
                Extra(PlayKind.Test, "Test table", "Mode Test Table", 150);
            }
            if (extras.Count == 0) x -= 4;
            hallFoot.sizeDelta = new Vector2(x, 84);
            hallFoot.anchoredPosition = new Vector2(0, Flat.ScreenEdge);
            hall.KeepUnderMiddle(hallFoot);
            hall.ShowOnArrival(hallFoot);
            JoinProblem("");

            Button commander = modeCards[PlayKind.Commander], overlordGate = modeCards[PlayKind.Overlord], campaign = modeCards[PlayKind.Campaign];
            Link(commander, null, hallBack, null, overlordGate);
            Link(overlordGate, null, extras.FirstOrDefault() ?? hallBack, commander, campaign);
            Link(campaign, null, extras.LastOrDefault() ?? hallBack, overlordGate, null);
            var row = new List<Button> { hallBack };
            row.AddRange(extras);
            for (int i = 0; i < row.Count; i++)
                Link(row[i], i == 0 ? commander : i == row.Count - 1 ? campaign : overlordGate, null, i > 0 ? row[i - 1] : null, i + 1 < row.Count ? row[i + 1] : null);
            FocusModeControl(InitialPlayFocus(hallPage));
        }

        /// <summary>Join can be pressed once there is a link; what is wrong with it stands under it.</summary>
        void JoinProblem(string problem)
        {
            if (joinButton == null) return;
            bool link = inviteField.text.Trim().Length > 0;
            joinButton.interactable = link;
            Craft.Paint(joinButton, link ? Craft.Kind.Main : Craft.Kind.Quiet).GetComponentInChildren<TextMeshProUGUI>().color = link ? Flat.OnJade : Flat.Dim;
            joinStatus.text = problem;
            joinStatus.rectTransform.sizeDelta = new Vector2(hallFoot.sizeDelta.x - 28, 30);
            hallFoot.sizeDelta = new Vector2(hallFoot.sizeDelta.x, problem.Length > 0 ? 112 : 84);
        }

        static string SelectedName()
        {
            var es = EventSystem.current;
            return es == null || es.currentSelectedGameObject == null ? null : es.currentSelectedGameObject.name;
        }

        Button wantFocus; // couldn't take the focus yet: it gets it as soon as it can

        void FocusModeControl(Button b)
        {
            wantFocus = b;
            GiveFocus();
        }

        void GiveFocus()
        {
            if (wantFocus == null || EventSystem.current == null || !wantFocus.isActiveAndEnabled || !wantFocus.IsInteractable()) return;
            EventSystem.current.SetSelectedGameObject(wantFocus.gameObject);
            wantFocus = null;
        }

        void OpenMode(PlayKind key)
        {
            if (!hallPage.gameObject.activeInHierarchy) return;
            if (!mode.Choose(key, key == PlayKind.Standard && OffersStandard(), Preferences.DevMode))
            {
                RefreshHall();
                return;
            }
            if (key == PlayKind.Standard) { OpenStandard(); return; }
            if (key == PlayKind.Campaign)
            {
                ShowPage(campaignPage);
                var primary = InitialPlayFocus(campaignPage);
                FocusModeControl(primary);
                Canvas.ForceUpdateCanvases();
                RevealPlayFocus(primary);
                return;
            }
            ShowPage(playPage);
            Redraw();
            FocusModeControl(InitialPlayFocus(playPage));
        }

        // ------------------------------------------------------------------
        //  Rejoin: a game you left (or that a crash closed) is still going
        // ------------------------------------------------------------------

        /// <summary>Set by the app: the game you can rejoin (the saved seat), or null.</summary>
        public Func<RejoinTicket> SavedGame;
        /// <summary>Set by the app: take the saved seat back.</summary>
        public Action Rejoin;
        /// <summary>Set by the app: give the saved game up (a game this PC runs is stopped).</summary>
        public Action ForgetGame;
        RectTransform rejoinBox;
        TextMeshProUGUI rejoinLine;
        Button forgetButton;
        bool forgetAsked;

        /// <summary>Over the doors, in the same marble as every box: what the game is, Rejoin, and Forget (asks once).</summary>
        void BuildRejoin()
        {
            var frame = Ui.Panel(startPage, "Rejoin", Theme.Hex("#46524D"));
            rejoinBox = frame.rectTransform;
            rejoinBox.anchorMin = rejoinBox.anchorMax = new Vector2(.5f, 1);
            rejoinBox.pivot = new Vector2(.5f, 1);
            rejoinBox.anchoredPosition = new Vector2((RailWidth - 40) / 2, -Flat.ScreenEdge);
            rejoinBox.sizeDelta = new Vector2(860, 84);
            hall.KeepUnderMiddle(rejoinBox);
            var body = Flat.Textured(Ui.Panel(rejoinBox, "Stone", Color.white, false), Flat.PanelColor);
            Ui.Stretch(body.rectTransform, 1, 1, 1, 1);
            Marble(rejoinBox, 11);
            Head(rejoinBox, "Game in progress", 25, 28, 12, 400, 34);
            rejoinLine = Say(rejoinBox, "", 20, Flat.Dim, 28, 44, 440, 28, name: "What");
            forgetButton = Flat.Quiet(rejoinBox, "Abandon", () =>
            {
                // The first click asks (the game you left ends for you), the second forgets it.
                if (!forgetAsked) { AskForget(true); return; }
                ForgetGame?.Invoke();
                RefreshRejoinBox();
            }, "Forget game");
            Put(forgetButton, 480, 15, 160, 54);
            var rejoin = Flat.Main(rejoinBox, "Rejoin", () => Rejoin?.Invoke(), "Rejoin game");
            rejoin.GetComponentInChildren<TextMeshProUGUI>().fontSize = 28;
            Put(rejoin, 654, 12, 188, 60);
            rejoinBox.gameObject.SetActive(false);
        }

        void AskForget(bool asked)
        {
            forgetAsked = asked;
            Ui.SetLabel(forgetButton, asked ? "Sure?" : "Abandon");
            Craft.Paint(forgetButton, asked ? Craft.Kind.Danger : Craft.Kind.Quiet).GetComponentInChildren<TextMeshProUGUI>().fontSize = 21;
        }

        /// <summary>Shows the box while there is a saved game to rejoin.</summary>
        public void RefreshRejoinBox()
        {
            if (rejoinBox == null) return;
            var saved = SavedGame?.Invoke();
            rejoinBox.gameObject.SetActive(saved != null);
            if (saved == null) return;
            rejoinLine.text = saved.Describe() + (saved.LocalEngine ? " · on this PC" : " · at a friend's");
            AskForget(false);
        }

        // ---- Pages ----

        void ShowPage(RectTransform page)
        {
            CloseOverlays();
            hall.Settle();
            wantFocus = null;
            if (page == hallPage || page == startPage)
                foreach (var p in new[] { playPage, campaignPage, standardPage })
                    if (p != null) hall.LetGo((RectTransform)p.Find("Slab"), new Vector2(150, 0));
            if (page != hallPage && hallFoot != null) hall.LetGo(hallFoot, new Vector2(0, -70));
            bool play = page == startPage || page == hallPage || page == playPage || page == campaignPage || page == standardPage;
            foreach (var p in new[] { startPage, hallPage, playPage, decksPage, settingsPage, campaignPage, standardPage })
                if (p != null) p.gameObject.SetActive(p == page);
            string door = mode.WithFriends ? MenuHall.Multi : MenuHall.Single;
            if (page == startPage) hall.Entrance();
            else if (page == hallPage) hall.Enter(door);
            else if (play) hall.StepUp(mode.Mode);
            else hall.Aside();
            if (page == startPage) FocusModeControl(mode.WithFriends ? multiAudience : singleAudience);
            if (page == hallPage) RefreshHall();
            foreach (var slab in new[] { setupSlab, campaignSlab })
                slab.Find("Audience chosen").GetComponent<TextMeshProUGUI>().text = AudienceName(mode.WithFriends);
            foreach (var kv in navButtons)
                SetTab(kv.Value, kv.Key == "Play" ? play : kv.Key == "Decks" ? page == decksPage : page == settingsPage);
            DrawProfile();
            if (page == decksPage) RedrawTiles();
            if (page == settingsPage) settings.Redraw();
            if (page == campaignPage)
            {
                PrepareBoosters?.Invoke();
                DrawCampaign();
            }
        }
    }
}
