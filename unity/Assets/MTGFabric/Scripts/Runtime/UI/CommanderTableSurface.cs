using System;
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
        static Sprite stone;
        static readonly Sprite[,] frames = new Sprite[6, 2];

        /// <summary>A missing bundled texture leaves the entire existing playmat path in place.</summary>
        internal static Sprite Stone
        {
            get
            {
                if (lookedUpStone) return stone;
                lookedUpStone = true;
                var texture = Resources.Load<Texture2D>("Mats/CommanderStone");
                if (texture != null)
                    stone = Sprite.Create(texture, new Rect(0, 0, texture.width, texture.height), Vector2.one * .5f);
                return stone;
            }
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

        public static bool MatchesStockSamples(int seat, int width, int height, Func<int, Color32> sample)
        {
            if (seat < 0 || seat >= StockSamples.GetLength(0) || sample == null ||
                !((width == 1280 && height == 720) || (width == 1024 && height == 512))) return false;
            int error = 0;
            for (int i = 0; i < 9; i++)
            {
                int e = StockSamples[seat, i];
                var c = sample(i);
                int d = Math.Abs((e >> 16) - c.r) + Math.Abs(((e >> 8) & 255) - c.g) + Math.Abs((e & 255) - c.b);
                if (d > 29) return false;
                error += d;
            }
            return error <= 135;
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

        // Idle seats only need a short ownership catch, not four closed window frames.
        // The active variant adds an opaque 2px rim for the unchanged Graphic Outline.
        public static Color32[] PaintFrame(int seat, bool cue)
        {
            var pixels = new Color32[FrameSize * FrameSize];
            Color32[] ownership = {
                new Color32(83,126,120,255), new Color32(104,96,135,255), new Color32(137,96,93,255),
                new Color32(87,112,151,255), new Color32(85,124,102,255), new Color32(120,116,104,255),
            };
            Color32 mark = ownership[Math.Abs(seat % ownership.Length)];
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
                if (!cue && !ownershipCatch) continue;
                pixels[y * FrameSize + x] = ownershipCatch ? mark : new Color32(38, 46, 53, 255);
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
            bool cue;

            internal Seat(Image paint, Image light, int number)
            {
                this.paint = paint;
                this.light = light;
                original = paint.sprite;
                originalLighting = light.enabled;
                this.number = number;
            }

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
                    light.enabled = originalLighting;
                    applied = null;
                    return;
                }
                if (applied != null || paint.sprite != original || !TableArt.IsStockMat(number, original)) return;
                paint.sprite = applied = Frame(number, cue);
                light.enabled = false;
            }
        }
    }
}
