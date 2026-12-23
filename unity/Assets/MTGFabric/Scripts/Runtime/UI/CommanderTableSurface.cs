using System;
using MTGFabric.Game;
using UnityEngine;
using UnityEngine.UI;

namespace MTGFabric.UI
{
    /// <summary>Paint only: one tabletop and light seat ownership marks. No layout or input state.</summary>
    public static class CommanderTableSurface
    {
        public const int FrameSize = 96;
        const int Border = 29;
        static bool lookedUpStone;
        static Sprite stone, astral;
        static readonly Sprite[,] frames = new Sprite[6, 2];

        /// <summary>A missing bundled texture leaves the entire existing playmat path in place.</summary>
        internal static Sprite Stone
        {
            get
            {
                if (lookedUpStone) return stone;
                lookedUpStone = true;
                var backdrop = Resources.Load<Texture2D>("Mats/Default");
                if (backdrop != null && !HasBuiltInBackdropIdentity(
                    backdrop.name, backdrop.width, backdrop.height, backdrop.isReadable)) return null;
                // ECLIPSE (approved 2026-12-21): the light travertine disk; the older stone if it is missing.
                var texture = Resources.Load<Texture2D>("Mats/EclipseStone") ?? Resources.Load<Texture2D>("Mats/CommanderStone");
                if (texture != null)
                {
                    stone = Sprite.Create(texture, new Rect(0, 0, texture.width, texture.height), Vector2.one * .5f);
                    // The moons on dark stone; the older stars if that picture is missing.
                    var night = Flat.RawTexture("Mats/Astral", TextureWrapMode.Clamp) ?? backdrop;
                    if (night != null)
                        astral = Sprite.Create(night, new Rect(0, 0, night.width, night.height), Vector2.one * .5f);
                }
                return stone;
            }
        }

        // Both settings thumbnails and the table reuse these sprites. Astral cannot bypass
        // the stock-art guard, nor turn on shared seat geometry when Stone is unavailable.
        internal static Sprite Astral => Stone != null ? astral : null;

        internal static Sprite Backdrop(string id)
        {
            var stock = Stone;
            return CommanderBackdropChoice.Effective(id, stock != null, astral != null) == CommanderBackdropChoice.Astral
                ? astral : stock;
        }

        // Nine interior samples of our shipped Seat0-Seat4 textures. Let desktop compression and
        // resampling move them slightly; unrecognized replacements keep the owner's original artwork.
        static readonly int[,] StockSamples =
        {
            {0x04151C,0x041B23,0x03161C,0x01141A,0x09262C,0x02151B,0x04171D,0x0D2A30,0x051920},
            {0x0D1323,0x14162D,0x0B111F,0x101727,0x181D31,0x10172A,0x101727,0x171C30,0x161B2F},
            {0x0D1218,0x0A1119,0x10141D,0x0E151D,0x101922,0x0D161D,0x0B141D,0x0F1821,0x0E171E},
            {0x04101C,0x0B1D29,0x061421,0x031320,0x0C1F2E,0x091B27,0x081623,0x081A28,0x091724},
            {0x0B1A21,0x07141C,0x06151C,0x0A1B23,0x081921,0x091A22,0x081921,0x05141B,0x0C1D25},
        };

        // Stock shared art has this fixed Resources key/name and non-readable import. There is no
        // custom import here; manually substituting the packaged file under the same
        // identity is unsupported. Distinct/unrecognized resources keep the original background.
        public static bool HasBuiltInBackdropIdentity(string name, int width, int height, bool readable) =>
            name == "Default" && !readable &&
            ((width == 1920 && height == 1080) || (width == 2048 && height == 1024));

