using MTGFabric.Cards;
using MTGFabric.Protocol;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace MTGFabric.UI
{
    /// <summary>The upper part of a player's banner: art, round picture with its border, name and title. Drawn the same
    /// in the lobby and in the Personalize preview.</summary>
    public static class PlayerBanner
    {
        /// <param name="fallbackArt">The card whose art stands in when they never picked a picture (their commander).</param>
        /// <param name="line">Small words under the name, when they have no title.</param>
        public static void Head(RectTransform banner, PlayerProfile profile, string name, string line, string fallbackArt, float width)
        {
            var picture = profile?.picture;
            bool portrait = !string.IsNullOrEmpty(picture?.card);
            var backdrop = !string.IsNullOrEmpty(profile?.banner?.card) ? profile.banner : portrait ? picture : null;
            float artHeight = portrait ? 270 : 390;
            var artBox = Ui.Panel(banner, "Art box", Flat.Field, false);
            Flat.Across(artBox, 0, artHeight);
            Art(CoverArt.Create(artBox.transform, "Art"), backdrop?.card ?? fallbackArt);
            if (portrait) Portrait(banner, picture.card, profile.border, Mathf.Min(214, width / 1.5f), new Vector2(0, -artHeight));

            var who = Flat.Title(banner, name, 42, TextAlignmentOptions.Center, "Player name");
            who.enableAutoSizing = true;
            who.fontSizeMin = 24;
            who.fontSizeMax = 42;
            Flat.Across(who, 410, 54, 16, 16);
            string title = ProfileLook.Title(profile?.title);
            Flat.Across(Flat.Line(banner, title.Length > 0 ? title : line, 22, Flat.Dim, TextAlignmentOptions.Center, "Title"), 464, 32, 16, 16);
        }

        /// <summary>A round picture inside its border; <paramref name="at"/> counts from the parent's top middle.</summary>
        public static void Portrait(Transform parent, string card, string border, float size, Vector2 at)
        {
            Art(CoverArt.Create(Disc(parent, "Picture", Flat.Field, size, at, true), "Face"), card);
            var ring = Ui.Panel(parent, "Border", Color.white, false);
            ring.sprite = ProfileLook.Border(border);
            Middle(ring.rectTransform, size * ProfileLook.BorderScale, at);
        }

        /// <summary>A plain thin ring over the edge of a round picture, for lists of them.</summary>
        public static void Edge(Transform parent, Color color, float size, Vector2 at)
        {
            var ring = Ui.Panel(parent, "Edge", color, false);
            ring.sprite = ProfileLook.Edge;
            Middle(ring.rectTransform, size * ProfileLook.BorderScale, at);
        }

        /// <summary>A filled circle; with <paramref name="mask"/> what's put in it is cut to the circle.</summary>
        public static RectTransform Disc(Transform parent, string name, Color color, float size, Vector2 at, bool mask = false)
        {
            var disc = Ui.Panel(parent, name, color, false);
            disc.sprite = Theme.Circle;
            if (mask) disc.gameObject.AddComponent<Mask>();
            return Middle(disc.rectTransform, size, at);
        }

        static RectTransform Middle(RectTransform rt, float size, Vector2 at)
        {
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 1);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = at;
            rt.sizeDelta = new Vector2(size, size);
            return rt;
        }

        /// <summary>Shows a card's art when it arrives (from Scryfall, or this PC's copy).</summary>
        public static void Art(RawImage view, string card)
        {
            if (string.IsNullOrEmpty(card)) return;
            CardImages.Instance.Get(card, null, tex =>
            {
                if (view == null || tex == null) return;
                view.texture = tex;
                view.enabled = true;
            }, art: true);
        }
    }
}
