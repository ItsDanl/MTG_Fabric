using System;
using System.Collections.Generic;
using System.Linq;
using MTGFabric.Cards;
using UnityEngine;
using UnityEngine.UI;

namespace MTGFabric.UI
{
    /// <summary>
    /// Cards found by a search, as one row (the table's tray) or as a grid. Only the cards on screen exist, so a search
    /// may find thousands.
    /// </summary>
    sealed class CardFinder
    {
        readonly RectTransform content;
        readonly ScrollRect scroll;
        readonly Dictionary<int, DeckCard> shown = new Dictionary<int, DeckCard>();
        List<CardInfo> found = new List<CardInfo>();
        Func<CardInfo, bool> allowed = _ => true;
        bool row;
        float width, pitch, line, topPad, inset;
        int columns = 1;
        DeckCard hovered;

        public Func<string, bool> InDeck;
        public Action<CardInfo> Entered, Left;
        public Action<CardInfo, DeckCard, bool> Clicked;
        public RectTransform View => scroll.viewport;
        public int Count => found.Count;

        public CardFinder(Transform parent)
        {
            content = DeckParts.PlainScroll(parent, "Found cards", out scroll);
            content.pivot = new Vector2(0, 1);
        }

        /// <summary>One row of cards that runs off the bottom of the screen; the wheel moves it sideways.</summary>
        public void AsRow(float cardWidth, float gap, float left)
        {
            row = true;
            width = cardWidth;
            pitch = cardWidth + gap;
            topPad = 18;
            inset = left;
            scroll.horizontal = true;
            scroll.vertical = false;
            scroll.scrollSensitivity = pitch;
            Lay();
        }

        public void AsGrid(int columns, float gap)
        {
            row = false;
            this.columns = columns;
            width = (View.rect.width - 16 - gap * (columns - 1)) / columns;
            pitch = width + gap;
            line = DeckParts.CardHeight(width) + gap;
            topPad = 6;
            scroll.horizontal = false;
            scroll.vertical = true;
            scroll.scrollSensitivity = line / 3;
            Lay();
        }

        public void Show(List<CardInfo> cards, Func<CardInfo, bool> allowed)
        {
            found = cards;
            this.allowed = allowed;
            Lay();
        }

        void Lay()
        {
            foreach (var c in shown.Values) UnityEngine.Object.Destroy(c.gameObject);
            shown.Clear();
            if (hovered != null) { hovered = null; Left?.Invoke(null); }
            scroll.StopMovement();
            content.anchorMin = content.anchorMax = new Vector2(0, 1);
            content.anchoredPosition = Vector2.zero;
            content.sizeDelta = row ? new Vector2(found.Count * pitch + inset, 10)
                : new Vector2(View.rect.width, topPad + (found.Count + columns - 1) / columns * line);
        }

        Vector2 PlaceOf(int i) => row ? new Vector2(inset + i * pitch, topPad) : new Vector2(6 + i % columns * pitch, topPad + i / columns * line);

        /// <summary>Makes the cards that came into view and lets go of those that left it.</summary>
        public void Tick()
        {
            if (pitch <= 0 || !scroll.isActiveAndEnabled) return;
            int first, last;
            if (row)
            {
                float x = -content.anchoredPosition.x - 36;
                first = Mathf.FloorToInt(x / pitch) - 1;
                last = Mathf.CeilToInt((x + View.rect.width) / pitch) + 1;
            }
            else
            {
                float y = content.anchoredPosition.y;
                first = (Mathf.FloorToInt((y - topPad) / line) - 1) * columns;
                last = (Mathf.CeilToInt((y + View.rect.height) / line) + 1) * columns;
            }
            first = Mathf.Max(0, first);
            last = Mathf.Min(found.Count, last);
            foreach (int i in shown.Keys.Where(i => i < first || i >= last).ToList())
            {
                UnityEngine.Object.Destroy(shown[i].gameObject);
                shown.Remove(i);
            }
            for (int i = first; i < last; i++) if (!shown.ContainsKey(i)) shown[i] = Make(i);
        }

        DeckCard Make(int i)
        {
            var info = found[i];
            var card = DeckCard.Create(content, info.name, CardImages.Printing(info.set, info.collector_number), info, width);
            var at = PlaceOf(i);
            card.SetPlace(at.x, at.y, true);
            Paint(card, info);
            card.Entered = () =>
            {
                hovered = card;
                card.Picked = true;
                if (row) { card.SetPlace(at.x, at.y - 12); card.transform.SetAsLastSibling(); }
                Entered?.Invoke(info);
            };
            card.Left = () =>
            {
                card.Picked = false;
                card.SetPlace(at.x, at.y);
                if (hovered == card) { hovered = null; Left?.Invoke(info); }
            };
            card.Clicked = () => Clicked?.Invoke(info, card, allowed(info));
            return card;
        }

        void Paint(DeckCard card, CardInfo info)
        {
            bool have = InDeck(info.name);
            card.SetTick(have);
            card.Dim = !allowed(info);
        }

        public void RefreshTicks()
        {
            foreach (var kv in shown) Paint(kv.Value, found[kv.Key]);
        }

        public void RefreshPrinting(Func<string, bool> same)
        {
            foreach (var kv in shown)
                if (same(found[kv.Key].name)) kv.Value.Show(CardImages.Printing(found[kv.Key].set, found[kv.Key].collector_number));
        }
    }
}