        // Box-averaged samples along all four sides, in addition to the interior fingerprint:
        // a recolored decorative border is not a stock seat. Regions, not single texels, survive
        // the desktop importer's NPOT resize/compression. Unknown or unreadable art stays intact.
        static readonly float[] Along = { .08f, .23f, .37f, .50f, .63f, .77f, .92f };
        static readonly int[,] StockBorder =
        {
            {0x03151B,0x000D13,0x07161A,0x071619,0x07171B,0x010D13,0x01191E,0x011017,0x041217,0x02171D,0x061517,0x04151A,0x040E12,0x010F14,0x213C3C,0x02141A,0x05161B,0x455449,0x05151A,0x01151B,0x011319,0x02151B,0x031217,0x01131A,0x061315,0x051A22,0x031115,0x051215},
            {0x0D0C1C,0x120F25,0x151423,0x121025,0x1B192C,0x161028,0x0B0D1C,0x0B0C1C,0x181229,0x0C101F,0x131427,0x0A0D1C,0x17112B,0x1F1733,0x110D24,0x0B0C19,0x111221,0x57424B,0x121324,0x0E0E1E,0x110D24,0x0D0C1C,0x151126,0x0D0F1F,0x11132B,0x0B0D1D,0x120F26,0x19122E},
            {0x100609,0x150A11,0x0B0A0E,0x5A4439,0x0E0C10,0x100910,0x10060C,0x3B1519,0x0F0A11,0x0B0A0F,0x0D0B0F,0x0C0B10,0x0C090E,0x1F0A0C,0x2A1416,0x140A0F,0x0D0F14,0x2A1F18,0x0B0E13,0x140F16,0x251516,0x260D10,0x0B080D,0x0A0B10,0x0B0A0E,0x0A0D12,0x0A090D,0x2B0D12},
            {0x030F1C,0x050E18,0x060E17,0x11202C,0x050C15,0x050D17,0x041427,0x0D3358,0x051322,0x061019,0x151E26,0x0E151E,0x030E1A,0x072340,0x11273F,0x040C17,0x050F19,0x565951,0x030C16,0x040D18,0x041325,0x04172A,0x08131F,0x070F18,0x0D151E,0x0A1119,0x020A13,0x041528},
            {0x010E11,0x061718,0x031218,0x162525,0x021015,0x0A1718,0x020F12,0x020D0F,0x01181A,0x040E14,0x061418,0x010B10,0x041A1C,0x010D0F,0x021316,0x031014,0x031218,0x3F5951,0x031016,0x031416,0x051518,0x020C0F,0x041B1E,0x071318,0x051215,0x010C11,0x011A1C,0x051214},

        };

        static int ColorError(int expected, Color32 actual) =>
            Math.Abs((expected >> 16) - actual.r) + Math.Abs(((expected >> 8) & 255) - actual.g) +
            Math.Abs((expected & 255) - actual.b);

        public static bool MatchesStockSamples(int seat, int width, int height, Func<int, Color32> sample)
        {
            bool dimensions = (width == 1280 && height == 720) || (width == 1024 && height == 512);
            if (seat < 0 || seat >= StockSamples.GetLength(0) || sample == null || !dimensions) return false;
            int error = 0;
            for (int i = 0; i < 9; i++)
            {
                int d = ColorError(StockSamples[seat, i], sample(i));
                if (d > 29) return false;
                error += d;
            }
            return error <= 135;
        }

        public static bool MatchesStockBorder(int seat, Func<int, Color32> patch)
        {
            if (seat < 0 || seat >= StockBorder.GetLength(0) || patch == null) return false;
            int sum = 0;
            for (int i = 0; i < StockBorder.GetLength(1); i++)
            {
                int error = ColorError(StockBorder[seat, i], patch(i));
                if (error > 68) return false;
                sum += error;
            }
            return sum <= 290;
        }

        internal static bool MatchesStockTexture(int seat, Texture2D texture)
        {
            if (texture == null || !texture.isReadable) return false;
            try
            {
                return MatchesStockSamples(seat, texture.width, texture.height,
                    i => (Color32)texture.GetPixelBilinear((i % 3 + 1) * .25f, (i / 3 + 1) * .25f)) &&
                    MatchesStockBorder(seat, i =>
                    {
                        int side = i / Along.Length;
                        float t = Along[i % Along.Length];
                        float u = side == 1 ? .96f : side == 3 ? .04f : t;
                        float v = side == 0 ? .04f : side == 2 ? .96f : t;
                        int r = 0, g = 0, b = 0;
                        for (int y = -1; y <= 1; y++)
                        for (int x = -1; x <= 1; x++)
                        {
                            Color32 c = texture.GetPixelBilinear(u + x * .006f, v + y * .006f);
                            r += c.r; g += c.g; b += c.b;
                        }
                        return new Color32((byte)((r + 4) / 9), (byte)((g + 4) / 9), (byte)((b + 4) / 9), 255);
                    });
            }
            catch (UnityException) { return false; }
        }

