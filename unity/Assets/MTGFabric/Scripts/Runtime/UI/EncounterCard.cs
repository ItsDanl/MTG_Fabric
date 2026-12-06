using System.Collections.Generic;
using MTGFabric.Campaign;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace MTGFabric.UI
{
    /// <summary>
    /// An encounter card drawn like a Magic card: name and mana-cost corner (the enemy's colours), the art (a real
    /// card's art crop from Scryfall, the kind's icon until it arrives), a type line with the kind's symbol, the rules
    /// box (what happens, what you win) and, for fights, the enemy's life in the corner box. The frame colour says the
    /// kind at a glance. Built at any width (everything scales with it), so the same face is the vote card, the hover
    /// preview's big picture and the room's banner.
    /// </summary>
    public static class EncounterCard
    {
        /// <summary>Card proportions (63 × 88 mm, like the other cards on screen).</summary>
        public const float Ratio = CardWidget.BaseHeight / CardWidget.BaseWidth;

        public struct Look
        {
            public Color frame, trim;
            public string glyph;
        }

        static readonly Dictionary<string, Look> Looks = new Dictionary<string, Look>
        {
            [Encounter.Kinds.Battle] = new Look { frame = Theme.Hex("#7E3328"), trim = Theme.Hex("#D9826F"), glyph = Icons.CrossedSwords },
            [Encounter.Kinds.Elite] = new Look { frame = Theme.Hex("#5B3380"), trim = Theme.Hex("#C59BEF"), glyph = Icons.Skull },
            [Encounter.Kinds.Boss] = new Look { frame = Theme.Hex("#2B1114"), trim = Theme.Hex("#E8B85A"), glyph = Icons.Crown },
            [Encounter.Kinds.Treasure] = new Look { frame = Theme.Hex("#8C6A22"), trim = Theme.Hex("#F2D48A"), glyph = Icons.Shield },
            [Encounter.Kinds.Campfire] = new Look { frame = Theme.Hex("#8E4A1F"), trim = Theme.Hex("#F0A766"), glyph = Icons.Sun },
            [Encounter.Kinds.Event] = new Look { frame = Theme.Hex("#2C5482"), trim = Theme.Hex("#8DB8EA"), glyph = Icons.Scroll },
            [Encounter.Kinds.Mystery] = new Look { frame = Theme.Hex("#3A3F4B"), trim = Theme.Hex("#AEB6C6"), glyph = Icons.MoonSun },
            [Encounter.Kinds.Shop] = new Look { frame = Theme.Hex("#1F5E5A"), trim = Theme.Hex("#86D6C8"), glyph = Icons.Cards },
        };

        public static Look LookOf(string kind) => kind != null && Looks.TryGetValue(kind, out var l) ? l : Looks[Encounter.Kinds.Event];

        /// <summary>Hex colour (for rich text) of a kind's trim.</summary>
        public static string TrimHex(string kind) => "#" + ColorUtility.ToHtmlStringRGB(LookOf(kind).trim);

        /// <summary>
        /// Builds the card inside <paramref name="parent"/> at <paramref name="width"/> (height follows). Returns the
        /// card's root (pivot centre). <paramref name="hidden"/> draws the Uncharted Path's face (no peeking).
        /// </summary>
        public static RectTransform Build(Transform parent, Encounter e, EncounterText text, float width)
        {
            float k = width / 250f; // every size below is for a 250-wide card
            float height = width * Ratio;
            var look = LookOf(e.kind);

            // Frame: the kind's colour with a thin light trim, rounded corners.
            var frame = Ui.Round(Ui.Panel(parent, "Encounter " + text.title, look.frame));
            var root = frame.rectTransform;
            root.anchorMin = root.anchorMax = root.pivot = new Vector2(0.5f, 0.5f);
            root.sizeDelta = new Vector2(width, height);
            var le = frame.gameObject.AddComponent<LayoutElement>();
            le.preferredWidth = width;
            le.preferredHeight = height;
            var trim = frame.gameObject.AddComponent<Outline>();
            trim.effectColor = new Color(look.trim.r, look.trim.g, look.trim.b, 0.55f);
            trim.effectDistance = new Vector2(1.5f * k, -1.5f * k);
            // A faint inner bevel: lighter at the top.
            var sheen = Ui.Panel(root, "Sheen", new Color(1, 1, 1, 0.06f), false);
            sheen.sprite = Theme.Soft;
            sheen.type = Image.Type.Sliced;
            Ui.Anchor(sheen.rectTransform, 0, 0.55f, 1, 1);

            // Title bar.
            var titleBar = Ui.Round(Ui.Panel(root, "Title", Color.Lerp(look.frame, Color.black, 0.45f), false));
            Ui.Anchor(titleBar.rectTransform, 0.045f, 0.885f, 0.955f, 0.965f);
            var titleEdge = titleBar.gameObject.AddComponent<Outline>();
            titleEdge.effectColor = new Color(look.trim.r, look.trim.g, look.trim.b, 0.35f);
            var title = Ui.Text(titleBar.transform, text.title, 15.5f * k, Theme.Hex("#F6EEDC"), TextAlignmentOptions.MidlineLeft);
            if (Theme.Display != null) title.font = Theme.Display;
            title.fontStyle = FontStyles.Bold;
            title.textWrappingMode = TextWrappingModes.NoWrap;
            title.overflowMode = TextOverflowModes.Ellipsis;
            title.enableAutoSizing = true;
            title.fontSizeMin = 10 * k;
            title.fontSizeMax = 15.5f * k;
            title.raycastTarget = false;
            float costWidth = text.cost.Length / 3f * 17 * k;
            Ui.Stretch(title.rectTransform, 9 * k, 0, 9 * k + costWidth, 0);
            if (text.cost.Length > 0)
            {
                var cost = Ui.Text(titleBar.transform, Icons.ManaCost(text.cost), 14 * k, Color.white, TextAlignmentOptions.MidlineRight);
                Ui.Stretch(cost.rectTransform, 0, 0, 7 * k, 0);
                cost.raycastTarget = false;
            }

            // Art window: the kind's icon on a dark gradient, then the art fades in over it.
            var window = Ui.Panel(root, "Art", Color.Lerp(look.frame, Color.black, 0.7f), false);
            Ui.Anchor(window.rectTransform, 0.06f, 0.5f, 0.94f, 0.875f);
            window.gameObject.AddComponent<RectMask2D>();
            var glow = Ui.Panel(window.rectTransform, "Glow", new Color(look.trim.r, look.trim.g, look.trim.b, 0.18f), false);
            glow.sprite = Theme.Dot;
            Ui.Stretch(glow.rectTransform, -20 * k, -20 * k, -20 * k, -20 * k);
            var icon = Ui.Text(window.rectTransform, Icons.Game(look.glyph), 64 * k, new Color(look.trim.r, look.trim.g, look.trim.b, 0.75f), TextAlignmentOptions.Center);
            Ui.Stretch(icon.rectTransform);
            icon.raycastTarget = false;
            if (e.kind == Encounter.Kinds.Mystery)
            {
                var q = Ui.Text(window.rectTransform, "?", 96 * k, new Color(1, 1, 1, 0.85f), TextAlignmentOptions.Center);
                if (Theme.Display != null) q.font = Theme.Display;
                Ui.Stretch(q.rectTransform);
                q.raycastTarget = false;
                icon.color = new Color(look.trim.r, look.trim.g, look.trim.b, 0.25f);
            }
            if (!string.IsNullOrEmpty(e.art))
            {
                var art = Ui.Rect(window.rectTransform, "Picture").gameObject.AddComponent<RawImage>();
                art.raycastTarget = false;
                art.color = new Color(1, 1, 1, 0);
                var fitter = art.gameObject.AddComponent<AspectRatioFitter>();
                fitter.aspectMode = AspectRatioFitter.AspectMode.EnvelopeParent;
                fitter.aspectRatio = 626f / 457f; // Scryfall's art crops
                var fade = art.gameObject.AddComponent<FadeInGraphic>();
                bool mystery = e.kind == Encounter.Kinds.Mystery;
                Cards.CardImages.Instance.Get(e.art, null, tex =>
                {
                    if (art == null) return;
                    art.texture = tex;
                    fitter.aspectRatio = tex.height > 0 ? (float)tex.width / tex.height : fitter.aspectRatio;
                    fade.Target = mystery ? 0.35f : 1f; // the unknown road stays in mist
                    if (mystery) art.color = new Color(0.55f, 0.6f, 0.75f, 0);
                }, art: true);
                if (e.kind == Encounter.Kinds.Mystery) art.transform.SetSiblingIndex(1); // the "?" stays on top
            }
            // Darken the art's bottom edge so the type line reads as its own band.
            var vignette = Ui.Panel(window.rectTransform, "Vignette", new Color(0, 0, 0, 0.35f), false);
            vignette.sprite = Theme.Soft;
            vignette.type = Image.Type.Sliced;
            Ui.Anchor(vignette.rectTransform, -0.1f, -0.25f, 1.1f, 0.18f);

            if (e.hunting)
            {
                var ribbon = Ui.Panel(window.rectTransform, "Hunting", Theme.Hex("#B3261E"), false);
                var rrt = ribbon.rectTransform;
                rrt.anchorMin = rrt.anchorMax = rrt.pivot = new Vector2(0, 1);
                rrt.sizeDelta = new Vector2(150 * k, 20 * k);
                rrt.anchoredPosition = new Vector2(-34 * k, -22 * k);
                rrt.localRotation = Quaternion.Euler(0, 0, 32);
                var rt = Ui.Text(rrt, "HUNTING", 10.5f * k, Color.white, TextAlignmentOptions.Center);
                Ui.Stretch(rt.rectTransform);
                rt.characterSpacing = 6;
                rt.fontStyle = FontStyles.Bold;
                rt.raycastTarget = false;
            }

            // Type line, with the kind's symbol where a set symbol would be.
            var typeBar = Ui.Round(Ui.Panel(root, "Type", Color.Lerp(look.frame, Color.black, 0.45f), false));
            Ui.Anchor(typeBar.rectTransform, 0.045f, 0.425f, 0.955f, 0.49f);
            var type = Ui.Text(typeBar.transform, text.type, 11.5f * k, Theme.Hex("#EDE3CC"), TextAlignmentOptions.MidlineLeft);
            type.textWrappingMode = TextWrappingModes.NoWrap;
            type.overflowMode = TextOverflowModes.Ellipsis;
            type.raycastTarget = false;
            Ui.Stretch(type.rectTransform, 9 * k, 0, 26 * k, 0);
            var symbol = Ui.Text(typeBar.transform, Icons.Game(look.glyph), 13 * k, look.trim, TextAlignmentOptions.MidlineRight);
            Ui.Stretch(symbol.rectTransform, 0, 0, 8 * k, 0);
            symbol.raycastTarget = false;

            // Rules box: parchment-dark, the rules then the flavour in italics. Shrinks to fit.
            var box = Ui.Round(Ui.Panel(root, "Rules", Theme.Hex("#14171E"), false));
            Ui.Anchor(box.rectTransform, 0.06f, 0.055f, 0.94f, 0.41f);
            string body = Icons.Symbols(text.rules ?? "");
            if (!string.IsNullOrEmpty(text.flavor)) body += "\n<size=88%><i><color=#9AA3B5>" + text.flavor + "</color></i></size>";
            var rules = Ui.Text(box.transform, body, 12 * k, Theme.Hex("#E6E1D3"), TextAlignmentOptions.TopLeft);
            Ui.Stretch(rules.rectTransform, 9 * k, (text.life > 0 ? 16 : 6) * k, 9 * k, 7 * k);
            rules.enableAutoSizing = true;
            rules.fontSizeMin = 7.5f * k;
            rules.fontSizeMax = 12 * k;
            rules.lineSpacing = -4;
            rules.paragraphSpacing = 3 * k;
            rules.raycastTarget = false;

            // Life box (fights): where power/toughness would be.
            if (text.life > 0)
            {
                var lifeBox = Ui.Round(Ui.Panel(root, "Life", Color.Lerp(look.frame, Color.black, 0.25f), false));
                var lrt = lifeBox.rectTransform;
                lrt.anchorMin = lrt.anchorMax = lrt.pivot = new Vector2(1, 0);
                lrt.sizeDelta = new Vector2(64 * k, 24 * k);
                lrt.anchoredPosition = new Vector2(-8 * k, 7 * k);
                var edge = lifeBox.gameObject.AddComponent<Outline>();
                edge.effectColor = new Color(look.trim.r, look.trim.g, look.trim.b, 0.7f);
                var life = Ui.Text(lrt, Icons.Game(Icons.Heart, "#E5484D") + " " + text.life, 14 * k, Color.white, TextAlignmentOptions.Center);
                Ui.Stretch(life.rectTransform);
                life.fontStyle = FontStyles.Bold;
                life.raycastTarget = false;
            }
            return root;
        }

        /// <summary>The hover preview's data for an encounter card: the card's words, its notes as keyword boxes.</summary>
        public static Protocol.CardState Info(Encounter e, EncounterText t)
        {
            var card = new Protocol.CardState
            {
                id = -1_000_000 - e.id,
                name = "encounter:" + e.id + ":" + e.kind + ":" + t.title,
                typeLine = t.type,
                text = "<color=#F2E6C9><b>" + t.title + "</b></color>\n<color=#8A93A6>" + t.type + "</color>\n" + t.rules +
                       (string.IsNullOrEmpty(t.flavor) ? "" : "\n<i><color=#9AA3B5>" + t.flavor + "</color></i>"),
                reminders = new List<Protocol.KeywordReminder>(),
            };
            foreach (var (title, body) in t.notes)
                card.reminders.Add(new Protocol.KeywordReminder { title = title, text = body });
            return card;
        }
    }

    /// <summary>Fades a picture in once it has its texture (art arriving from Scryfall).</summary>
    public sealed class FadeInGraphic : MonoBehaviour
    {
        /// <summary>Alpha to fade to; negative = not yet (waiting for the picture).</summary>
        public float Target = -1;
        Graphic g;

        void Update()
        {
            if (Target < 0) return;
            if (g == null) g = GetComponent<Graphic>();
            var c = g.color;
            c.a = Mathf.MoveTowards(c.a, Target, Time.unscaledDeltaTime * 3f);
            g.color = c;
            if (Mathf.Approximately(c.a, Target)) enabled = false;
        }
    }
}
