using System;
using System.Collections.Generic;
using MTGFabric.Game;
using MTGFabric.Protocol;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace MTGFabric.UI
{
    /// <summary>A private pin in the negative space at the right of the fixed You line.
    /// Never replace the commander's portrait, move a label or participate in hit testing.</summary>
    public sealed class CommanderHeroIcon
    {
        const int Size = 22, Inset = 8, Top = 1;
        readonly TextMeshProUGUI details, name;
        readonly int owner;
        Image pin;
        static Sprite owl;
        static bool owlAttempted;

        public CommanderHeroIcon(TextMeshProUGUI details, TextMeshProUGUI name, int owner)
        {
            this.details = details;
            this.name = name;
            this.owner = owner;
        }

        // Check the current seat set even when the badge itself was reused. Never guess from
        // display names, board position, a lobby, or the first member of a multi-seat client.
        public static bool Applies(BoardView view, bool livePublicSeatView, HelloMessage hello,
            StateMessage state, HashSet<int> local, int owner)
        {
            if (view != BoardView.Focus || !livePublicSeatView || !CommanderSeatInlay.Applies(hello, state) ||
                owner < 0 || local == null ||
                local.Count != 1 || !local.Contains(owner)) return false;
            bool found = false;
            for (int i = 0; i < state.players.Count; ++i)
            {
                var seat = state.players[i];
                if (seat == null || seat.id < 0) return false;
                for (int j = 0; j < i; ++j)
                    if (seat.id == state.players[j].id) return false;
                if (seat.id == owner) found = !seat.lost;
            }
            return found;
        }

        // Coordinates relative to the details rect's upper left. Hide rather than reflow text.
        public static bool Fits(float width, float height, float nameRight, float countTop) =>
            nameRight > 0 && nameRight + Inset <= width - Inset - Size &&
            countTop >= Top + Size + 2 && countTop < height;

        bool HasRoom()
        {
            if (name == null || details == null || !details.isActiveAndEnabled || !name.isActiveAndEnabled ||
                name.havePropertiesChanged || details.havePropertiesChanged || name.isTextTruncated) return false;
            var label = name.textBounds;
            var counts = details.textBounds;
            if (label.size.x <= 0 || counts.size.y <= 0) return false; // not yet laid out
            var row = details.rectTransform.rect;
            return Fits(row.width, row.height, label.max.x - name.rectTransform.rect.xMin, row.yMax - counts.max.y);
        }

        public void Refresh(BoardView view, bool livePublicSeatView, HelloMessage hello, StateMessage state,
            HashSet<int> local, string choice)
        {
            bool visible = choice == CommanderHeroIconChoice.Owl &&
                Applies(view, livePublicSeatView, hello, state, local, owner) && HasRoom();
            if (visible && pin == null) pin = Pin(details.rectTransform);
            if (pin == null) return;
            bool painted = visible && pin.sprite != null && pin.sprite.texture != null;
            if (pin.enabled != painted) pin.enabled = painted;
        }

        internal static Image Pin(RectTransform parent)
        {
            var sprite = OwlSprite();
            if (sprite == null || sprite.texture == null) return null;
            var image = Ui.Panel(parent, "Owl pin", Color.white, false);
            image.sprite = sprite;
            var rt = image.rectTransform;
            rt.anchorMin = rt.anchorMax = rt.pivot = Vector2.one;
            rt.anchoredPosition = new Vector2(-Inset, -Top);
            rt.sizeDelta = new Vector2(Size, Size);
            return image;
        }

        static Sprite OwlSprite()
        {
            if (owlAttempted) return owl;
            owlAttempted = true;
            owl = Craft.Picture("Profile/owl"); // the carved badge; drawn from code if its picture is missing
            if (owl != null) return owl;
            Texture2D texture = null;
            try
            {
                var pixels = Raster(out int side);
                texture = new Texture2D(side, side, TextureFormat.RGBA32, true)
                {
                    name = "Owl enamel", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear
                };
                texture.SetPixels32(pixels);
                texture.Apply(true, true);
                owl = Sprite.Create(texture, new Rect(0, 0, side, side), Vector2.one * .5f, 100, 0, SpriteMeshType.FullRect);
            }
            catch (Exception e) when (e is UnityException || e is ArgumentException)
            {
                // The optional cosmetic must not replace missing art with a flat white Image.
                // Do not build it every frame, log profile contents, or touch the stock badge.
            }
            finally
            {
                if (owl == null && texture != null) UnityEngine.Object.Destroy(texture);
            }
            return owl;
        }

        // Original cut-violet enamel owl: silver brows, ink pupils and a folded diamond breast.
        // Four samples per axis per layout unit; transparent outside the two ear tufts.
        public static Color32[] Raster(out int side)
        {
            side = Size * 4;
            var pixels = new Color32[side * side];
            const int Fine = 4; // looks per pixel and axis: smooth edges
            for (int y = 0; y < side; ++y)
            for (int x = 0; x < side; ++x)
            {
                int r = 0, g = 0, b = 0, seen = 0;
                for (int i = 0; i < Fine * Fine; ++i)
                {
                    var c = Enamel((x + (i % Fine + .5) / Fine) / 4, (y + (i / Fine + .5) / Fine) / 4);
                    if (c.a == 0) continue;
                    r += c.r; g += c.g; b += c.b;
                    ++seen;
                }
                if (seen > 0) pixels[y * side + x] = new Color32((byte)(r / seen), (byte)(g / seen), (byte)(b / seen), (byte)(255 * seen / (Fine * Fine)));
            }
            return pixels;
        }

        /// <summary>The owl's colour at a place in layout units from its lower left corner; clear outside it.</summary>
        static Color32 Enamel(double across, double v)
        {
            var pearl = new Color32(244, 230, 217, 255);
            var lilac = new Color32(194, 169, 233, 255);
            var violet = new Color32(131, 110, 176, 255);
            var ink = new Color32(20, 26, 23, 255);
            double u = Math.Abs(across - Size / 2);
            if (u > 9.5 || v < 1 + u * .9 || v > 17 + Math.Max(0, u - 5) * .9) return default;
            var color = v > 15 + u * .36 || v < 3 + u * .9 ? lilac : violet;
            if (v > 5 && v < 9 && u < v - 5) color = ink;
            double dx = Math.Abs(u - 4.5), dy = Math.Abs(v - 12);
            if (dx + dy < 4.7 && Math.Max(dx, dy) < 3.5) color = pearl;
            if (dx * dx + dy * dy < 2.7) color = ink;
            if (v > 12.5 + u * .55 && v < 14.5 + u * .55) color = lilac;
            if (v > 7 + u * 1.8 && v < 11 - u) color = pearl;
            return color;
        }
    }
}
