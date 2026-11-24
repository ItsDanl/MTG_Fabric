using System;
using System.Linq;
using System.Text;
using MTGFabric.Cards;
using MTGFabric.Game;
using MTGFabric.Protocol;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace MTGFabric.UI
{
    /// <summary>
    /// One card on screen: frame coloured by colour identity, name, cost, P/T, counters, and the Forge highlight
    /// (blue playable / amber auto-tap / rose selectable / white chosen) with a text badge so colour is never the
    /// only signal. Tapped cards are turned 90°. Hover shows the card in the inspector; click sends selectCard.
    ///
    /// Artwork from Scryfall arrives in Phase 3; until then the frame shows the card's text fields.
    /// </summary>
    public sealed class CardWidget : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, IPointerClickHandler
    {
        public const float BaseWidth = 100, BaseHeight = 140;

        CardState card;
        public int CardId => card.id;
        Action<CardState> onHover;
        Action<CardState> onClick;

        /// <summary>
        /// Creates a card inside a square-ish cell so it can rotate when tapped without overlapping its neighbours.
        /// <paramref name="scale"/> 1 = 100×140 px card.
        /// </summary>
        public static CardWidget Create(Transform parent, CardState card, CardHighlight highlight, float scale,
            Action<CardState> onHover, Action<CardState> onClick, int stackCount = 1, string combatNote = null)
        {
            float w = BaseWidth * scale, h = BaseHeight * scale;
            var cell = Ui.Rect(parent, "Card " + card.id);
            Ui.Size(cell, h, h); // square cell: fits the card upright or tapped

            // Highlight border (behind the frame).
            var border = Ui.Panel(cell, "Highlight", HighlightColor(highlight));
            border.rectTransform.sizeDelta = new Vector2(w + 6, h + 6);
            border.enabled = highlight != CardHighlight.None;

            var frame = Ui.Panel(cell, "Frame", FrameColor(card));
            frame.rectTransform.sizeDelta = new Vector2(w, h);
            if (card.tapped)
            {
                frame.rectTransform.localRotation = Quaternion.Euler(0, 0, -90);
                border.rectTransform.localRotation = Quaternion.Euler(0, 0, -90);
            }

            var art = Ui.Rect(frame.transform, "Art").gameObject.AddComponent<RawImage>();
            Ui.Stretch(art.rectTransform, 2, 2, 2, 2);
            art.raycastTarget = false;
            art.enabled = false;

            // Text face, shown until the card image is available.
            var inner = Ui.Panel(frame.transform, "Inner", new Color(0.07f, 0.08f, 0.1f, 0.82f), false);
            Ui.Stretch(inner.rectTransform, 4 * scale, 4 * scale, 4 * scale, 4 * scale);

            float fs = Mathf.Max(9, 12 * scale);
            var name = Ui.Text(inner.transform, card.faceDown ? "Face-down" : card.name, fs, Theme.Text, TextAlignmentOptions.TopLeft, "Name");
            Ui.Stretch(name.rectTransform, 4, 0, 4, 3);
            name.fontStyle = FontStyles.Bold;

            if (!card.faceDown)
            {
                var type = Ui.Text(inner.transform, ShortType(card.typeLine), fs * 0.8f, Theme.TextDim, TextAlignmentOptions.MidlineLeft, "Type");
                Ui.Stretch(type.rectTransform, 4, 0, 4, 0);
                type.textWrappingMode = TextWrappingModes.NoWrap;
                type.rectTransform.anchorMin = new Vector2(0, 0.42f);
                type.rectTransform.anchorMax = new Vector2(1, 0.58f);

                if (!string.IsNullOrEmpty(card.manaCost) && card.manaCost != "no cost")
                {
                    var cost = Ui.Text(inner.transform, Icons.ManaCost(card.manaCost), fs * 0.85f, Theme.TextDim, TextAlignmentOptions.TopRight, "Cost");
                    Ui.Stretch(cost.rectTransform, 4, 0, 4, 0);
                    cost.rectTransform.anchorMin = new Vector2(0, 0.58f);
                    cost.rectTransform.anchorMax = new Vector2(1, 0.74f);
                }
            }

            // Live game info (stays visible over the image): counters, status, current P/T with damage.
            var sb = new StringBuilder();
            if (card.counters != null)
                foreach (var kv in card.counters) sb.Append(kv.Value).Append(' ').Append(CounterName(kv.Key)).Append("  ");
            if (card.summoningSick && card.IsCreature) sb.Append(Icons.Game(Icons.Hourglass, "#C9CED8")).Append(' ');
            if (sb.Length > 0 || card.IsCreature)
            {
                var bar = Ui.Panel(frame.transform, "Info", new Color(0, 0, 0, 0.72f), false);
                bar.rectTransform.anchorMin = Vector2.zero;
                bar.rectTransform.anchorMax = new Vector2(1, 0.18f);
                bar.rectTransform.offsetMin = new Vector2(2, 2);
                bar.rectTransform.offsetMax = new Vector2(-2, 0);
                var status = Ui.Text(bar.transform, sb.ToString().Trim(), fs * 0.75f, Theme.Text, TextAlignmentOptions.MidlineLeft, "Status");
                Ui.Stretch(status.rectTransform, 3, 0, 28 * scale, 0);
                status.textWrappingMode = TextWrappingModes.NoWrap;
                if (card.IsCreature)
                {
                    string pt = card.power + "/" + card.toughness;
                    if (card.damage > 0) pt += " <color=#F87171>(-" + card.damage + ")</color>";
                    var ptText = Ui.Text(bar.transform, pt, fs * 1.05f, Color.white, TextAlignmentOptions.MidlineRight, "PT");
                    Ui.Stretch(ptText.rectTransform, 2, 0, 3, 0);
                    ptText.fontStyle = FontStyles.Bold;
                    ptText.textWrappingMode = TextWrappingModes.NoWrap;
                }
            }

            if (!card.faceDown)
            {
                CardImages.Instance.Get(card.name, card.setCode, tex =>
                {
                    if (art == null) return; // widget was redrawn meanwhile
                    art.texture = tex;
                    art.enabled = true;
                    inner.gameObject.SetActive(false);
                });
            }

            if (stackCount > 1)
            {
                var badge = Ui.Panel(frame.transform, "Count", Theme.Accent, false);
                badge.rectTransform.anchorMin = badge.rectTransform.anchorMax = new Vector2(1, 1);
                badge.rectTransform.sizeDelta = new Vector2(30 * scale + 8, 18 * scale + 4);
                badge.rectTransform.anchoredPosition = new Vector2(-4, -4);
                var t = Ui.Text(badge.transform, "×" + stackCount, fs, Color.white, TextAlignmentOptions.Center);
                Ui.Stretch(t.rectTransform);
            }

            if (combatNote != null)
            {
                var strip = Ui.Panel(frame.transform, "Combat", new Color(0.55f, 0.1f, 0.12f, 0.95f), false);
                strip.rectTransform.anchorMin = new Vector2(0, 0.4f);
                strip.rectTransform.anchorMax = new Vector2(1, 0.6f);
                strip.rectTransform.offsetMin = strip.rectTransform.offsetMax = Vector2.zero;
                var t = Ui.Text(strip.transform, CombatIcon(combatNote), fs * 1.1f, Color.white, TextAlignmentOptions.Center);
                Ui.Stretch(t.rectTransform, 2, 0, 2, 0);
                t.fontStyle = FontStyles.Bold;
            }

            string badgeText = HighlightBadge(highlight);
            if (badgeText != null)
            {
                var hb = Ui.Panel(frame.transform, "Badge", HighlightColor(highlight), false);
                hb.rectTransform.anchorMin = new Vector2(0, 1);
                hb.rectTransform.anchorMax = new Vector2(1, 1);
                hb.rectTransform.pivot = new Vector2(0.5f, 0);
                hb.rectTransform.sizeDelta = new Vector2(0, 14 * scale + 4);
                hb.rectTransform.anchoredPosition = Vector2.zero;
                var t = Ui.Text(hb.transform, badgeText, fs * 0.8f, highlight == CardHighlight.Chosen ? Color.black : Color.white, TextAlignmentOptions.Center);
                Ui.Stretch(t.rectTransform);
                t.fontStyle = FontStyles.Bold;
            }

            // Raycast target for hover/click covering the whole cell.
            var hit = cell.gameObject.AddComponent<Image>();
            hit.color = new Color(0, 0, 0, 0);

            var w2 = cell.gameObject.AddComponent<CardWidget>();
            w2.card = card;
            w2.onHover = onHover;
            w2.onClick = onClick;
            return w2;
        }

        public void OnPointerEnter(PointerEventData e) => onHover?.Invoke(card);
        public void OnPointerExit(PointerEventData e) { }
        public void OnPointerClick(PointerEventData e)
        {
            if (e.button == PointerEventData.InputButton.Left) onClick?.Invoke(card);
        }

        static string CombatIcon(string note)
        {
            switch (note)
            {
                case "ATTACKING": return Icons.Game(Icons.Sword);
                case "BLOCKING": return Icons.Game(Icons.Shield);
                case "BLOCKED": return Icons.Game(Icons.Sword) + " " + Icons.Game(Icons.Shield);
                default: return note;
            }
        }

        public static Color HighlightColor(CardHighlight h)
        {
            switch (h)
            {
                case CardHighlight.Playable: return Theme.Playable;
                case CardHighlight.AutoTap: return Theme.AutoTap;
                case CardHighlight.Selectable: return Theme.Selectable;
                case CardHighlight.Chosen: return Theme.Chosen;
                default: return Color.clear;
            }
        }

        static string HighlightBadge(CardHighlight h)
        {
            switch (h)
            {
                case CardHighlight.AutoTap: return Icons.Mana(Icons.Tap);
                case CardHighlight.Selectable: return Icons.Game(Icons.Target);
                case CardHighlight.Chosen: return Icons.Game(Icons.Target);
                default: return null; // "playable" is the common case: border only, plus the inspector says so
            }
        }

        public static Color FrameColor(CardState c)
        {
            if (c.faceDown) return Theme.CardColorless;
            string cost = c.manaCost ?? "";
            var colors = "WUBRG".Where(ch => cost.Contains(ch)).ToList();
            if (colors.Count == 0)
                return c.IsLand ? Theme.CardLand : Theme.CardColorless;
            if (colors.Count > 1) return Theme.CardGold;
            switch (colors[0])
            {
                case 'W': return Theme.CardWhite;
                case 'U': return Theme.CardBlue;
                case 'B': return Theme.CardBlack;
                case 'R': return Theme.CardRed;
                default: return Theme.CardGreen;
            }
        }

        static string ShortType(string typeLine)
        {
            if (string.IsNullOrEmpty(typeLine)) return "";
            int dash = typeLine.IndexOf(" - ", StringComparison.Ordinal);
            return dash > 0 ? typeLine.Substring(0, dash) : typeLine;
        }

        static string CounterName(string forgeName)
        {
            switch (forgeName)
            {
                case "P1P1": return "+1/+1";
                case "M1M1": return "-1/-1";
                default: return forgeName.ToLowerInvariant();
            }
        }
    }
}