        public readonly struct LayoutPin
        {
            public readonly float OriginalWidth, OriginalHeight, Width, Height;

            public LayoutPin(float oldWidth, float oldHeight, float effectiveWidth, float effectiveHeight)
            {
                OriginalWidth = oldWidth;
                OriginalHeight = oldHeight;
                Width = oldWidth < 0 ? effectiveWidth : oldWidth;
                Height = oldHeight < 0 ? effectiveHeight : oldHeight;
            }
        }

        public static bool NeedsCuePerimeter(bool lost, bool hasOutline, bool selected) =>
            !lost && (hasOutline || selected);

        internal static Sprite Frame(int seat, bool cue)
        {
            int i = Math.Abs(seat % frames.GetLength(0)), variant = cue ? 1 : 0;
            if (frames[i, variant] != null) return frames[i, variant];
            var texture = new Texture2D(FrameSize, FrameSize, TextureFormat.RGBA32, false)
                { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            texture.SetPixels32(PaintFrame(i, cue));
            texture.Apply(false, true);
            return frames[i, variant] = Sprite.Create(texture, new Rect(0, 0, FrameSize, FrameSize), Vector2.one * .5f,
                100, 0, SpriteMeshType.FullRect, Vector4.one * Border);
        }

        // The top cut groups a remote badge and its piles without boxing in the battlefield.
        // Its returns span the fixed corner plus 11 of the 38 stretch texels: about 141 of
        // 446 logical units on the opponent row. The opaque cue rim still owns all four edges.
        public static Color32[] PaintFrame(int seat, bool cue)
        {
            var pixels = new Color32[FrameSize * FrameSize];
            Color32[] ownership = {
                new Color32(83,126,120,255), new Color32(104,96,135,255), new Color32(137,96,93,255),
                new Color32(87,112,151,255), new Color32(85,124,102,255), new Color32(120,116,104,255),
            };
            int owner = Math.Abs(seat % ownership.Length);
            Color32 mark = ownership[owner];
            for (int y = 0; y < FrameSize; y++)
            for (int x = 0; x < FrameSize; x++)
            {
                const double middle = (FrameSize - 1) * .5;
                const double radius = 15;
                double dx = Math.Abs(x - middle) - (middle - 2 - radius);
                double dy = Math.Abs(y - middle) - (middle - 2 - radius);
                double h = Math.Sqrt(Math.Max(0, dx) * Math.Max(0, dx) + Math.Max(0, dy) * Math.Max(0, dy));
                double d = h + Math.Min(0, Math.Max(dx, dy)) - radius;
                if (d > 0 || d < -2.6) continue;
                bool ownershipCatch = y > FrameSize - 7 && x >= 14 && x <= 27;
                if (cue || ownershipCatch)
                    pixels[y * FrameSize + x] = ownershipCatch ? mark : new Color32(38, 45, 42, 255);
                else if (owner != 0 && y >= FrameSize - (Border + 11))
                {
                    // Recess the outer lip, with a lightly scuffed, seat-coloured inner edge.
                    // No fill behind cards, and no header over the local player's creature row.
                    byte wear = (byte)(101 + (x * 13 + y * 7) % 17);
                    pixels[y * FrameSize + x] = d > -.75
                        ? new Color32(6, 9, 8, 204)
                        : new Color32(mark.r, mark.g, mark.b, wear);
                }
            }
            return pixels;
        }

        // ECLIPSE default seat mat (original, generated here): dark jade over graphite with a fine grain, a soft
        // shadow onto the pale stone, a raised lip with an inset jade line, and faint orbital arcs in the corners.
        public const int EclipseMatSize = 192, EclipseMatBorder = 56;
        const float EclipseShadow = 9, EclipseRadius = 26;
        static Sprite eclipseMat;

        internal static Sprite EclipseMat
        {
            get
            {
                if (eclipseMat != null) return eclipseMat;
                var texture = new Texture2D(EclipseMatSize, EclipseMatSize, TextureFormat.RGBA32, false)
                    { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
                texture.SetPixels32(PaintEclipseMat());
                texture.Apply(false, true);
                return eclipseMat = Sprite.Create(texture, new Rect(0, 0, EclipseMatSize, EclipseMatSize), Vector2.one * .5f,
                    100, 0, SpriteMeshType.FullRect, Vector4.one * EclipseMatBorder);
            }
        }

        static Sprite eclipseRim;

        /// <summary>
        /// The Eclipse mat's cue rim, same geometry and slicing as the mat: a solid 4-unit band just inside its edge
        /// and a soft glow out over the shadow. White; tinted per cue (turn, target). Opaque where the mat is, so a
        /// translucent mat or custom art can't wash it out.
        /// </summary>
        internal static Sprite EclipseRim
        {
            get
            {
                if (eclipseRim != null) return eclipseRim;
                const int n = EclipseMatSize;
                var pixels = new Color32[n * n];
                float half = (n - 1) * .5f, inner = half - EclipseShadow;
                for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float dx = Mathf.Abs(x - half) - (inner - EclipseRadius), dy = Mathf.Abs(y - half) - (inner - EclipseRadius);
                    float d = Mathf.Sqrt(Mathf.Max(dx, 0) * Mathf.Max(dx, 0) + Mathf.Max(dy, 0) * Mathf.Max(dy, 0)) +
                        Mathf.Min(Mathf.Max(dx, dy), 0) - EclipseRadius;
                    float band = Smooth(-0.8f, 0.4f, -d) * (1 - Smooth(4f, 5.2f, -d));
                    float glow = d > 0 ? (1 - Smooth(0, EclipseShadow * .4f, d)) * .16f : 0;
                    pixels[y * n + x] = new Color(1, 1, 1, Mathf.Max(band, glow));
                }
                var texture = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
                texture.SetPixels32(pixels);
                texture.Apply(false, true);
                return eclipseRim = Sprite.Create(texture, new Rect(0, 0, n, n), Vector2.one * .5f, 100, 0,
                    SpriteMeshType.FullRect, Vector4.one * EclipseMatBorder);
            }
        }

        static float Smooth(float edge0, float edge1, float x)
        {
            float t = Mathf.Clamp01((x - edge0) / (edge1 - edge0));
            return t * t * (3 - 2 * t);
        }

        public static Color32[] PaintEclipseMat()
        {
            const int n = EclipseMatSize;
            var pixels = new Color32[n * n];
            var rng = new System.Random(20261221);
            Color face = new Color(0.075f, 0.13f, 0.115f), deep = new Color(0.045f, 0.06f, 0.06f),
                jade = new Color(0.25f, 0.55f, 0.43f), lip = new Color(0.16f, 0.2f, 0.19f);
            float half = (n - 1) * .5f, inner = half - EclipseShadow;
            for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                // Signed distance to the mat's rounded edge (< 0 inside).
                float dx = Mathf.Abs(x - half) - (inner - EclipseRadius), dy = Mathf.Abs(y - half) - (inner - EclipseRadius);
                float d = Mathf.Sqrt(Mathf.Max(dx, 0) * Mathf.Max(dx, 0) + Mathf.Max(dy, 0) * Mathf.Max(dy, 0)) +
                    Mathf.Min(Mathf.Max(dx, dy), 0) - EclipseRadius;
                if (d > 0)
                {
                    // A soft shadow on the stone, a little heavier below: the mat lies on the table.
                    float shade = (1 - Smooth(0, EclipseShadow * .55f, d + (y < half ? -1 : 1))) * .24f;
                    pixels[y * n + x] = new Color(0, 0, 0, shade);
                    continue;
                }
                float depth = -d;
                // Graphite at the rim to dark jade toward the middle (the middle stretches with the board).
                var c = Color.Lerp(deep, face, Smooth(2, 40, depth));
                c *= 1 + ((float)rng.NextDouble() - .5f) * .07f; // grain
                // Raised lip: a lit outer edge, a shadowed groove, then the inset jade line.
                if (depth < 2.2f) c = Color.Lerp(c, lip, .85f);
                else if (depth < 5) c *= .72f;
                float line = 1 - Mathf.Abs(depth - 8.5f) / 1.1f;
                if (line > 0) c = Color.Lerp(c, jade, line * .55f);
                // Orbits: two thin arcs and a small body round each corner, kept inside the fixed corners.
                float cx = Mathf.Abs(x - half) - (inner - 30), cy = Mathf.Abs(y - half) - (inner - 30);
                if (cx > -26 && cy > -26)
                {
                    float r = Mathf.Sqrt(cx * cx + cy * cy);
                    foreach (float ring in new[] { 18f, 30f })
                    {
                        float a = 1 - Mathf.Abs(r - ring) / .8f;
                        if (a > 0 && cx < 0 && cy < 0) c = Color.Lerp(c, jade, a * .3f);
                    }
                    float body = 1 - (new Vector2(cx + 21, cy + 9).magnitude - 1.6f);
                    if (body > 0) c = Color.Lerp(c, jade, Mathf.Clamp01(body) * .65f);
                }
                c.a = Smooth(-1, .6f, depth) * .96f;
                pixels[y * n + x] = c;
            }
            return pixels;
        }

