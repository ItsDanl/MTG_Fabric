using System.Collections.Generic;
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
    /// One card on screen, kept for as long as the card is shown (see <see cref="CardPool"/>) and re-bound in place.
    /// Layers: the cell (placed by the layout) → Motion (slides the card from where it was) → Highlight + Frame
    /// (card visuals; the hand fans them, tapping turns them).
    /// The Forge highlight (blue playable / amber auto-tap / rose selectable / white chosen) comes with an icon badge,
    /// so colour is never the only signal. Hover shows the card in the inspector; click sends selectCard.
    /// </summary>
    public sealed class CardWidget : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, IPointerClickHandler,
        IPointerDownHandler, IPointerUpHandler
    {
        public const float BaseWidth = 100, BaseHeight = 140;
        /// <summary>Every card this widget stands for (a pile of identical cards), set by the table.</summary>
        public List<int> PileIds = new List<int>();
        const float Ease = 14f;

        CardState card;
        public int CardId => card.id;
        public CardState Card => card;
        Action<CardState> onHover;
        Action<CardState> onClick;
        RectTransform motion;
        string boundKey;
        float tapAngle, shownTapAngle;
        Vector2 motionOffset;
        float shakeAge = -1;

        /// <summary>Right mouse button held on a card: show it large (Arena-style zoom); released: hide.</summary>
        public static event Action<CardState> ZoomStarted;
        public static event Action ZoomEnded;

        /// <summary>A short sideways shake (e.g. Forge refused the click).</summary>
        public void Shake() => shakeAge = 0;

        /// <summary>The layer that moves the card's visuals (for animations and hand poses).</summary>
        public RectTransform Motion => motion;

        /// <summary>Creates and binds a card (for one-off use, e.g. in popups).</summary>
        public static CardWidget Create(Transform parent, CardState card, CardHighlight highlight, float scale,
            Action<CardState> onHover, Action<CardState> onClick, int stackCount = 1, string combatNote = null)
        {
            var w = CreateEmpty(parent, card.id, onHover, onClick);
            w.Bind(card, highlight, scale, stackCount, combatNote);
            return w;
        }

        public static CardWidget CreateEmpty(Transform parent, int id, Action<CardState> onHover, Action<CardState> onClick)
        {
            var cell = Ui.Rect(parent, "Card " + id);
            var hit = cell.gameObject.AddComponent<Image>(); // raycast target for hover/click covering the whole cell
            hit.color = new Color(0, 0, 0, 0);
            var w = cell.gameObject.AddComponent<CardWidget>();
            w.motion = Ui.Rect(cell, "Motion");
            w.onHover = onHover;
            w.onClick = onClick;
            return w;
        }

        public void SetHandlers(Action<CardState> hover, Action<CardState> click)
        {
            onHover = hover;
            onClick = click;
        }

        /// <summary>Shows this card state; rebuilds the visuals only if something visible changed.</summary>
        public void Bind(CardState c, CardHighlight highlight, float scale, int stackCount = 1, string combatNote = null)
        {
            card = c;
            name = "Card " + c.id;
            string key = string.Join("|", c.name, c.setCode, c.faceDown, c.power, c.toughness, c.damage, c.summoningSick,
                c.keywords == null ? "" : string.Join(",", c.keywords),
                c.counters == null ? "" : string.Join(",", c.counters.Select(k => k.Key + k.Value)), highlight, scale, stackCount, combatNote);
            bool wasTapped = tapAngle != 0;
            tapAngle = c.tapped ? -90 : 0;
            if (boundKey != null && c.tapped && !wasTapped) Sfx.Play("tap");
            if (key == boundKey) return;
            boundKey = key;
            Ui.Clear(motion);
            Build(c, highlight, scale, stackCount, combatNote);
        }

        /// <summary>Starts the card's visuals at a world position; they ease into place.</summary>
        public void SlideFrom(Vector3 worldPosition)
        {
            Vector2 here = ((RectTransform)transform.parent).InverseTransformPoint(transform.position);
            Vector2 there = ((RectTransform)transform.parent).InverseTransformPoint(worldPosition);
            motionOffset = there - here;
            motion.anchoredPosition = motionOffset;
        }

        void Update()
        {
            float t = 1f - Mathf.Exp(-Ease * Time.unscaledDeltaTime);
            motionOffset = Vector2.Lerp(motionOffset, Vector2.zero, t);
            if (motionOffset.sqrMagnitude < 0.25f) motionOffset = Vector2.zero;
            float shake = 0;
            if (shakeAge >= 0)
            {
                shakeAge += Time.unscaledDeltaTime;
                shake = shakeAge > 0.3f ? 0 : Mathf.Sin(shakeAge * 60) * 10 * (1 - shakeAge / 0.3f);
                if (shakeAge > 0.3f) shakeAge = -1;
            }
            motion.anchoredPosition = motionOffset + new Vector2(shake, 0);
            if (!Mathf.Approximately(shownTapAngle, tapAngle))
            {
                shownTapAngle = Mathf.Lerp(shownTapAngle, tapAngle, t);
                if (Mathf.Abs(shownTapAngle - tapAngle) < 0.5f) shownTapAngle = tapAngle;
                if (GetComponent<HandCard>() == null)
                    foreach (Transform v in motion) v.localRotation = Quaternion.Euler(0, 0, shownTapAngle);
            }
        }

        void Build(CardState card, CardHighlight highlight, float scale, int stackCount, string combatNote)
        {
            float w = BaseWidth * scale, h = BaseHeight * scale;
            Ui.Size((RectTransform)transform, h, h); // square cell: fits the card upright or tapped
            Transform cell = motion;

            // Depth: a soft shadow under every card (deeper for flyers, which hover above the table).
            bool flying = card.HasKeyword("Flying") && !card.faceDown;
            var shadow = Ui.Panel(cell, "Shadow", new Color(0, 0, 0, flying ? 0.5f : 0.6f), false);
            shadow.sprite = Theme.Soft;
            shadow.type = Image.Type.Sliced;
            shadow.rectTransform.sizeDelta = new Vector2(w + 14 * scale, h + 14 * scale);
            shadow.rectTransform.anchoredPosition = flying ? new Vector2(9, -14) * scale : new Vector2(2, -5) * scale;

            KeywordEffects(cell, card, w, h);
            CombatGlow(cell, combatNote, w, h);

            // Highlight: a glow around the card (behind the frame), never a hard border.
            var border = Ui.Panel(cell, "Highlight", HighlightColor(highlight), false);
            border.sprite = Theme.Soft;
            border.type = Image.Type.Sliced;
            border.rectTransform.sizeDelta = new Vector2(w + 26, h + 26);
            border.enabled = highlight != CardHighlight.None;
            if (border.enabled) border.gameObject.AddComponent<Pulse>();

            var frame = Ui.Panel(cell, "Frame", FrameColor(card));
            Ui.Round(frame);
            frame.pixelsPerUnitMultiplier = 3.2f / Mathf.Max(0.5f, scale); // corner radius follows the card size
            frame.rectTransform.sizeDelta = new Vector2(w, h);
            frame.gameObject.AddComponent<Mask>(); // rounded corners for the art too
            frame.rectTransform.localRotation = border.rectTransform.localRotation = shadow.rectTransform.localRotation = Quaternion.Euler(0, 0, shownTapAngle);

            var art = Ui.Rect(frame.transform, "Art").gameObject.AddComponent<RawImage>();
            Ui.Stretch(art.rectTransform, 0, 0, 0, 0);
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
                    frame.color = new Color(0.04f, 0.04f, 0.05f); // the printed card has its own border
                });
            }

            if (stackCount > 1)
            {
                var badge = Ui.Round(Ui.Panel(frame.transform, "Count", new Color(0.05f, 0.06f, 0.08f, 0.9f), false));
                badge.rectTransform.anchorMin = badge.rectTransform.anchorMax = new Vector2(1, 1);
                badge.rectTransform.sizeDelta = new Vector2(30 * scale + 8, 18 * scale + 4);
                badge.rectTransform.anchoredPosition = new Vector2(-6, -6);
                var t = Ui.Text(badge.transform, "×" + stackCount, fs, Color.white, TextAlignmentOptions.Center);
                Ui.Stretch(t.rectTransform);
            }

            if (card.keywords != null && !card.faceDown)
            {
                var icons = new StringBuilder();
                foreach (string k in card.keywords)
                    if (Icons.KeywordIcons.TryGetValue(k, out var glyph)) icons.Append(Icons.Game(glyph)).Append('\n');
                if (icons.Length > 0)
                {
                    var column = Ui.Panel(frame.transform, "Keywords", new Color(0, 0, 0, 0.6f), false);
                    column.rectTransform.anchorMin = new Vector2(0, 0.2f);
                    column.rectTransform.anchorMax = new Vector2(0, 0.85f);
                    column.rectTransform.pivot = new Vector2(0, 0.5f);
                    column.rectTransform.sizeDelta = new Vector2(16 * scale + 6, 0);
                    var t = Ui.Text(column.transform, icons.ToString().TrimEnd(), fs * 0.95f, Color.white, TextAlignmentOptions.Top, "Icons");
                    Ui.Stretch(t.rectTransform, 1, 2, 1, 2);
                    t.overflowMode = TextOverflowModes.Truncate;
                }
            }

            if (combatNote != null)
            {
                // A round medallion on the card's top edge: sword (attacking), shield (blocking), both (blocked).
                bool attack = combatNote != "BLOCKING";
                float d = Mathf.Max(22, 30 * scale);
                var medal = Ui.Panel(cell, "Combat", attack ? Theme.Hex("#B83A2E") : Theme.Hex("#2F6FB8"), false);
                medal.sprite = Theme.Circle;
                medal.rectTransform.sizeDelta = new Vector2(d, d);
                medal.rectTransform.anchoredPosition = new Vector2(0, h / 2 - d * 0.15f);
                var ring = medal.gameObject.AddComponent<Outline>();
                ring.effectColor = new Color(0, 0, 0, 0.7f);
                ring.effectDistance = new Vector2(1.5f, -1.5f);
                var t = Ui.Text(medal.transform, CombatIcon(combatNote), d * 0.5f, Color.white, TextAlignmentOptions.Center);
                Ui.Stretch(t.rectTransform);
                t.textWrappingMode = TextWrappingModes.NoWrap;
            }

            string badgeText = HighlightBadge(highlight);
            if (badgeText != null)
            {
                // Outside the frame's rounded mask: a medallion centred on the card's bottom edge.
                float d = Mathf.Max(22, 26 * scale);
                var hb = Ui.Panel(cell, "Badge", HighlightColor(highlight), false);
                hb.sprite = Theme.Circle;
                hb.rectTransform.sizeDelta = new Vector2(d, d);
                hb.rectTransform.anchoredPosition = new Vector2(0, -h / 2 + 2);
                var t = Ui.Text(hb.transform, badgeText, d * 0.55f, highlight == CardHighlight.Chosen ? Theme.Hex("#2A1606") : Color.black, TextAlignmentOptions.Center);
                t.overflowMode = TextOverflowModes.Overflow;
                Ui.Stretch(t.rectTransform);
                t.fontStyle = FontStyles.Bold;
            }

        }

        /// <summary>Any card under the pointer (for the floating preview), and when it leaves.</summary>
        public static event Action<CardWidget> HoverStarted;
        public static event Action<CardWidget> HoverEnded;

        public void OnPointerEnter(PointerEventData e)
        {
            onHover?.Invoke(card);
            HoverStarted?.Invoke(this);
        }

        public void OnPointerDown(PointerEventData e)
        {
            if (e.button == PointerEventData.InputButton.Right) ZoomStarted?.Invoke(card);
        }

        public void OnPointerUp(PointerEventData e)
        {
            if (e.button == PointerEventData.InputButton.Right) ZoomEnded?.Invoke();
        }
        public void OnPointerExit(PointerEventData e) => HoverEnded?.Invoke(this);
        public void OnPointerClick(PointerEventData e)
        {
            // Unity still sends the click at the end of a drag; the drag handler decides that gesture.
            if (e.button == PointerEventData.InputButton.Left && !e.dragging) onClick?.Invoke(card);
        }

        /// <summary>
        /// Keyword effects behind/around the card (design doc): flying = lifted with a shadow, deathtouch = green glow,
        /// lifelink = gold glow, hexproof = blue, shroud = grey, indestructible = gold outline, menace = red at the base,
        /// haste = speed streaks. Every keyword also gets an icon (added in Build), so colour is never the only signal.
        /// </summary>
        static void KeywordEffects(Transform cell, CardState c, float w, float h)
        {
            if (c.keywords == null || c.faceDown) return;
            Color? glow = c.HasKeyword("Deathtouch") ? new Color(0.25f, 0.9f, 0.35f, 0.55f)
                : c.HasKeyword("Lifelink") ? new Color(1f, 0.82f, 0.3f, 0.5f)
                : c.HasKeyword("Hexproof") ? new Color(0.35f, 0.65f, 1f, 0.5f)
                : c.HasKeyword("Shroud") ? new Color(0.7f, 0.72f, 0.75f, 0.45f)
                : (Color?)null;
            if (glow != null)
            {
                var g = Ui.Panel(cell, "Glow", glow.Value, false);
                g.sprite = Theme.Soft;
                g.type = Image.Type.Sliced;
                g.rectTransform.sizeDelta = new Vector2(w + 24, h + 24);
                g.gameObject.AddComponent<Pulse>();
            }
            if (c.HasKeyword("Indestructible"))
            {
                var o = Ui.Panel(cell, "Indestructible", new Color(0.95f, 0.78f, 0.3f, 0.95f), false);
                Ui.Round(o);
                o.rectTransform.sizeDelta = new Vector2(w + 6, h + 6);
            }
            if (c.HasKeyword("Menace"))
            {
                var m = Ui.Panel(cell, "Menace", new Color(0.8f, 0.12f, 0.12f, 0.6f), false);
                m.sprite = Theme.Soft;
                m.type = Image.Type.Sliced;
                m.rectTransform.sizeDelta = new Vector2(w + 14, h * 0.3f);
                m.rectTransform.anchoredPosition = new Vector2(0, -h * 0.42f);
            }
            if (c.HasKeyword("Haste"))
                for (int i = 0; i < 3; i++)
                {
                    var streak = Ui.Panel(cell, "Haste", new Color(1, 1, 1, 0.35f - 0.08f * i), false);
                    streak.rectTransform.sizeDelta = new Vector2(16 + 6 * i, 2);
                    streak.rectTransform.anchoredPosition = new Vector2(-w / 2 - 12 - 4 * i, (i - 1) * h * 0.22f);
                }
        }

        /// <summary>Combat role as light on the table under the card: red-orange attacking, blue blocking.</summary>
        static void CombatGlow(Transform cell, string note, float w, float h)
        {
            if (note == null) return;
            var color = note == "BLOCKING" ? new Color(0.3f, 0.6f, 1f, 0.75f) : new Color(1f, 0.38f, 0.18f, 0.8f);
            var g = Ui.Panel(cell, "Combat Glow", color, false);
            g.sprite = Theme.Soft;
            g.type = Image.Type.Sliced;
            g.rectTransform.sizeDelta = new Vector2(w + 34, h + 34);
            g.gameObject.AddComponent<Pulse>();
        }

        static string CombatIcon(string note)
        {
            switch (note)
            {
                case "ATTACKING": return Icons.Game(Icons.Sword);
                case "BLOCKING": return Icons.Game(Icons.Shield);
                case "BLOCKED": return Icons.Game(Icons.CrossedSwords);
                default: return note;
            }
        }

        public static Color HighlightColor(CardHighlight h)
        {
            switch (h)
            {
                case CardHighlight.Playable: return Theme.Hex("#7FD8FF");
                case CardHighlight.AutoTap: return Theme.AutoTap;
                case CardHighlight.Selectable: return Theme.Selectable;
                case CardHighlight.Chosen: return Theme.Gold;
                default: return Color.clear;
            }
        }

        static string HighlightBadge(CardHighlight h)
        {
            switch (h)
            {
                case CardHighlight.AutoTap: return Icons.Mana(Icons.Tap);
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
