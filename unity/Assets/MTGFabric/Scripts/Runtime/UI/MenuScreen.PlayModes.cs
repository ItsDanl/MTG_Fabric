using System.Collections.Generic;
using MTGFabric.Game;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace MTGFabric.UI
{
    public sealed partial class MenuScreen
    {
        readonly PlayMenuSelection mode = new PlayMenuSelection();
        readonly Dictionary<PlayKind, Button> modeCards = new Dictionary<PlayKind, Button>();
        readonly Dictionary<PlayKind, RectTransform> modeArt = new Dictionary<PlayKind, RectTransform>();
        readonly Dictionary<PlayKind, RectTransform> modeFooters = new Dictionary<PlayKind, RectTransform>();
        readonly Dictionary<PlayKind, TextMeshProUGUI> modeActions = new Dictionary<PlayKind, TextMeshProUGUI>();
        readonly Dictionary<PlayKind, TextMeshProUGUI> modeDescriptions = new Dictionary<PlayKind, TextMeshProUGUI>();
        RectTransform audienceHub, modeHub, soloModeSeal, multiModeSeal;
        Button singleAudience, multiAudience, modeBack, setupBack, campaignBack, standardBack;
        TextMeshProUGUI modeHeading, otherModesHeading, setupTitle;

        void BuildModeHub()
        {
            audienceHub = Ui.Stretch(Ui.Rect(root, "Ways to play"), 320, 0, 40, 0);
            var eyebrow = Ui.Text(audienceHub, "PLAY", 19, Theme.Gold, TextAlignmentOptions.MidlineLeft, "Section");
            eyebrow.characterSpacing = 5;
            Ui.Anchor(eyebrow.rectTransform, .025f, .895f, .975f, .945f);
            var heading = Ui.Text(audienceHub, "Who are you playing with?", 47, Theme.Text, TextAlignmentOptions.MidlineLeft, "Heading");
            if (Theme.Display != null) heading.font = Theme.Display;
            Ui.Anchor(heading.rectTransform, .025f, .789f, .975f, .895f);
            singleAudience = AddAudienceCard(PlayAudience.SinglePlayer, "Single Player",
                "Play against the computer.", .025f, .492f);
            multiAudience = AddAudienceCard(PlayAudience.Multiplayer, "Multiplayer",
                "Host a table or join friends online.", .508f, .975f);
            Link(singleAudience, null, null, null, multiAudience);
            Link(multiAudience, null, null, singleAudience, null);

            modeHub = Ui.Stretch(Ui.Rect(root, "Play modes"), 320, 0, 40, 0);
            modeBack = AddBack(modeHub, "Back to Play", audienceHub);
            Ui.Anchor((RectTransform)modeBack.transform, .025f, .89f, .16f, .953f);
            var backLabel = modeBack.GetComponentInChildren<TextMeshProUGUI>();
            backLabel.text = "‹  Back to Play";
            backLabel.fontSize = 23;
            backLabel.fontStyle = FontStyles.Normal;
            backLabel.alignment = TextAlignmentOptions.MidlineLeft;
            backLabel.color = Theme.Hex("#BAC7D3");
            Ui.Stretch(backLabel.rectTransform);
            var backPlate = modeBack.GetComponent<Image>();
            backPlate.color = Color.clear;
            AddCardFocus(modeBack);
            modeHeading = Ui.Text(modeHub, "", 40, Theme.Text, TextAlignmentOptions.MidlineLeft, "Heading");
            if (Theme.Display != null) modeHeading.font = Theme.Display;
            Ui.Anchor(modeHeading.rectTransform, .077f, .795f, .975f, .885f);
            var audienceMark = Ui.Anchor(Ui.Rect(modeHub, "Audience mark"), .025f, .795f, .070f, .885f);
            soloModeSeal = AddEngraving(audienceMark, PlayKind.Commander, true);
            multiModeSeal = AddEngraving(audienceMark, PlayKind.Campaign, true, true);
            soloModeSeal.localScale = multiModeSeal.localScale = Vector3.one * .40f;

            otherModesHeading = Ui.Text(modeHub, "Other modes", 23, Theme.Hex("#CED4DB"),
                TextAlignmentOptions.MidlineLeft, "Optional modes heading");
            otherModesHeading.fontStyle = FontStyles.Bold;
            Ui.Anchor(otherModesHeading.rectTransform, .025f, .195f, .975f, .253f);
            otherModesHeading.gameObject.SetActive(false);

            AddModeCard(PlayKind.Commander, "Commander", "FREE-FOR-ALL",
                .025f, .57f, .975f, .79f, "Mode Commander");
            AddModeCard(PlayKind.Overlord, "Eldrazi Overlord", "BOSS BATTLE",
                .025f, .328f, .49f, .545f, "Mode Eldrazi Overlord");
            AddModeCard(PlayKind.Campaign, "Campaign", "SAVED ADVENTURE",
                .51f, .328f, .975f, .545f, "Mode Campaign");
            AddModeCard(PlayKind.Standard, "Standard vs AI", "HEAD-TO-HEAD",
                .025f, .085f, .49f, .303f, "Open Standard vs AI");
            AddModeCard(PlayKind.Test, "Test Table", "DEVELOPER",
                .51f, .085f, .975f, .303f, "Mode Test Table");
        }

        static Sprite audiencePlate;

        static Sprite AudiencePlate()
        {
            if (audiencePlate != null) return audiencePlate;
            const int size = 128;
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                name = "Play audience / matte ink paper", wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };
            var pixels = new Color32[size * size];
            var random = new System.Random(202610);
            var rim = Theme.Hex("#827760");
            var face = Theme.Hex("#171E28");
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                int dx = Mathf.Min(x, size - 1 - x), dy = Mathf.Min(y, size - 1 - y);
                if (dx + dy < 5) { pixels[y * size + x] = Color.clear; continue; }
                float d = Mathf.Min(Mathf.Min(dx, dy), (dx + dy - 5) * .7071f);
                float grain = ((float)random.NextDouble() - .5f) * .022f;
                var color = d < 1.7f ? rim : Color.Lerp(face, face * 1.12f,
                    Mathf.PerlinNoise(x * .045f, y * .045f));
                if (d >= 1.7f) { color.r += grain; color.g += grain; color.b += grain; }
                pixels[y * size + x] = color;
            }
            texture.SetPixels32(pixels);
            texture.Apply(false, true);
            return audiencePlate = Sprite.Create(texture, new Rect(0, 0, size, size), Vector2.one * .5f,
                100, 0, SpriteMeshType.FullRect, new Vector4(12, 12, 12, 12));
        }

        Button AddAudienceCard(PlayAudience audience, string title, string detail, float x0, float x1)
        {
            var b = Ui.Button(audienceHub, title, () =>
            {
                if (!audienceHub.gameObject.activeInHierarchy) return;
                mode.ChooseAudience(audience);
                ShowPage(modeHub);
            }, 49, "Audience " + title);
            var frame = (RectTransform)b.transform;
            bool group = audience == PlayAudience.Multiplayer;
            Ui.Anchor(frame, x0, .255f, x1, .772f);
            UseAudiencePlate(b);
            var art = AddSceneCrop(frame, group ? "PlayMultiplayer" : "PlaySolo", contain: true);
            SetSceneCrop(art, .46f, .966f);
            if (art.Find("Original illustration") == null) AddEngraving(art, group ? PlayKind.Campaign : PlayKind.Commander, true, group);
            StyleCardTitle(b, .256f, .418f);
            var titleLabel = b.GetComponentInChildren<TextMeshProUGUI>();
            titleLabel.fontSize = 37;
            SetCardLine(Ui.Text(frame, detail, 26, Theme.Hex("#EDF0F3"),
                TextAlignmentOptions.MidlineLeft, "Description"), .155f, .256f);
            var footer = AddPlayFooter(frame, group ? "Choose multiplayer mode" : "Choose solo mode");
            SetPlayFooter((RectTransform)footer.transform.parent, .033f, .151f);
            AddCardFocus(b);
            return b;
        }

        // Native UI crop. An art image covers the frame without distorting the engraving.
        static RectTransform AddSceneCrop(RectTransform frame, string key, bool contain = false, bool blend = false)
        {
            var crop = Ui.Rect(frame, "Illustration crop");
            crop.gameObject.AddComponent<RectMask2D>();
            var texture = Resources.Load<Texture2D>("Cartographer/" + key);
            if (texture == null) return crop;
            if (contain && !blend)
                Ui.Stretch(Ui.Panel(crop, "Illustration field", Theme.Hex("#171719"), false).rectTransform);
            var graphic = Ui.Rect(crop, "Original illustration");
            graphic.sizeDelta = new Vector2(1, 1);
            var image = graphic.gameObject.AddComponent<RawImage>();
            image.texture = texture;
            image.raycastTarget = false;
            var cover = graphic.gameObject.AddComponent<AspectRatioFitter>();
            cover.aspectMode = contain ? AspectRatioFitter.AspectMode.FitInParent
                : AspectRatioFitter.AspectMode.EnvelopeParent;
            cover.aspectRatio = (float)texture.width / texture.height;
            if (blend && SelectorArtworkMaterial() is Material ink) image.material = ink;
            return crop;
        }

        static Material selectorArtworkMaterial;
        static Material SelectorArtworkMaterial()
        {
            if (selectorArtworkMaterial != null) return selectorArtworkMaterial;
            var shader = Resources.Load<Shader>("Cartographer/SelectorEngraving");
            if (shader == null || !shader.isSupported) return null;
            return selectorArtworkMaterial = new Material(shader)
            {
                name = "Play selector engraving", hideFlags = HideFlags.HideAndDontSave
            };
        }

        static void SetSceneCrop(RectTransform crop, float bottom, float top)
        {
            Ui.Anchor(crop, 0, bottom, 1, top);
            crop.offsetMin = new Vector2(3, 0);
            crop.offsetMax = new Vector2(-3, 0);
            if ((crop.Find("Original illustration")?.GetComponent<RawImage>()?.material) == selectorArtworkMaterial
                && selectorArtworkMaterial != null) return;
            var seam = crop.Find("Art inlay");
            if (seam == null)
                seam = Ui.Panel(crop, "Art inlay", Theme.Hex("#75674F"), false).rectTransform;
            Ui.Anchor((RectTransform)seam, 0, 0, 1, 0);
            ((RectTransform)seam).offsetMax = new Vector2(0, 2f);
            seam.SetAsLastSibling();
        }

        static TextMeshProUGUI AddPlayFooter(RectTransform frame, string label, bool secondary = false)
        {
            var footer = Ui.Rect(frame, "Action inlay");
            var backing = footer.gameObject.AddComponent<Image>();
            backing.sprite = Metalwork.Plate(secondary ? Metalwork.Finish.Steel : Metalwork.Finish.Gold);
            backing.type = Image.Type.Sliced;
            backing.pixelsPerUnitMultiplier = 1.15f;
            backing.color = secondary ? Theme.Hex("#ADBCC9") :
                frame.parent.name == "Play modes" ? Theme.Hex("#C9B28E") : Theme.Hex("#E4D1AC");
            backing.raycastTarget = false;
            var ink = Theme.Hex(secondary ? "#E7EDF2" : "#20170D");
            var text = Ui.Text(footer, label, secondary ? 23 : 26, ink, TextAlignmentOptions.MidlineLeft, "Continue");
            text.fontStyle = FontStyles.Bold;
            Ui.Stretch(text.rectTransform, 16, 0, 52, 0);
            var direction = Ui.Text(footer, "›", secondary ? 30 : 37, ink, TextAlignmentOptions.MidlineRight, "Action arrow");
            Ui.Stretch(direction.rectTransform, 0, 0, 15, 0);
            return text;
        }

        static void SetPlayFooter(RectTransform footer, float bottom, float top)
        {
            Ui.Anchor(footer, 0, bottom, 1, top);
            footer.offsetMin = new Vector2(24, 0);
            footer.offsetMax = new Vector2(-24, 0);
        }

        static void UseAudiencePlate(Button b)
        {
            Metalwork.Apply(b, Metalwork.Finish.Steel);
            var plate = b.GetComponent<Image>();
            plate.sprite = AudiencePlate();
            plate.pixelsPerUnitMultiplier = 1;
        }

        // Original line illustrations; each medallion is decorative and inert.
        static RectTransform AddEngraving(RectTransform frame, PlayKind kind, bool audience, bool group = false)
        {
            var art = Ui.Rect(frame, "Engraved medallion");
            art.anchorMin = art.anchorMax = new Vector2(.5f, .5f);
            art.sizeDelta = Vector2.zero;
            float scale = audience ? 1.32f : 1.16f;
            var ink = Theme.Hex("#17202B");
            var metal = Theme.Hex(group || kind == PlayKind.Campaign ? "#8AB8C6" :
                kind == PlayKind.Overlord ? "#E4A0A8" : "#D7B47A");
            var faded = new Color(metal.r, metal.g, metal.b, .45f);
            void Shape(float x, float y, float w, float h, float angle, Color tint)
            {
                var rt = Ui.Panel(art, "Etched stroke", tint, false).rectTransform;
                rt.sizeDelta = new Vector2(w, h) * scale;
                rt.anchoredPosition = new Vector2(x, y) * scale;
                rt.localRotation = Quaternion.Euler(0, 0, angle);
            }
            void Line(Vector2 p, Vector2 q, Color tint, float width = 2)
            {
                var d = q - p;
                var m = (p + q) * .5f;
                Shape(m.x, m.y, d.magnitude + width, width,
                    Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg, tint);
            }
            void Ring(float radius, Color tint)
            {
                for (int i = 0; i < 16; i++)
                {
                    float a = i * Mathf.PI / 8, b = (i + 1) * Mathf.PI / 8;
                    Line(new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * radius,
                        new Vector2(Mathf.Cos(b), Mathf.Sin(b)) * radius, tint, 1);
                }
            }
            Ring(64, faded);
            if (audience) Ring(56, faded);
            void Card(float x, float y, float angle, float size)
            {
                Shape(x, y, 38 * size, 56 * size, angle, metal);
                Shape(x, y, 34 * size, 52 * size, angle, ink);
                Shape(x, y, 10 * size, 10 * size, 45 + angle, metal);
            }
            if (audience && group)
            {
                Shape(0, 0, 52, 52, 45, faded);
                Shape(0, 0, 48, 48, 45, ink);
                Card(0, 29, 0, .77f);
                Card(-29, -10, -65, .77f);
                Card(29, -10, 65, .77f);
                Shape(0, -11, 9, 9, 45, metal);
            }
            else if (audience || kind == PlayKind.Commander || kind == PlayKind.Standard)
            {
                Card(-21, -5, 23, .96f);
                Card(21, -5, -23, .96f);
                Card(0, 4, 0, 1.12f);
            }
            else if (kind == PlayKind.Overlord)
            {
                Shape(0, -7, 46, 46, 45, faded);
                Shape(0, -7, 37, 37, 45, ink);
                for (int i = -1; i <= 1; i += 2)
                {
                    Line(new Vector2(i * 13, 0), new Vector2(i * 36, 23), metal, 5);
                    Line(new Vector2(i * 36, 23), new Vector2(i * 27, 49), metal, 5);
                    Line(new Vector2(i * 14, -12), new Vector2(i * 41, -21), metal, 5);
                    Line(new Vector2(i * 41, -21), new Vector2(i * 47, -39), metal, 5);
                    Line(new Vector2(i * 10, -17), new Vector2(i * 22, -43), faded, 3);
                }
                Shape(0, -6, 14, 14, 45, metal);
            }
            else
            {
                Shape(-26, 0, 27, 54, -16, metal);
                Shape(-26, 0, 23, 50, -16, ink);
                Shape(0, 0, 27, 54, 16, metal);
                Shape(0, 0, 23, 50, 16, ink);
                Shape(26, 0, 27, 54, -16, metal);
                Shape(26, 0, 23, 50, -16, ink);
                Line(new Vector2(-28,-10), new Vector2(-11,10), metal);
                Line(new Vector2(-11,10), new Vector2(7,-5), metal);
                Line(new Vector2(7,-5), new Vector2(26,9), metal);
                Shape(26, 9, 7, 7, 45, metal);
            }
            return art;
        }

        void AddModeCard(PlayKind key, string title, string tag, float x0, float y0, float x1, float y1, string name)
        {
            var b = Ui.Button(modeHub, title, () => OpenMode(key), 36, name);
            modeCards.Add(key, b);
            var frame = (RectTransform)b.transform;
            Ui.Anchor(frame, x0, y0, x1, y1);
            UseAudiencePlate(b);
            var art = AddSceneCrop(frame, key.ToString(), contain: true, blend: true);
            if (art.Find("Original illustration") == null) AddEngraving(art, key, false);
            modeArt.Add(key, art);
            var color = Theme.Hex(key == PlayKind.Overlord ? "#E4A0A8" :
                key == PlayKind.Campaign ? "#A4CCD4" : "#E4C387");
            StyleCardTitle(b, .31f, .48f);
            var modeTitle = b.GetComponentInChildren<TextMeshProUGUI>();
            modeTitle.enableAutoSizing = true;
            modeTitle.fontSizeMin = 24;
            modeTitle.fontSizeMax = 36;
            modeTitle.textWrappingMode = TextWrappingModes.Normal;
            modeTitle.overflowMode = TextOverflowModes.Overflow;
            var kind = Ui.Text(frame, tag, 25, color, TextAlignmentOptions.MidlineLeft, "Mode type");
            kind.characterSpacing = .7f;
            kind.fontStyle = FontStyles.Bold;
            SetCardLine(kind, .485f, .58f);
            var description = Ui.Text(frame, "", 26, Theme.Hex("#EDF0F3"), TextAlignmentOptions.TopLeft, "Description");
            modeDescriptions.Add(key, description);
            SetCardLine(description, .12f, .31f);
            bool secondary = key == PlayKind.Standard || key == PlayKind.Test;
            var action = AddPlayFooter(frame, key == PlayKind.Standard ? "Set up Standard"
                : key == PlayKind.Test ? "Open test table" : "Continue", secondary);
            modeActions.Add(key, action);
            modeFooters.Add(key, (RectTransform)action.transform.parent);
            AddCardFocus(b);
        }

        static void StyleCardTitle(Button b, float bottom, float top)
        {
            var label = b.GetComponentInChildren<TextMeshProUGUI>();
            label.alignment = TextAlignmentOptions.MidlineLeft;
            label.fontStyle = FontStyles.Bold;
            label.color = Theme.Text;
            if (Theme.Display != null) label.font = Theme.Display;
            SetCardLine(label, bottom, top);
        }

        static void AddCardFocus(Button b)
        {
            var focus = MenuTrim.Add(b.transform, MenuTrim.Style.Frame);
            focus.enabled = false;
            b.gameObject.AddComponent<PlayModeCardFocus>().Frame = focus;
        }

        static void SetCardLine(TextMeshProUGUI text, float y0, float y1)
        {
            Ui.Anchor(text.rectTransform, 0, y0, 1, y1);
            text.rectTransform.offsetMin = new Vector2(24, 0);
            text.rectTransform.offsetMax = new Vector2(-24, 0);
        }

        void RefreshModeHub()
        {
            bool standard = !mode.WithFriends && OffersStandard(), developer = Preferences.DevMode;
            foreach (var card in modeCards)
                card.Value.gameObject.SetActive(PlayMenuSelection.Offered(mode.Audience, card.Key, standard, developer));
            modeHeading.text = mode.WithFriends ? "Multiplayer modes" : "Single Player modes";
            soloModeSeal.gameObject.SetActive(!mode.WithFriends);
            multiModeSeal.gameObject.SetActive(mode.WithFriends);
            modeDescriptions[PlayKind.Commander].text = mode.WithFriends
                ? "Bring your deck to a table with friends."
                : "Face one to three computer opponents.";
            modeDescriptions[PlayKind.Overlord].text = mode.WithFriends
                ? "Team up with friends to fight the boss."
                : "Fight the boss solo or with AI allies.";
            modeDescriptions[PlayKind.Campaign].text = mode.WithFriends
                ? "Start or continue a shared adventure."
                : "Start or continue your solo adventure.";
            modeDescriptions[PlayKind.Standard].text = "Pit two saved decks against each other.";
            modeDescriptions[PlayKind.Test].text = "Open a saved board or a blank table.";
            modeActions[PlayKind.Commander].text = mode.WithFriends ? "Host or join" : "Set up a match";
            modeActions[PlayKind.Overlord].text = "Set up boss battle";
            modeActions[PlayKind.Campaign].text = mode.WithFriends ? "Open shared campaign" : "Open solo campaign";
            // Artwork shares the same column spine as the copy. Optional rows use compact cards.
            bool standardVisible = modeCards[PlayKind.Standard].gameObject.activeSelf;
            bool testVisible = modeCards[PlayKind.Test].gameObject.activeSelf;
            bool extraRow = standardVisible || testVisible;
            otherModesHeading.gameObject.SetActive(extraRow);
            void Place(PlayKind kind, float left, float bottom, float right, float top, bool minor = false)
            {
                var frame = (RectTransform)modeCards[kind].transform;
                Ui.Anchor(frame, left, bottom, right, top);
                var art = modeArt[kind];
                art.gameObject.SetActive(!minor);
                SetSceneCrop(art, .515f, .978f);
                var title = frame.GetComponentInChildren<TextMeshProUGUI>();
                SetCardLine(title, minor ? .59f : .285f, minor ? .82f : .432f);
                SetCardLine(modeDescriptions[kind], minor ? .24f : .175f, minor ? .59f : .295f);
                SetPlayFooter(modeFooters[kind], minor ? .055f : .040f, minor ? .24f : .152f);
                var modeType = frame.Find("Mode type").GetComponent<TextMeshProUGUI>();
                modeType.gameObject.SetActive(!minor);
                if (kind == PlayKind.Commander)
                    modeType.text = mode.WithFriends ? "FREE-FOR-ALL" : "VS. COMPUTER";
                if (kind == PlayKind.Overlord)
                    modeType.text = mode.WithFriends ? "CO-OP BOSS BATTLE" : "BOSS BATTLE";
                if (kind == PlayKind.Campaign)
                    modeType.text = mode.WithFriends ? "CO-OP CAMPAIGN" : "SAVED ADVENTURE";
                SetCardLine(modeType, .425f, .515f);
                if (minor)
                {
                    // Secondary commands share a compact row, with one original button hit area.
                    float actionLeft = right - left > .7f ? .79f : .64f;
                    void LineAt(TextMeshProUGUI line, float bottomY, float topY)
                    {
                        Ui.Anchor(line.rectTransform, 0, bottomY, actionLeft, topY);
                        line.rectTransform.offsetMin = new Vector2(24, 0);
                        line.rectTransform.offsetMax = new Vector2(-14, 0);
                    }
                    title.fontSizeMax = 29;
                    LineAt(title, .47f, .88f);
                    var description = modeDescriptions[kind];
                    description.fontSize = 22;
                    description.alignment = TextAlignmentOptions.MidlineLeft;
                    LineAt(description, .10f, .47f);
                    var footer = modeFooters[kind];
                    Ui.Anchor(footer, actionLeft, .21f, 1, .79f);
                    footer.offsetMax = new Vector2(-18, 0);
                }
            }
            float mainBottom = extraRow ? .262f : .15f;
            Place(PlayKind.Commander, .025f, mainBottom, .331f, .775f);
            Place(PlayKind.Overlord, .347f, mainBottom, .653f, .775f);
            Place(PlayKind.Campaign, .669f, mainBottom, .975f, .775f);
            Place(PlayKind.Standard, .025f, .075f, testVisible ? .492f : .975f, .187f, true);
            Place(PlayKind.Test, standardVisible ? .508f : .025f, .075f, .975f, .187f, true);
            LinkModeCards();
            FocusModeControl(InitialPlayFocus(modeHub));
        }

        static void FocusModeControl(Button b)
        {
            if (EventSystem.current != null && b != null && b.isActiveAndEnabled && b.IsInteractable())
                EventSystem.current.SetSelectedGameObject(b.gameObject);
        }

        void OpenMode(PlayKind key)
        {
            if (!modeHub.gameObject.activeInHierarchy) return;
            if (!mode.Choose(key, key == PlayKind.Standard && OffersStandard(), Preferences.DevMode))
            {
                RefreshModeHub();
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

        Button AddModeBack(RectTransform page) => AddBack(page, "Back to modes", modeHub);

        Button AddBack(RectTransform page, string label, RectTransform destination)
        {
            var b = Ui.Button(page, label, () => ShowPage(destination), 18, label);
            Metalwork.Apply(b, Metalwork.Finish.Iron);
            Ui.Anchor((RectTransform)b.transform, 0, .89f, .19f, .953f);
            return b;
        }

        TextMeshProUGUI onlineHostLabel, setupAudienceLabel;

        static void SetupOnlineAction(Button button)
        {
            var action = (RectTransform)button.transform;
            action.anchorMin = action.anchorMax = action.pivot = new Vector2(0, 1);
            action.anchoredPosition = new Vector2(24, -303);
            action.sizeDelta = new Vector2(240, 64);
            var label = button.GetComponentInChildren<TextMeshProUGUI>();
            label.characterSpacing = 0;
            Ui.Stretch(label.rectTransform, 24, 2, 24, 2);
        }

        static void SetupFieldLabel(RectTransform panel, string label, float offset)
        {
            var text = Ui.Text(panel, label, 22, Theme.Text, TextAlignmentOptions.MidlineLeft, label + " label");
            text.fontStyle = FontStyles.Bold;
            Ui.Anchor(text.rectTransform, 0, 1, 1, 1);
            text.rectTransform.offsetMin = new Vector2(24, -offset - 25);
            text.rectTransform.offsetMax = new Vector2(-24, -offset);
        }

        void BuildSetupHeading()
        {
            setupBack = AddModeBack(playPage);
            Ui.Anchor((RectTransform)setupBack.transform, .025f, .89f, .19f, .953f);
            var back = setupBack.GetComponentInChildren<TextMeshProUGUI>();
            back.text = "‹  Back to modes";
            back.fontSize = 23;
            back.alignment = TextAlignmentOptions.MidlineLeft;
            back.color = Theme.Hex("#BAC7D3");
            Ui.Stretch(back.rectTransform);
            setupBack.GetComponent<Image>().color = Color.clear;
            AddCardFocus(setupBack);
            setupAudienceLabel = Ui.Text(playPage, "", 22, Theme.Hex("#E4C387"),
                TextAlignmentOptions.MidlineLeft, "Setup audience");
            setupAudienceLabel.fontStyle = FontStyles.Bold;
            Ui.Anchor(setupAudienceLabel.rectTransform, .025f, .846f, .19f, .894f);
            setupTitle = Ui.Text(playPage, "", 40, Theme.Text, TextAlignmentOptions.Center, "Mode title");
            if (Theme.Display != null) setupTitle.font = Theme.Display;
            Ui.Anchor(setupTitle.rectTransform, .205f, .88f, .795f, .972f);
            modeLine = Ui.Text(playPage, "", 25, Theme.Text, TextAlignmentOptions.Center, "Mode line");
            Ui.Anchor(modeLine.rectTransform, .16f, .816f, .84f, .865f);
        }

        void DrawModeSetup()
        {
            bool test = mode.Mode == PlayKind.Test && Preferences.DevMode;
            setupTitle.text = test ? "Test Table" : overlord ? "Eldrazi Overlord" : "Commander";
            setupAudienceLabel.text = mode.WithFriends ? "Multiplayer" : "Single Player";
            modeLine.text = test ? "Start from a saved board or an empty table."
                : overlord && mode.WithFriends ? "Host a boss battle or join with a friend’s invite code."
                : mode.WithFriends ? "Host a table or join with a friend’s invite code."
                : overlord ? "Pick the boss difficulty and add AI allies if you want."
                : "Choose how many computer opponents to face.";
            onlineHostLabel.text = overlord ? "Host battle" : "Host table";
            aiPane.gameObject.SetActive(mode.Mode == PlayKind.Commander && !mode.WithFriends);
            overlordPane.gameObject.SetActive(overlord && !mode.WithFriends);
            onlinePane.gameObject.SetActive(mode.IsTable && mode.WithFriends);
            testPane.gameObject.SetActive(test);
            if (test && playPage.gameObject.activeInHierarchy) DrawBoards();
        }
    }
}
