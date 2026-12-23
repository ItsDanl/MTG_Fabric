using System;
using System.Collections.Generic;
using UnityEngine;

namespace MTGFabric.UI
{
    /// <summary>
    /// Where the face is in a card's own picture, as parts of it from the left and from the top. A place that shows only a
    /// piece of the picture keeps this point in view. No program guessed it reliably, so these were read off by eye; a card
    /// that isn't here is cropped round its middle, which suits nearly all of them. They hold for the picture a card has when
    /// no printing is asked for.
    /// </summary>
    public static class CardFaces
    {
        static readonly Dictionary<string, Vector2> known = new Dictionary<string, Vector2>(StringComparer.OrdinalIgnoreCase)
        {
            ["Kozilek, the Great Distortion"] = new Vector2(0.20f, 0.35f),
            ["Ulamog, the Infinite Gyre"] = new Vector2(0.60f, 0.27f),
            ["Omnath, Locus of Mana"] = new Vector2(0.64f, 0.25f),
            ["Atraxa, Praetors' Voice"] = new Vector2(0.42f, 0.20f),
            ["Krenko, Mob Boss"] = new Vector2(0.47f, 0.35f),
            ["Kaalia of the Vast"] = new Vector2(0.40f, 0.28f),
            ["Meren of Clan Nel Toth"] = new Vector2(0.41f, 0.25f),
            ["The Ur-Dragon"] = new Vector2(0.32f, 0.22f),
            ["Edgar Markov"] = new Vector2(0.52f, 0.22f),
            ["Talrand, Sky Summoner"] = new Vector2(0.59f, 0.10f),
            ["Avacyn, Angel of Hope"] = new Vector2(0.42f, 0.25f),
            ["Omnath, Locus of Creation"] = new Vector2(0.50f, 0.30f),
            ["Nekusar, the Mindrazer"] = new Vector2(0.53f, 0.12f),
            ["Selvala, Heart of the Wilds"] = new Vector2(0.72f, 0.15f),
            ["Muldrotha, the Gravetide"] = new Vector2(0.43f, 0.30f),
            ["Niv-Mizzet, Parun"] = new Vector2(0.62f, 0.30f),
            ["Yuriko, the Tiger's Shadow"] = new Vector2(0.43f, 0.15f),
            ["Marrow-Gnawer"] = new Vector2(0.58f, 0.20f),
            ["Rhys the Redeemed"] = new Vector2(0.34f, 0.32f),
            ["Sliver Overlord"] = new Vector2(0.50f, 0.20f),
            ["Kenrith, the Returned King"] = new Vector2(0.69f, 0.25f),
            ["Prosper, Tome-Bound"] = new Vector2(0.52f, 0.15f),
            ["Korvold, Fae-Cursed King"] = new Vector2(0.38f, 0.22f),
            ["Lathril, Blade of the Elves"] = new Vector2(0.59f, 0.15f),
            ["Isshin, Two Heavens as One"] = new Vector2(0.46f, 0.20f),
            ["Miirym, Sentinel Wyrm"] = new Vector2(0.50f, 0.40f),
            ["Wilhelt, the Rotcleaver"] = new Vector2(0.33f, 0.30f),
            ["Chulane, Teller of Tales"] = new Vector2(0.50f, 0.15f),
            ["Teysa Karlov"] = new Vector2(0.33f, 0.20f),
            ["Zur the Enchanter"] = new Vector2(0.56f, 0.35f),
            ["Sythis, Harvest's Hand"] = new Vector2(0.40f, 0.28f),
            ["Giada, Font of Hope"] = new Vector2(0.47f, 0.32f),
            ["Tymna the Weaver"] = new Vector2(0.66f, 0.10f),
            ["Urza, Lord High Artificer"] = new Vector2(0.54f, 0.25f),
            ["Gishath, Sun's Avatar"] = new Vector2(0.44f, 0.25f),
            ["Breya, Etherium Shaper"] = new Vector2(0.53f, 0.28f),
            ["Ghave, Guru of Spores"] = new Vector2(0.50f, 0.40f),
            ["Animar, Soul of Elements"] = new Vector2(0.51f, 0.35f),
            ["Karn, Silver Golem"] = new Vector2(0.63f, 0.30f),
            ["Oloro, Ageless Ascetic"] = new Vector2(0.50f, 0.25f)
        };

        public static Vector2? Of(string card, string printing = null) =>
            !string.IsNullOrEmpty(card) && string.IsNullOrEmpty(printing) && known.TryGetValue(card, out var at) ? at : (Vector2?)null;
    }
}
