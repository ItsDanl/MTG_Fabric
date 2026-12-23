using System;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace MTGFabric.UI
{
    /// <summary>Colours and sizes shared by every screen (one visual language, see docs/design/ui-ux-decisions.md).</summary>
    public static class Theme
    {
        // ECLIPSE (approved 2026-12-21, docs/ui_review/eclipse): obsidian and graphite surfaces with a faint jade cast,
        // ivory type, one emerald accent. Card art and the gameplay state colours (Tokens) carry the other colour.
        public static readonly Color Background = Hex("#0A0D0C");
        public static readonly Color Panel = Hex("#141A18");
        /// <summary>A seat's mat.</summary>
        public static readonly Color Mat = Hex("#12201B");
        /// <summary>A side action.</summary>
        public static readonly Color ButtonFace = Hex("#2A3330");
        public static readonly Color PanelLight = Hex("#1C2421");   // raised: dialogs, inspectors
        public static readonly Color PanelActive = Hex("#26332E");
        public static readonly Color AllyPanel = Hex("#152420");
        public static readonly Color Text = Hex("#F4EFE3");
        public static readonly Color TextDim = Hex("#BDB7A8");
        /// <summary>Emerald: the one accent, for focus and the main action. Dark text on it (<see cref="OnGold"/>).</summary>
        public static readonly Color Accent = Hex("#6FDCA8");
        public static readonly Color OnGold = Hex("#06120D");

        // Gameplay state colours live in Tokens (one meaning, one place); these two names stay for existing callers.
        public static Color AutoTap => Tokens.Main(UiState.AutoTap);
        public static Color Selectable => Tokens.Main(UiState.LegalTarget);
        public static readonly Color Danger = Hex("#E5484D");

        // Card frame colours by colour identity of the mana cost.
        public static readonly Color CardWhite = Hex("#D9D3BE");
        public static readonly Color CardBlue = Hex("#3A6EA5");
        public static readonly Color CardBlack = Hex("#3B3640");
        public static readonly Color CardRed = Hex("#B5483A");
        public static readonly Color CardGreen = Hex("#3E7A48");
        public static readonly Color CardGold = Hex("#B8963E");
        public static readonly Color CardColorless = Hex("#8C8F96");
        public static readonly Color CardLand = Hex("#7A6650");

        static TMP_FontAsset body, display;

        /// <summary>Body text: Alegreya Sans (humanist, readable at small sizes); bold uses the real bold face.</summary>
        public static TMP_FontAsset Body
        {
            get
            {
                if (body != null) return body;
                body = LoadFont("Fonts/AlegreyaSans-Regular");
                var bold = LoadFont("Fonts/AlegreyaSans-Bold");
                if (body != null && bold != null)
                {
                    body.fontWeightTable[7].regularTypeface = bold; // array of structs: set in place
                }
                return body;
            }
        }

        /// <summary>Display text (titles, banners, big numbers): Cinzel, a carved-capital face in the spirit of card titles.</summary>
        public static TMP_FontAsset Display => display != null ? display : display = LoadFont("Fonts/Cinzel");

        /// <summary>The letters woven into the menu's banner: Almendra, cut with a broad pen. Letters it lacks come from the body face.</summary>
        public static TMP_FontAsset Woven
        {
            get
            {
                if (woven != null) return woven;
                woven = LoadFont("Fonts/Almendra-Bold");
                if (woven != null && Body != null) woven.fallbackFontAssetTable = new System.Collections.Generic.List<TMP_FontAsset> { Body };
                return woven;
            }
        }
        static TMP_FontAsset woven;

        static TMP_FontAsset LoadFont(string path)
        {
            var font = Resources.Load<Font>(path);
            if (font == null) { Debug.LogError("[MTG Fabric] Font missing: " + path); return null; }
            var asset = TMP_FontAsset.CreateFontAsset(font);
            asset.name = font.name;
            return asset;
        }

        // The accent (kept under its old name for its many callers): ECLIPSE emerald, with deep jade and graphite.
        public static readonly Color Gold = Hex("#6FDCA8");
        public static readonly Color GoldDeep = Hex("#1F5E45");
        public static readonly Color Steel = Hex("#3B4441");
        public static readonly Color Glass = new Color(0.035f, 0.05f, 0.045f, 0.94f);

        /// <summary>A quiet secondary button: dark glass with a hairline edge.</summary>
        public static void Ghost(Button b)
        {
            Craft.Paint(b, Craft.Kind.Quiet);
        }

        static Sprite tableSurface, rounded, soft, circle, seam;

        /// <summary>The table: blue-black centre falling off to near black, fine grain, generated once (no image files).</summary>
        public static Sprite TableSurface()
        {
            if (tableSurface != null) return tableSurface;
            const int w = 512, h = 288;
            var tex = new Texture2D(w, h, TextureFormat.RGB24, false) { wrapMode = TextureWrapMode.Clamp };
            Color centre = Hex("#1E2725"), mid = Hex("#131917"), edge = Hex("#060807");
            var rng = new System.Random(7);
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    float dx = (x - w / 2f) / (w / 2f), dy = (y - h * 0.48f) / (h / 2f);
                    float d = Mathf.Sqrt(dx * dx * 0.75f + dy * dy * 1.1f);
                    var c = d < 0.55f ? Color.Lerp(centre, mid, d / 0.55f) : Color.Lerp(mid, edge, Mathf.Clamp01((d - 0.55f) / 0.7f));
                    float grain = ((float)rng.NextDouble() - 0.5f) * 0.035f;
                    tex.SetPixel(x, y, new Color(c.r + grain, c.g + grain, c.b + grain));
                }
            tex.Apply();
            return tableSurface = Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f));
        }

        static Sprite playmat;
        static Vector2Int playmatSize;
        static bool playmatZones;

        /// <summary>
        /// The playmat (Arena-like, midnight teal and gold): two softly lit play areas with rounded edges and a faint
        /// gold hairline (opponents above <paramref name="seamY"/>, you between <paramref name="handTop"/> and it), a
        /// faint ring in each, a glowing band at the seam, a darker hand strip and a vignette. Drawn once for the
        /// screen's shape (no stretched corners). A picture in Resources/Mats/Default replaces it (custom mats later).
        /// With <paramref name="zones"/> off it is only the table under the players' own mats (see TableArt.Mat).
        /// </summary>
        public static Sprite Playmat(int width, int height, float seamY, float handTop, bool zones = true)
        {
            var custom = Resources.Load<Texture2D>("Mats/Default");
            if (custom != null)
                return playmat != null && playmat.texture == custom ? playmat
                    : playmat = Sprite.Create(custom, new Rect(0, 0, custom.width, custom.height), new Vector2(0.5f, 0.5f));
            int w = Mathf.Clamp(width, 64, 1600), h = Mathf.Clamp(Mathf.RoundToInt(w * (float)height / Mathf.Max(1, width)), 64, 1200);
            if (playmat != null && playmatSize == new Vector2Int(w, h) && playmatZones == zones) return playmat;
            playmatZones = zones;

            // Astral Table: blue-black mat, zones a touch lighter toward their centre (was slate teal).
            Color bgCentre = Hex("#141B19"), bgEdge = Hex("#050706"), zoneEdge = Hex("#17211E"), zoneCentre = Hex("#22302B");
            Color gold = Gold;
            float margin = w * 0.012f, radius = h * 0.045f;
            // Play areas in pixels (y up): x0, y0, x1, y1.
            var areas = !zones ? new Vector4[0] : new[]
            {
                new Vector4(margin, h * (seamY + 0.018f), w - margin, h - margin),        // opponents
                new Vector4(margin, margin, w - margin, h * (seamY - 0.018f)),             // you: down behind your hand
            };
            // Each area's ring sits in the middle of its battlefield (yours above the hand, not behind it).
            var ringCentres = new[]
            {
                new Vector2(w / 2f, h * (seamY + 1) / 2),
                new Vector2(w / 2f, h * (handTop + seamY) / 2),
            };
            float ringRadius = h * (seamY - handTop) * 0.34f;
            var px = new Color32[w * h];
            var rng = new System.Random(11);
            float seamPx = h * seamY;
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    // Background: lit centre, dark edges; the hand strip a little darker still.
                    float dx = (x - w / 2f) / (w / 2f), dy = (y - h * 0.5f) / (h / 2f);
                    float vign = Mathf.SmoothStep(0.25f, 1.15f, Mathf.Sqrt(dx * dx * 0.7f + dy * dy));
                    Color c = Color.Lerp(bgCentre, bgEdge, vign);
                    if (y < h * handTop) c *= Mathf.Lerp(0.55f, 0.85f, y / (h * handTop));

                    for (int zi = 0; zi < areas.Length; zi++)
                    {
                        var z = areas[zi];
                        float d = RoundedBoxDistance(x, y, z, radius);
                        float inside = Mathf.Clamp01(-d / 14f); // soft edge
                        if (inside > 0)
                        {
                            // Brighter toward the middle of the area.
                            float zx = (x - (z.x + z.z) / 2) / ((z.z - z.x) / 2), zy = (y - (z.y + z.w) / 2) / ((z.w - z.y) / 2);
                            var fill = Color.Lerp(zoneCentre, zoneEdge, Mathf.Clamp01(Mathf.Sqrt(zx * zx * 0.6f + zy * zy)));
                            c = Color.Lerp(c, fill, inside * 0.92f);
                        }
                        // Gold hairline just inside the edge.
                        float line = 1 - Mathf.Abs(d + 5f) / 1.3f;
                        if (line > 0) c = Color.Lerp(c, gold, line * 0.30f);
                        // A faint ring in the middle of the area (Arena-like flourish).
                        float cx = ringCentres[zi].x, cy = ringCentres[zi].y, r = Mathf.Sqrt((x - cx) * (x - cx) + (y - cy) * (y - cy));
                        float ringR = ringRadius;
                        float ring = 1 - Mathf.Abs(r - ringR) / 1.2f, ring2 = 1 - Mathf.Abs(r - ringR * 0.74f) / 1.0f;
                        if (ring > 0) c = Color.Lerp(c, gold, ring * 0.07f);
                        if (ring2 > 0) c = Color.Lerp(c, gold, ring2 * 0.045f);
                    }

                    // The seam: a soft astral-blue glow and a thin gold line fading toward the sides.
                    float sd = Mathf.Abs(y - seamPx);
                    float glow = Mathf.Exp(-(sd / (h * 0.03f)) * (sd / (h * 0.03f)));
                    c = Color.Lerp(c, Hex("#2E6B55"), glow * 0.22f);
                    float fade = Mathf.Pow(Mathf.Clamp01(1 - Mathf.Abs(dx)), 0.6f);
                    if (sd < 1.4f) c = Color.Lerp(c, gold, (1 - sd / 1.4f) * 0.5f * fade);

                    float grain = ((float)rng.NextDouble() - 0.5f) * 0.03f;
                    px[y * w + x] = new Color(c.r + grain, c.g + grain, c.b + grain, 1);
                }
            var tex = new Texture2D(w, h, TextureFormat.RGB24, false) { wrapMode = TextureWrapMode.Clamp };
            tex.SetPixels32(px);
            tex.Apply(false, true); // no longer readable: GPU only
            if (playmat != null && playmat.texture != null && playmat.texture.name == "Playmat") UnityEngine.Object.Destroy(playmat.texture);
            tex.name = "Playmat";
            playmatSize = new Vector2Int(w, h);
            return playmat = Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f));
        }

        /// <summary>Signed distance (pixels) from (x, y) to a rounded box (x0, y0, x1, y1): negative inside.</summary>
        static float RoundedBoxDistance(float x, float y, Vector4 box, float r)
        {
            float cx = (box.x + box.z) / 2, cy = (box.y + box.w) / 2;
            float qx = Mathf.Abs(x - cx) - ((box.z - box.x) / 2 - r), qy = Mathf.Abs(y - cy) - ((box.w - box.y) / 2 - r);
            float ox = Mathf.Max(qx, 0), oy = Mathf.Max(qy, 0);
            return Mathf.Sqrt(ox * ox + oy * oy) + Mathf.Min(Mathf.Max(qx, qy), 0) - r;
        }

        /// <summary>The panel shape: a plain white box with straight corners. Tint it one solid colour.</summary>
        public static Sprite Rounded => rounded != null ? rounded : rounded = Sprite.Create(Texture2D.whiteTexture,
            new Rect(0, 0, Texture2D.whiteTexture.width, Texture2D.whiteTexture.height), Vector2.one * .5f, 100, 0, SpriteMeshType.FullRect, Vector4.one);

        static Sprite cardRounded;
        /// <summary>A printed card's shape, for cards and what outlines them only.</summary>
        public static Sprite CardRounded => cardRounded != null ? cardRounded : cardRounded = Shape(48, 12, 1f, (x, y) => Color.white);

        /// <summary>Soft blurred rectangle, 9-sliced: tinted black it is a drop shadow, tinted bright it is a glow.</summary>
        public static Sprite Soft => soft != null ? soft : soft = Shape(64, 24, 24f, (x, y) => Color.white);

        /// <summary>Anti-aliased white circle.</summary>
        /// <summary>A trash can (lid, handle, slatted bin), white: tint it. The icon fonts have none.</summary>
        public static Sprite Trash
        {
            get
            {
                if (trash != null) return trash;
                const int n = 64;
                var tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
                for (int y = 0; y < n; y++)
                    for (int x = 0; x < n; x++)
                    {
                        bool lid = y >= 44 && y < 50 && x >= 10 && x < 54;
                        bool handle = y >= 50 && y < 56 && x >= 25 && x < 39 && !(y < 53 && x >= 29 && x < 35);
                        // The bin narrows a little towards the bottom; three slits down the front.
                        float inset = (44 - y) * 0.12f;
                        bool bin = y >= 6 && y < 41 && x >= 15 + inset && x < 49 - inset;
                        bool slit = y >= 12 && y < 35 && (Mathf.Abs(x - 24) < 2 || Mathf.Abs(x - 32) < 2 || Mathf.Abs(x - 40) < 2);
                        tex.SetPixel(x, y, (lid || handle || (bin && !slit)) ? Color.white : Color.clear);
                    }
                tex.Apply();
                return trash = Sprite.Create(tex, new Rect(0, 0, n, n), new Vector2(0.5f, 0.5f), 100);
            }
        }
        static Sprite trash;

        public static Sprite Circle => circle != null ? circle : circle = Shape(128, 64, 1.5f, (x, y) => Color.white, false);

        static Sprite dot, ring;

        /// <summary>Soft round glow, brightest in the middle (motes, sparks).</summary>
        public static Sprite Dot => dot != null ? dot : dot = Radial(64, d => Mathf.Pow(Mathf.Clamp01(1 - d), 2.2f));

        /// <summary>Thin soft ring (impacts, pulses).</summary>
        public static Sprite Ring => ring != null ? ring : ring = Radial(128, d => Mathf.Exp(-Mathf.Pow((d - 0.82f) / 0.07f, 2)));

        /// <summary>A crisp, smooth band just inside a circle's edge (portraits).</summary>
        public static Sprite PortraitRing => portraitRing != null ? portraitRing : portraitRing = Radial(256, d =>
            Mathf.Clamp01((d - 0.875f) / 0.02f) * Mathf.Clamp01((1f - d) / 0.015f));
        static Sprite portraitRing;

        static Sprite vignette, ornateFrame, flourish;

        /// <summary>
        /// ECLIPSE frame (generated, replaces the knotted Kenney frame): one plain hairline with straight
        /// corners; white, 96 px, 9-sliced at 32 px; tint it.
        /// </summary>
        public static Sprite OrnateFrame => ornateFrame != null ? ornateFrame : ornateFrame = EclipseFrame();

        /// <summary>
        /// ECLIPSE divider (generated, replaces the knotted flourish): a hairline fading in from the left to a small
        /// eclipse (a ring round a dark disc, with an orbit through it) at its right end. White, 192 x 36; tint it.
        /// </summary>
        public static Sprite Flourish => flourish != null ? flourish : flourish = EclipseDivider();

        static float Line(float d, float width) => Mathf.Clamp01(width / 2 + 0.6f - Mathf.Abs(d));

        static Sprite EclipseDivider()
        {
            const int w = 192, h = 36;
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            var px = new Color32[w * h];
            Vector2 sun = new Vector2(w - 19, h / 2f);
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    float a = 0;
                    var p = new Vector2(x + .5f, y + .5f);
                    float r = Vector2.Distance(p, sun);
                    // The hairline, fading in from the left, stopping short of the eclipse.
                    if (x < sun.x - 15) a = Mathf.Max(a, Line(p.y - h / 2f, 1.2f) * Mathf.SmoothStep(0, 1, x / (w * .7f)));
                    a = Mathf.Max(a, Line(r - 9.5f, 1.6f));                       // the corona ring
                    a = Mathf.Max(a, Mathf.Clamp01(6.2f - r) * .35f);             // the dark disc, faintly filled
                    // An orbit: a flat ellipse through the eclipse.
                    float ex = (p.x - sun.x) / 17f, ey = (p.y - sun.y) / 5f;
                    a = Mathf.Max(a, Line((Mathf.Sqrt(ex * ex + ey * ey) - 1) * 5f, 1f) * .8f);
                    px[y * w + x] = new Color(1, 1, 1, a);
                }
            tex.SetPixels32(px);
            tex.Apply(false, true);
            return Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f));
        }

        static Sprite EclipseFrame()
        {
            const int n = 96;
            var tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            var px = new Color32[n * n];
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float dx = Mathf.Min(x, n - 1 - x) + .5f, dy = Mathf.Min(y, n - 1 - y) + .5f;
                    float a = Line(Mathf.Min(dx, dy) - 3, 1.4f);
                    px[y * n + x] = new Color(1, 1, 1, a);
                }
            tex.SetPixels32(px);
            tex.Apply(false, true);
            return Sprite.Create(tex, new Rect(0, 0, n, n), new Vector2(0.5f, 0.5f), 100, 0, SpriteMeshType.FullRect, Vector4.one * 32);
        }

        /// <summary>
        /// A PNG kept as raw bytes in Resources (so no import settings can blur or compress it) made into a sprite
        /// with 9-slice borders. Null if the file is missing: callers then simply draw nothing extra.
        /// </summary>
        static Sprite RawSprite(string path, float border)
        {
            var bytes = Resources.Load<TextAsset>(path);
            if (bytes == null) return null;
            var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            if (!tex.LoadImage(bytes.bytes)) return null;
            return Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100, 0,
                SpriteMeshType.FullRect, new Vector4(border, border, border, border));
        }

        static Sprite fadeRight, fadeDown;
        /// <summary>White, opaque at the left fading out to the right: shade under text laid over art.</summary>
        public static Sprite FadeRight => fadeRight != null ? fadeRight : fadeRight = Fade(false);
        /// <summary>The same, opaque at the top fading out downwards.</summary>
        public static Sprite FadeDown => fadeDown != null ? fadeDown : fadeDown = Fade(true);

        static Sprite Fade(bool down)
        {
            const int n = 128;
            var tex = down ? new Texture2D(1, n, TextureFormat.RGBA32, false) : new Texture2D(n, 1, TextureFormat.RGBA32, false);
            tex.wrapMode = TextureWrapMode.Clamp;
            for (int i = 0; i < n; i++)
            {
                float t = Mathf.Clamp01((i / (float)(n - 1) - 0.35f) / 0.65f);
                var c = new Color(1, 1, 1, 1 - t * t * (3 - 2 * t));
                if (down) tex.SetPixel(0, n - 1 - i, c); else tex.SetPixel(i, 0, c);
            }
            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f));
        }

        /// <summary>Clear in the middle, rising to full at the screen's edges and corners (stretched over the screen).</summary>
        public static Sprite Vignette => vignette != null ? vignette : vignette = Radial(256, d =>
        {
            float k = Mathf.Clamp01((d - 0.62f) / 0.8f);
            return k * k * (3 - 2 * k);
        });

        /// <summary>White sprite whose alpha is <paramref name="alpha"/>(distance from centre, 0..1 at the edge).</summary>
        static Sprite Radial(int size, System.Func<float, float> alpha)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float dx = (x + 0.5f) / size * 2 - 1, dy = (y + 0.5f) / size * 2 - 1;
                    tex.SetPixel(x, y, new Color(1, 1, 1, Mathf.Clamp01(alpha(Mathf.Sqrt(dx * dx + dy * dy)))));
                }
            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f));
        }

        /// <summary>Horizontal light line, brightest in the middle: the seam between the two sides of the table.</summary>
        public static Sprite Seam
        {
            get
            {
                if (seam != null) return seam;
                const int w = 256, h = 16;
                var tex = new Texture2D(w, h, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
                for (int y = 0; y < h; y++)
                    for (int x = 0; x < w; x++)
                    {
                        float along = 1 - Mathf.Abs(x - w / 2f) / (w / 2f);
                        float across = 1 - Mathf.Abs(y - h / 2f + 0.5f) / (h / 2f);
                        tex.SetPixel(x, y, new Color(1, 1, 1, Mathf.Pow(along, 1.5f) * Mathf.Pow(across, 3f)));
                    }
                tex.Apply();
                return seam = Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f));
            }
        }

        /// <summary>
        /// Rounded shape with soft edges: <paramref name="radius"/> corner radius, <paramref name="feather"/> edge softness (px).
        /// 9-sliced at the radius unless <paramref name="sliced"/> is false. <paramref name="fill"/> colours by (x, y) in 0..1.
        /// </summary>
        static Sprite Shape(int size, int radius, float feather, System.Func<float, float, Color> fill, bool sliced = true)
        {
            // Unsliced shapes are drawn at many sizes: smaller copies keep their edge smooth when small.
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, !sliced)
                { wrapMode = TextureWrapMode.Clamp, filterMode = sliced ? FilterMode.Bilinear : FilterMode.Trilinear };
            float inset = feather > 2 ? feather : 0; // soft shapes keep their fade inside the texture
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float px = x + 0.5f, py = y + 0.5f;
                    float cx = Mathf.Clamp(px, radius, size - radius), cy = Mathf.Clamp(py, radius, size - radius);
                    float r = radius - inset;
                    float d = Mathf.Sqrt((px - cx) * (px - cx) + (py - cy) * (py - cy)) - r; // <0 inside
                    float edge = feather > 2 ? Mathf.Clamp01(1 - d / inset) : Mathf.Clamp01(0.5f - d / feather);
                    if (feather > 2) edge = edge * edge * (3 - 2 * edge);
                    var c = fill(px / size, py / size);
                    c.a *= edge;
                    tex.SetPixel(x, y, c);
                }
            tex.Apply();
            var border = sliced ? new Vector4(radius, radius, radius, radius) : Vector4.zero;
            return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100, 0, SpriteMeshType.FullRect, border);
        }

        public static Color Hex(string hex)
        {
            ColorUtility.TryParseHtmlString(hex, out Color c);
            return c;
        }
    }

    /// <summary>Small helpers to build uGUI hierarchies from code.</summary>
    public static class Ui
    {
        public static RectTransform Rect(Transform parent, string name)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.layer = 5; // UI
            var rt = (RectTransform)go.transform;
            rt.SetParent(parent, false);
            return rt;
        }

        public static Image Panel(Transform parent, string name, Color color, bool raycast = true)
        {
            var rt = Rect(parent, name);
            var img = rt.gameObject.AddComponent<Image>();
            img.color = color;
            img.raycastTarget = raycast;
            return img;
        }

        public static TextMeshProUGUI Text(Transform parent, string text, float size, Color? color = null,
            TextAlignmentOptions align = TextAlignmentOptions.TopLeft, string name = "Text")
        {
            var rt = Rect(parent, name);
            var t = rt.gameObject.AddComponent<TextMeshProUGUI>();
            if (Theme.Body != null) t.font = Theme.Body;
            t.text = text;
            t.fontSize = size;
            t.color = color ?? Theme.Text;
            t.alignment = align;
            t.raycastTarget = false;
            t.textWrappingMode = TextWrappingModes.Normal;
            t.overflowMode = TextOverflowModes.Ellipsis;
            return t;
        }

        public static Button Button(Transform parent, string label, UnityAction onClick, float fontSize = 18, string name = null)
        {
            var img = Panel(parent, name ?? ("Button " + label), new Color(0.12f, 0.16f, 0.15f, 0.97f));
            img.sprite = Metalwork.Blank;
            img.type = Image.Type.Sliced;
            var b = img.gameObject.AddComponent<Button>();
            var colors = b.colors;
            colors.highlightedColor = new Color(1.25f, 1.45f, 1.35f);
            colors.fadeDuration = 0.09f;
            colors.pressedColor = new Color(0.8f, 0.8f, 0.8f);
            colors.disabledColor = new Color(0.5f, 0.5f, 0.5f, 0.5f);
            b.colors = colors;
            if (onClick != null) b.onClick.AddListener(onClick);
            var t = Text(img.transform, label, fontSize, Theme.Text, TextAlignmentOptions.Center, "Label");
            Stretch(t.rectTransform, 6, 2, 6, 2);
            t.raycastTarget = false;
            img.gameObject.AddComponent<ButtonJuice>(); // hover lean, press squash, click
            return b;
        }

        /// <summary>A turning jade ring: "working on it". Size it like any other element.</summary>
        public static RectTransform Spinner(Transform parent, float size = 40)
        {
            var ring = Rect(parent, "Spinner").gameObject.AddComponent<RawImage>(); // the jade ring that also stands in for pictures
            ring.texture = Craft.Picture("Menu/waiting")?.texture;
            ring.raycastTarget = false;
            Size(ring, size, size, 0, 0);
            ring.gameObject.AddComponent<Spin>();
            return ring.rectTransform;
        }

        sealed class Spin : MonoBehaviour
        {
            void Update() => transform.Rotate(0, 0, -90 * Anim.Dt);
        }

        /// <summary>A card's own round corners (cards and what outlines them; panels are square).</summary>
        public static Image CardShape(Image img)
        {
            img.sprite = Theme.CardRounded;
            img.type = Image.Type.Sliced;
            return img;
        }

        /// <summary>The shared panel shape: straight corners, one flat colour.</summary>
        public static Image Round(Image img)
        {
            img.sprite = Theme.Rounded;
            img.type = Image.Type.Sliced;
            return img;
        }

        /// <summary>The prominent enamel button style (main action, primary choice in a popup).</summary>
        public static Button Primary(Button b)
        {
            Craft.Paint(b, Craft.Kind.Main);
            return b;
        }

        /// <summary>
        /// The table's action buttons: <paramref name="primary"/> = the main action, in jade; otherwise a dark key set in
        /// the same pale stone lip as the piles and life totals, because it lies on the board. Only the look changes:
        /// the label's text (rich text included), its size and the button's callbacks stay as they are.
        /// </summary>
        public static Button TableAction(Button b, bool primary)
        {
            Craft.Paint(b, primary ? Craft.Kind.Main : Craft.Kind.Quiet);
            if (primary) return b;
            Inlay.On(b.GetComponent<Image>(), Inlay.Key, 5, 3);
            var colors = b.colors;
            colors.disabledColor = colors.normalColor * new Color(.5f, .5f, .5f, 1); // unlit stone, never see-through
            b.colors = colors;
            return b;
        }

        /// <summary>A soft shadow (black) or glow (colour) behind <paramref name="target"/>, as its previous sibling.</summary>
        /// <summary>
        /// A plain hairline frame just outside a panel's edge. Draws over the panel's edge, never
        /// takes clicks or a layout slot. <paramref name="corner"/> = how big the corner knots are drawn.
        /// </summary>
        public static Image Ornament(RectTransform panel, float corner = 24, float alpha = 0.8f, float outset = 5)
        {
            var sprite = Theme.OrnateFrame;
            if (sprite == null) return null;
            var img = Panel(panel, "Ornament", new Color(Theme.Gold.r, Theme.Gold.g, Theme.Gold.b, alpha), false);
            img.sprite = sprite;
            img.type = Image.Type.Sliced;
            img.fillCenter = false;
            img.pixelsPerUnitMultiplier = 32f / corner; // the sprite's 32 px corners drawn at `corner` units
            img.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
            Stretch(img.rectTransform, -outset, -outset, -outset, -outset);
            return img;
        }

        /// <summary>Eclipse dividers either side of a centred title; they follow its text and hide if there's no room.</summary>
        public static void Flourishes(TextMeshProUGUI title, float length = 140, float gap = 22, float alpha = 0.75f)
        {
            if (Theme.Flourish == null || title == null) return;
            GetOrAdd<TitleFlourish>(title.gameObject).Setup(title, length, gap, new Color(Theme.Gold.r, Theme.Gold.g, Theme.Gold.b, alpha));
        }

        public static Image Glow(RectTransform target, Color color, float spread, Vector2 offset = default)
        {
            var g = Panel(target.parent, "Glow", color, false);
            // ECLIPSE (flat): no soft drop shadows. A dark "glow" is a shadow: it is kept (callers may hold it) but
            // never drawn. Coloured glows are state cues (selected, legal) and stay.
            if (color.r + color.g + color.b < 0.3f) g.enabled = false;
            else EdgeLight.On(g, 3, spread);
            var rt = g.rectTransform;
            rt.anchorMin = target.anchorMin;
            rt.anchorMax = target.anchorMax;
            rt.pivot = target.pivot;
            rt.anchoredPosition = target.anchoredPosition + offset;
            rt.sizeDelta = target.sizeDelta + new Vector2(spread * 2, spread * 2);
            rt.localRotation = target.localRotation;
            rt.SetSiblingIndex(target.GetSiblingIndex());
            g.gameObject.AddComponent<LayoutElement>().ignoreLayout = true; // never a slot in a layout group
            return g;
        }

        public static void SetLabel(Button b, string label)
        {
            var t = b.GetComponentInChildren<TextMeshProUGUI>();
            if (t != null) t.text = label;
        }

        /// <summary>Fill the parent, with margins (left, bottom, right, top).</summary>
        public static RectTransform Stretch(RectTransform rt, float l = 0, float b = 0, float r = 0, float t = 0)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = new Vector2(l, b);
            rt.offsetMax = new Vector2(-r, -t);
            return rt;
        }

        /// <summary>Anchor to a fraction of the parent (x0,y0)-(x1,y1), with a pixel margin.</summary>
        public static RectTransform Anchor(RectTransform rt, float x0, float y0, float x1, float y1, float margin = 0)
        {
            rt.anchorMin = new Vector2(x0, y0);
            rt.anchorMax = new Vector2(x1, y1);
            rt.offsetMin = new Vector2(margin, margin);
            rt.offsetMax = new Vector2(-margin, -margin);
            return rt;
        }

        public static HorizontalLayoutGroup HRow(RectTransform rt, float spacing = 6, int padding = 4,
            TextAnchor align = TextAnchor.MiddleLeft, bool expandWidth = false)
        {
            var h = rt.gameObject.AddComponent<HorizontalLayoutGroup>();
            h.spacing = spacing;
            h.padding = new RectOffset(padding, padding, padding, padding);
            h.childAlignment = align;
            h.childControlWidth = true;
            h.childControlHeight = true;
            h.childForceExpandWidth = expandWidth;
            h.childForceExpandHeight = true;
            return h;
        }

        public static VerticalLayoutGroup VCol(RectTransform rt, float spacing = 4, int padding = 6)
        {
            var v = rt.gameObject.AddComponent<VerticalLayoutGroup>();
            v.spacing = spacing;
            v.padding = new RectOffset(padding, padding, padding, padding);
            v.childAlignment = TextAnchor.UpperLeft;
            v.childControlWidth = true;
            v.childControlHeight = true;
            v.childForceExpandWidth = true;
            v.childForceExpandHeight = false;
            return v;
        }

        public static LayoutElement Size(Component c, float preferredWidth = -1, float preferredHeight = -1, float flexibleWidth = -1, float flexibleHeight = -1)
        {
            var le = GetOrAdd<LayoutElement>(c.gameObject);
            le.preferredWidth = preferredWidth;
            le.preferredHeight = preferredHeight;
            le.flexibleWidth = flexibleWidth;
            le.flexibleHeight = flexibleHeight;
            return le;
        }

        /// <summary>A vertical scroll view; returns the content transform (which has a VerticalLayoutGroup).</summary>
        /// <summary>Pixels a list moves per mouse-wheel notch (Unity's 1, and our old 30, took far too many turns).</summary>
        public const float ScrollSpeed = 90;

        public static RectTransform ScrollList(Transform parent, string name, out ScrollRect scroll)
        {
            var viewport = Panel(parent, name, new Color(0, 0, 0, 0.001f));
            viewport.gameObject.AddComponent<RectMask2D>();
            scroll = viewport.gameObject.AddComponent<ScrollRect>();
            scroll.horizontal = false;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.scrollSensitivity = Ui.ScrollSpeed;
            var content = Rect(viewport.transform, "Content");
            content.anchorMin = new Vector2(0, 1);
            content.anchorMax = new Vector2(1, 1);
            content.pivot = new Vector2(0.5f, 1);
            content.offsetMin = content.offsetMax = Vector2.zero;
            VCol(content, 2, 4);
            var fitter = content.gameObject.AddComponent<ContentSizeFitter>();
            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            scroll.viewport = (RectTransform)viewport.transform;
            scroll.content = content;
            Craft.Bar(scroll);
            return content;
        }

        /// <summary>
        /// A grid that sits in the middle of its scroll view: as many columns as fit, the spare width split evenly
        /// on both sides (a flexible grid starts at the left edge).
        /// </summary>
        /// <summary>True while a text box has the keyboard (its caret is blinking), not merely selected.</summary>
        public static bool Typing()
        {
            var selected = UnityEngine.EventSystems.EventSystem.current?.currentSelectedGameObject;
            var input = selected != null ? selected.GetComponent<TMP_InputField>() : null;
            return input != null && input.isFocused;
        }

        /// <summary>Keeps a grid centred in its view: again whenever the view's width changes (the first layout pass
        /// can measure 0, which left grids hugging the left edge).</summary>
        sealed class GridCentre : MonoBehaviour
        {
            public GridLayoutGroup grid;
            float width = -1, height = -1;
            int count = -1;
            void LateUpdate()
            {
                if (grid == null) return;
                var r = ((RectTransform)transform).rect;
                int n = grid.transform.childCount; // pictures arrive after the view opens
                if (Mathf.Abs(r.width - width) < 0.5f && Mathf.Abs(r.height - height) < 0.5f && n == count) return;
                width = r.width;
                height = r.height;
                count = n;
                Centre(grid, (RectTransform)transform);
            }
        }

        public static void CenterGrid(GridLayoutGroup grid, RectTransform view)
        {
            GetOrAdd<GridCentre>(view.gameObject).grid = grid;
            Canvas.ForceUpdateCanvases();
            Centre(grid, view);
        }

        static void Centre(GridLayoutGroup grid, RectTransform view)
        {
            Canvas.ForceUpdateCanvases();
            float width = view.rect.width;
            if (width <= 0) return;
            int columns = Mathf.Max(1, Mathf.FloorToInt((width + grid.spacing.x) / (grid.cellSize.x + grid.spacing.x)));
            // Fewer items than fit in a row: the row is only as wide as they are, so it centres.
            if (grid.transform.childCount > 0) columns = Mathf.Min(columns, grid.transform.childCount);
            grid.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
            grid.constraintCount = columns;
            int side = Mathf.Max(0, Mathf.FloorToInt((width - (columns * grid.cellSize.x + (columns - 1) * grid.spacing.x)) / 2));
            // Up and down too: a few printings sit in the middle of the view, where your eyes already are, not at
            // its top edge. A full view scrolls from the top as before.
            int n = grid.transform.childCount, rows = Mathf.Max(1, Mathf.CeilToInt(n / (float)columns));
            float used = rows * grid.cellSize.y + (rows - 1) * grid.spacing.y + 18;
            int top = n == 0 ? 6 : Mathf.Max(6, Mathf.FloorToInt((view.rect.height - used) / 2));
            grid.padding = new RectOffset(side, side, top, 12);
            grid.childAlignment = TextAnchor.UpperLeft;
        }

        /// <summary>A printed card's corner radius, as a share of its width.</summary>
        public const float CardCorner = .05f;

        /// <summary>Rounded corners like a printed card's, for a picture inside <paramref name="frame"/> (a mask).</summary>
        public static void RoundCorners(Image frame, float cardWidth)
        {
            CardShape(frame);
            frame.pixelsPerUnitMultiplier = Mathf.Max(0.2f, 12f / Mathf.Max(1, cardWidth * CardCorner));
            if (frame.GetComponent<Mask>() == null) frame.gameObject.AddComponent<Mask>();
        }

        public static void Clear(Transform t) => Clear(t, null);

        internal static void Clear(Transform t, Transform keep)
        {
            for (int i = t.childCount - 1; i >= 0; i--)
            {
                var rt = t.GetChild(i);
                if (rt == keep) continue;
                var child = rt.gameObject;
                child.SetActive(false); // hide now; Destroy happens at end of frame
                UnityEngine.Object.Destroy(child);
            }
        }

        /// <summary>
        /// The component, added if missing. Never use GetComponent() ?? AddComponent(): in the Editor a missing
        /// component comes back as a "fake null" object that ?? does not treat as null.
        /// </summary>
        public static T GetOrAdd<T>(GameObject go) where T : Component =>
            go.TryGetComponent<T>(out var c) ? c : go.AddComponent<T>();

        /// <summary>Adds a click handler to any UI object (uses an invisible Button).</summary>
        public static Button Clickable(GameObject go, Action onClick)
        {
            var b = GetOrAdd<Button>(go);
            b.transition = Selectable.Transition.None;
            b.onClick.RemoveAllListeners();
            b.onClick.AddListener(() => onClick());
            return b;
        }
    }
}
