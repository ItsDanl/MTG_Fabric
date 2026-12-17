using System;
using System.Collections.Generic;
using MTGFabric.Protocol;
using UnityEngine;
using UnityEngine.UI;

namespace MTGFabric.UI
{
    /// <summary>D93: an engraved weather mark in the local seat. There is no animation, event queue or
    /// clock: the public Forge day/night snapshot alone determines the cut, even under Reduced Motion.</summary>
    public static class CommanderSkyInlay
    {
        public enum Mark { None, Sun, Crescent }
        public const int Size = 128;
        static Sprite sun, moon;

        public static Mark Select(HelloMessage hello, StateMessage state, HashSet<int> local, bool visible)
        {
            if (!visible || !CommanderSeatInlay.Applies(hello, state) || state.gameOver || state.mulligan ||
                state.turn <= 0 || local == null || local.Count != 1) return Mark.None;
            Mark mark = state.dayTime == "day" ? Mark.Sun : state.dayTime == "night" ? Mark.Crescent : Mark.None;
            if (mark == Mark.None) return mark;
            bool mine = false, hasSecondOpponent = false;
            int firstOpponent = -1;
            foreach (var p in state.players)
            {
                if (p == null || p.id < 0) continue;
                if (local.Contains(p.id))
                {
                    if (mine || p.lost) return Mark.None;
                    mine = true;
                }
                else if (firstOpponent < 0) firstOpponent = p.id;
                else if (p.id != firstOpponent) hasSecondOpponent = true;
            }
            return mine && hasSecondOpponent ? mark : Mark.None;
        }

        // One image below cards on a stock local mat only. Shared art is lazy: most games have no day/night.
        internal static Image Place(Image stamp, Image mat, Mark mark)
        {
            if (mark == Mark.None || mat == null || !mat.isActiveAndEnabled ||
                mat.rectTransform.rect.width < Size + 24 || mat.rectTransform.rect.height < Size + 24)
            {
                if (stamp != null && stamp.enabled) stamp.enabled = false;
                return stamp;
            }
            if (stamp == null)
            {
                stamp = Ui.Panel(mat.transform, "Sky inlay", Color.white, false);
                stamp.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
                var box = stamp.rectTransform;
                box.anchorMin = box.anchorMax = box.pivot = Vector2.one * .5f;
                box.anchoredPosition = Vector2.zero;
                box.sizeDelta = Vector2.one * Size;
            }
            ref Sprite shared = ref (mark == Mark.Sun ? ref sun : ref moon);
            if (shared == null)
            {
                var tile = new Texture2D(Size, Size, TextureFormat.RGBA32, false)
                {
                    name = "Commander " + mark, wrapMode = TextureWrapMode.Clamp,
                    filterMode = FilterMode.Bilinear, hideFlags = HideFlags.HideAndDontSave
                };
                tile.SetPixels32(Paint(mark));
                tile.Apply(false, true);
                shared = Sprite.Create(tile, new Rect(0, 0, Size, Size), Vector2.one * .5f,
                    100, 0, SpriteMeshType.FullRect);
                shared.hideFlags = HideFlags.HideAndDontSave;
            }
            if (stamp.sprite != shared) stamp.sprite = shared;
            if (!stamp.enabled) stamp.enabled = true;
            return stamp;
        }

        // Broken orbital cuts, with a dark recessed shoulder and a weathered brass or silver lip.
        public static Color32[] Paint(Mark mark)
        {
            var pixels = new Color32[Size * Size];
            if (mark != Mark.Sun && mark != Mark.Crescent) return pixels;
            bool day = mark == Mark.Sun;
            for (int y = 0; y < Size; y++)
            for (int x = 0; x < Size; x++)
            {
                double u = x + .5 - Size / 2, v = y + .5 - Size / 2;
                int wear = (x * 19 + y * 41 + x * y * 11) & 15;
                if (Cut(u, v, day))
                {
                    byte alpha = (byte)((u * u + v * v < 40 * 40 ? 38 : 23) + wear);
                    pixels[y * Size + x] = day ? new Color32(194, 157, 104, alpha)
                        : new Color32(128, 173, 199, alpha);
                }
                else if (Cut(u + 1, v + 2, day))
                    pixels[y * Size + x] = new Color32(4, 9, 14, (byte)(86 + wear));
            }
            return pixels;
        }

        static bool Cut(double x, double y, bool day)
        {
            double r2 = x * x + y * y, a = Math.Abs(x), b = Math.Abs(y);
            if (r2 >= 40 * 40)
                return (r2 >= 47 * 47 && r2 < 49 * 49 && Math.Min(a, b) > 8) ||
                       (Math.Min(a, b) < 1.5 && Math.Max(a, b) < 56);
            if (!day)
            {
                // Crescent and a single inset four-point star.
                double dx = Math.Abs(x - 15), dy = Math.Abs(y - 8);
                return (r2 <= 26 * 26 && (x - 12) * (x - 12) + (y - 6) * (y - 6) > 24 * 24) ||
                       Math.Min(dx, dy) * 3 + Math.Max(dx, dy) < 9;
            }
            if (r2 < 18 * 18) return r2 >= 13 * 13;
            return (Math.Min(a, b) * 4 + Math.Abs(Math.Max(a, b) - 28) < 9) ||
                   (Math.Abs(a - b) * 3 + Math.Abs(a + b - 37) < 9);
        }
    }
}