        /// <summary>The original Graphic keeps its raycast, and all of its child UI stays untouched.</summary>
        internal sealed class Seat
        {
            readonly Image paint, light;
            readonly Sprite original;
            readonly bool originalLighting;
            readonly int number;
            Sprite applied;
            bool cue, eclipse;
            LayoutElement layout;
            LayoutPin pin;
            Image rim;

            internal Seat(Image paint, Image light, int number)
            {
                this.paint = paint;
                this.light = light;
                original = paint.sprite;
                originalLighting = light.enabled;
                this.number = number;
            }

            // Only a local seat actually displaying our shared stock frame may take a sky mark.
            internal Image LocalFrame =>
                number == 0 && applied != null && paint != null && paint.sprite == applied ? paint : null;

            /// <summary>
            /// ECLIPSE: a stock seat shows the Eclipse mat; a player's own or custom art stays exactly as it is.
            /// Off: whatever was there before (the shared-stone frame or the original mat).
            /// </summary>
            internal void UseEclipse(bool on)
            {
                if (eclipse == on) return;
                eclipse = on;
                Sink(on);
                if (on)
                {
                    if (paint.sprite != original && paint.sprite != applied) return; // someone else's paint: leave it
                    if (!TableArt.IsStockMat(number, original)) return; // custom art: keep it visible
                    paint.sprite = EclipseMat;
                    Surface.Mat(paint);
                    light.enabled = false;
                    return;
                }
                if (paint.sprite != EclipseMat) return;
                Surface.Remove(paint);
                paint.sprite = applied ?? original;
                light.enabled = applied == null && originalLighting;
            }

