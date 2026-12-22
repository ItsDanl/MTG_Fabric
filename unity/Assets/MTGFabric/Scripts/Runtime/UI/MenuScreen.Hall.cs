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
    /// <summary>The first page (three gates, alone or with friends), and the rail at the left that every page shares.</summary>
    public sealed partial class MenuScreen
    {
        /// <summary>Where a page may start, right of the rail.</summary>
        const float RailWidth = 300, SlabLeft = 900, SlabWidth = 960, SlabHeight = 940, Pad = 48;

        readonly PlayMenuSelection mode = new PlayMenuSelection();
        readonly Dictionary<PlayKind, Button> modeCards = new Dictionary<PlayKind, Button>();
        MenuHall hall;
        RectTransform rail, hallPage;
        Button singleAudience, multiAudience, setupBack, campaignBack, standardBack;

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

        /// <summary>The obsidian slab a page is laid out on: solid, with one thin worked edge.</summary>
        internal static RectTransform Slab(RectTransform page, string name)
        {
            var edge = Ui.Panel(page, name, Theme.Hex("#46524D"));
            var body = Flat.Textured(Ui.Panel(edge.transform, "Stone", Color.white, false), Flat.PanelColor);
            Ui.Stretch(body.rectTransform, 1, 1, 1, 2);
            var shadow = Ui.Glow(edge.rectTransform, new Color(0, 0, 0, .55f), 26, new Vector2(0, -8));
            shadow.raycastTarget = false;
            return edge.rectTransform;
        }

        /// <summary>A slab beside the close-up gate, at the same place for every way to play.</summary>
        RectTransform GateSlab(RectTransform page, string title, out Button back)
        {
            var slab = Slab(page, "Slab");
            slab.anchorMin = slab.anchorMax = slab.pivot = new Vector2(0, .5f);
            slab.anchoredPosition = new Vector2(SlabLeft, 0);
            slab.sizeDelta = new Vector2(SlabWidth, SlabHeight);
            Head(slab, title, 46, Pad, 34, SlabWidth - 2 * Pad, 64, "Mode title");
            Flat.Rule(slab, 118, SlabWidth - 2 * Pad);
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
        Button updateReady;
        PersonalizeScreen personalize;

        void BuildRail()
        {
            rail = Ui.Rect(root, "Nav");
            Ui.Anchor(rail, 0, 0, 0, 1);
            rail.offsetMax = new Vector2(RailWidth, 0);

            // The name in carved ivory, on two lines: one picture (Menu/title), cut after its first word.
            var title = Craft.Picture("Menu/title");
            if (title != null)
            {
                const float width = 214, first = width * 347 / 546;
                RawImage Word(string name, float from, float to, float y, float w)
                {
                    var img = Ui.Rect(rail, name).gameObject.AddComponent<RawImage>();
                    img.raycastTarget = false;
                    img.texture = title.texture;
                    img.uvRect = new Rect(from, 0, to - from, 1);
                    Put(img, 40, y, w, w * title.texture.height / (title.texture.width * (to - from)));
                    return img;
                }
                Word("MTG", 0, 349f / 948, 40, first);
                Word("Fabric", 402f / 948, 1, 94, width);
            }
            else Head(rail, "MTG Fabric", 34, 40, 50, 240, 60, "Title");

            NavTab("Play", 230, () => ShowPage(hallPage));
            NavTab("Decks", 300, () => ShowPage(decksPage));
            NavTab("Settings", 370, () => ShowPage(settingsPage));

            updateReady = Flat.Quiet(rail, "Update ready", () => { ShowPage(settingsPage); settings.OpenTab(SettingsPage.System); }, "Update ready");
            updateReady.GetComponentInChildren<TextMeshProUGUI>().fontSize = 21;
            Put(updateReady, 40, 460, 200, 52);
            updateReady.gameObject.SetActive(false);

            profileBlock = Ui.Rect(rail, "Your profile");
            Ui.Anchor(profileBlock, 0, 0, 1, 0);
            profileBlock.offsetMin = new Vector2(24, 56);
            profileBlock.offsetMax = new Vector2(0, 156);
            FpsCounter.SetMenuRail(rail);
        }

        void NavTab(string label, float y, Action open)
        {
            var b = Craft.Tab(rail, label, 30, open, "Nav " + label);
            Put(b, 40, y, 220, 60);
            navButtons[label] = b;
        }

        /// <summary>Your picture and name; click to change how others see you.</summary>
        void DrawProfile()
        {
            Ui.Clear(profileBlock);
            var hit = Ui.Panel(profileBlock, "Personalize", Color.clear);
            Ui.Stretch(hit.rectTransform);
            Ui.Clickable(hit.gameObject, OpenPersonalize);
            Juice.HoverGrow(hit.gameObject, 1.03f);
            var profile = MyProfile.Load();
            var face = Ui.Rect(hit.transform, "Face");
            Ui.Anchor(face, 0, 0, 0, 1);
            face.offsetMax = new Vector2(100, 0);
            string card = profile.picture?.card;
            PlayerBanner.Portrait(face, string.IsNullOrEmpty(card) ? CommanderOf(myDeck) : card, profile.border, 62, new Vector2(0, -50));
            string name = MyProfile.Name;
            var who = Flat.Line(hit.transform, name.Length > 0 ? name : "Your name", 25, name.Length > 0 ? Flat.Ivory : Flat.Dim, TextAlignmentOptions.MidlineLeft, "Name");
            who.enableAutoSizing = true;
            who.fontSizeMin = 18;
            who.fontSizeMax = 25;
            Ui.Stretch(who.rectTransform, 108, 0, 6, 0);
        }

        string CommanderOf(string deck)
        {
            try { return deck == null ? null : Model(deck).Commanders.FirstOrDefault()?.Name; }
            catch (Exception) { return null; } // a deck that can't be read has no picture to offer
        }

        void OpenPersonalize()
        {
            if (personalize != null) return;
            personalize = new PersonalizeScreen(root, CommanderOf(myDeck), decks.Select(CommanderOf), DrawProfile, () => { personalize = null; DrawProfile(); });
        }

        // ---- The gates ----

        void BuildHall()
        {
            hall = MenuHall.Create(root);
            hallPage = Ui.Stretch(Ui.Rect(root, "Play page hall"));
            hallPage.gameObject.AddComponent<HallPage>().Hall = hall;
            Gate(PlayKind.Commander, "Commander", "Mode Commander");
            Gate(PlayKind.Overlord, "Overlord", "Mode Eldrazi Overlord");
            Gate(PlayKind.Campaign, "Campaign", "Mode Campaign");
            BuildRejoin();
        }

        void Gate(PlayKind kind, string label, string name)
        {
            var b = Ui.Button(hall.Spot(kind), label, () => OpenMode(kind), 27, name);
            var face = b.GetComponent<Image>();
            face.sprite = null;
            face.color = Color.clear;
            b.transition = Selectable.Transition.None;
            UnityEngine.Object.Destroy(b.GetComponent<ButtonJuice>()); // a gate is stone: it lights up, it doesn't wobble
            Ui.Stretch((RectTransform)b.transform);
            var words = b.GetComponentInChildren<TextMeshProUGUI>();
            Engrave(words);
            Ui.Anchor(words.rectTransform, .1f, MenuHall.PlateHeight - .035f, .9f, MenuHall.PlateHeight + .035f);
            var gate = b.gameObject.AddComponent<GateButton>();
            gate.Hall = hall;
            gate.Gate = kind;
            modeCards[kind] = b;
        }

        /// <summary>Dark carved words, for the ivory plate on a gate.</summary>
        static void Engrave(TextMeshProUGUI words)
        {
            if (Theme.Display != null) words.font = Theme.Display;
            words.fontStyle = FontStyles.Bold;
            words.color = Theme.Hex("#2A241B");
            words.alignment = TextAlignmentOptions.Center;
            words.textWrappingMode = TextWrappingModes.NoWrap;
            words.overflowMode = TextOverflowModes.Overflow;
        }

        internal static TextMeshProUGUI PlateWords(Transform parent)
        {
            var words = Ui.Text(parent, "", 27, name: "Plate");
            Engrave(words);
            return words;
        }

        /// <summary>The hall page's words live partly in the hall (on the gates): both show and hide together.</summary>
        sealed class HallPage : MonoBehaviour
        {
            public MenuHall Hall;
            void OnEnable() => Set(true);
            void OnDisable() => Set(false);
            void Set(bool on)
            {
                if (Hall == null) return;
                foreach (var gate in MenuHall.Gates) Hall.Spot(gate).gameObject.SetActive(on);
            }
        }

        RectTransform hallFoot;

        /// <summary>Under the gates: alone or with friends, and the smaller ways to play when they are offered.</summary>
        void RefreshHall()
        {
            string kept = SelectedName();
            if (hallFoot != null) { hallFoot.gameObject.SetActive(false); UnityEngine.Object.Destroy(hallFoot.gameObject); }
            hallFoot = Ui.Rect(hallPage, "Ways to play");
            Ui.Anchor(hallFoot, 0, 0, 1, 0);
            hallFoot.offsetMin = new Vector2(RailWidth, 26);
            hallFoot.offsetMax = new Vector2(-40, 86);
            var plate = Slab(hallFoot, "Who");
            plate.anchorMin = plate.anchorMax = plate.pivot = new Vector2(.5f, .5f);
            plate.sizeDelta = new Vector2(472, 68);
            hall.KeepUnderMiddle(plate);
            var tray = Tray(plate, "Audience", 6, 6, 460, 56, new[] { "Solo", "With friends" }, mode.WithFriends ? 1 : 0,
                i => { mode.ChooseAudience(i == 1 ? PlayAudience.Multiplayer : PlayAudience.SinglePlayer); RefreshHall(); },
                new[] { "Audience Single Player", "Audience Multiplayer" });
            foreach (var t in tray.GetComponentsInChildren<TextMeshProUGUI>()) t.fontSize = 25;
            singleAudience = tray.GetChild(0).GetComponent<Button>();
            multiAudience = tray.GetChild(1).GetComponent<Button>();

            float right = 0;
            Button Extra(PlayKind kind, string label, string name, float width)
            {
                modeCards.Remove(kind);
                if (!PlayMenuSelection.Offered(mode.Audience, kind, OffersStandard(), Preferences.DevMode)) return null;
                var b = Flat.Quiet(hallFoot, label, () => OpenMode(kind), name);
                b.GetComponentInChildren<TextMeshProUGUI>().fontSize = 22;
                var rt = (RectTransform)b.transform;
                rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(1, .5f);
                rt.anchoredPosition = new Vector2(-right, 0);
                rt.sizeDelta = new Vector2(width, 52);
                right += width + 12;
                return modeCards[kind] = b;
            }
            var test = Extra(PlayKind.Test, "Test table", "Mode Test Table", 150);
            var standard = Extra(PlayKind.Standard, "Standard vs AI", "Open Standard vs AI", 190);

            Button commander = modeCards[PlayKind.Commander], overlordGate = modeCards[PlayKind.Overlord], campaign = modeCards[PlayKind.Campaign];
            var low = mode.WithFriends ? multiAudience : singleAudience;
            Link(commander, null, low, null, overlordGate);
            Link(overlordGate, null, low, commander, campaign);
            Link(campaign, null, standard ?? test ?? low, overlordGate, null);
            var firstExtra = standard ?? test;
            Link(singleAudience, commander, null, null, multiAudience);
            Link(multiAudience, overlordGate, null, singleAudience, firstExtra);
            if (standard != null) Link(standard, campaign, null, multiAudience, test);
            if (test != null) Link(test, campaign, null, standard ?? multiAudience, null);

            if (kept != null && kept.StartsWith("Audience ", StringComparison.Ordinal)) FocusModeControl(low);
            else FocusModeControl(InitialPlayFocus(hallPage));
        }

        static string SelectedName()
        {
            var es = EventSystem.current;
            return es == null || es.currentSelectedGameObject == null ? null : es.currentSelectedGameObject.name;
        }

        static void FocusModeControl(Button b)
        {
            if (EventSystem.current != null && b != null && b.isActiveAndEnabled && b.IsInteractable())
                EventSystem.current.SetSelectedGameObject(b.gameObject);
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
            hall.StepUp(key);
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

        /// <summary>Over the gates, framed in ivory because it waits for you: what the game is, Rejoin, and Forget (asks once).</summary>
        void BuildRejoin()
        {
            var frame = Ui.Panel(hallPage, "Rejoin", Flat.Ivory);
            rejoinBox = frame.rectTransform;
            rejoinBox.anchorMin = rejoinBox.anchorMax = new Vector2(.5f, 1);
            rejoinBox.pivot = new Vector2(.5f, 1);
            rejoinBox.anchoredPosition = new Vector2((RailWidth - 40) / 2, -14);
            rejoinBox.sizeDelta = new Vector2(860, 84);
            hall.KeepUnderMiddle(rejoinBox);
            var body = Flat.Textured(Ui.Panel(rejoinBox, "Stone", Color.white, false), Flat.PanelColor);
            Ui.Stretch(body.rectTransform, 3, 3, 3, 3);
            Head(rejoinBox, "Game in progress", 25, 28, 12, 400, 34);
            rejoinLine = Say(rejoinBox, "", 20, Flat.Dim, 28, 44, 440, 28, name: "What");
            forgetButton = Flat.Quiet(rejoinBox, "Forget", () =>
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
            Ui.SetLabel(forgetButton, asked ? "Really forget?" : "Forget");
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
            bool play = page == hallPage || page == playPage || page == campaignPage || page == standardPage;
            foreach (var p in new[] { hallPage, playPage, decksPage, settingsPage, campaignPage, standardPage })
                if (p != null) p.gameObject.SetActive(p == page);
            if (page == hallPage) hall.FromAfar();
            else if (!play) hall.Aside();
            else if (page == standardPage) hall.StepUp(PlayKind.Standard);
            if (page == hallPage) RefreshHall();
            foreach (var kv in navButtons)
                Craft.SetTab(kv.Value, kv.Key == "Play" ? play : kv.Key == "Decks" ? page == decksPage : page == settingsPage);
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
