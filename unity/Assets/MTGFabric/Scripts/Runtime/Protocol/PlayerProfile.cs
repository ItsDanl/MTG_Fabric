using Newtonsoft.Json.Linq;

namespace MTGFabric.Protocol
{
    /// <summary>
    /// How a player looks to the others: a picture and a banner (each a card whose art is shown), a border and a
    /// title. Names and ids only, never image data or file paths: every screen gets the art itself. An id this
    /// version doesn't know is kept as it is; whoever draws it falls back to the plain look.
    /// </summary>
    public sealed class PlayerProfile
    {
        public CardArt picture, banner;
        public string border, title;

        public JObject ToWire()
        {
            var o = new JObject();
            if (picture != null && !string.IsNullOrEmpty(picture.card)) o["picture"] = picture.ToWire();
            if (banner != null && !string.IsNullOrEmpty(banner.card)) o["banner"] = banner.ToWire();
            if (!string.IsNullOrEmpty(border)) o["border"] = border;
            if (!string.IsNullOrEmpty(title)) o["title"] = title;
            return o;
        }

        /// <summary>One printing of a card. Without set and number, any printing will do.</summary>
        public sealed class CardArt
        {
            public string card, set, number;

            public JObject ToWire()
            {
                var o = new JObject { ["card"] = card };
                if (!string.IsNullOrEmpty(set)) o["set"] = set;
                if (!string.IsNullOrEmpty(number)) o["number"] = number;
                return o;
            }
        }
    }
}