            /// <summary>The mat lies in the table, not on it: a stone lip round it, its shadow falling on the cloth.</summary>
            void Sink(bool on)
            {
                if (rim == null && on)
                {
                    const float lip = 6;
                    rim = Inlay.Rim(Ui.Panel(paint.transform, "Mat rim", Color.white, false), 5, lip);
                    rim.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
                    Ui.Stretch(rim.rectTransform, -lip, -lip, -lip, -lip);
                    rim.transform.SetAsFirstSibling();
                }
                if (rim != null) rim.gameObject.SetActive(on);
            }

            internal bool ShowsEclipseMat => paint != null && paint.sprite == EclipseMat;

            internal void ShowCuePerimeter(bool show)
            {
                if (cue == show) return;
                cue = show;
                if (applied != null && paint.sprite == applied)
                    paint.sprite = applied = Frame(number, cue);
            }

            internal void UseSharedStone(bool on)
            {
                if (!on)
                {
                    if (applied == null) return;
                    if (paint.sprite == applied) paint.sprite = original;
                    if (layout != null)
                    {
                        if (pin.OriginalWidth < 0) layout.preferredWidth = pin.OriginalWidth;
                        if (pin.OriginalHeight < 0) layout.preferredHeight = pin.OriginalHeight;
                        layout = null;
                    }
                    light.enabled = originalLighting;
                    applied = null;
                    return;
                }
                if (applied != null || paint.sprite != original || !TableArt.IsStockMat(number, original)) return;
                // HRow's inherited preferred size comes from the original sliced Image. The new
                // sprite's border is smaller, but is paint only: pin just the inherited dimensions.
                layout = paint.GetComponent<LayoutElement>();
                if (layout != null && !layout.ignoreLayout)
                {
                    var rect = paint.rectTransform;
                    pin = new LayoutPin(layout.preferredWidth, layout.preferredHeight,
                        LayoutUtility.GetPreferredWidth(rect), LayoutUtility.GetPreferredHeight(rect));
                    if (pin.OriginalWidth < 0) layout.preferredWidth = pin.Width;
                    if (pin.OriginalHeight < 0) layout.preferredHeight = pin.Height;
                }
                else layout = null;
                paint.sprite = applied = Frame(number, cue);
                light.enabled = false;
            }
        }
    }
}
