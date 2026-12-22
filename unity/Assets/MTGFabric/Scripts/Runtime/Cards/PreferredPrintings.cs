using System;
using System.Collections.Generic;
using Newtonsoft.Json;
using UnityEngine;

namespace MTGFabric.Cards
{
    /// <summary>
    /// The printing (art) you like best for a card, by name: used wherever the game shows that card (table, hand,
    /// shop, deck editors), over the printing a deck or Forge names. Set with P while hovering a card. A printing you
    /// picked for one deck only stays that deck's. Saved on this computer only; what your friends see is theirs to choose.
    /// </summary>
    public static class PreferredPrintings
    {
        const string Key = "preferredPrintings", DeckKey = "deckPrintings";
        static Dictionary<string, string> map;
        static HashSet<string> deckPicks; // "name|set#number": picked on purpose for a single deck

        /// <summary>A card's preferred printing changed (name); screens redraw that card.</summary>
        public static event Action<string> Changed;

        /// <summary>Bumped on every change: card widgets include it in what decides a redraw.</summary>
        public static int Version { get; private set; }

        static Dictionary<string, string> Map
        {
            get
            {
                if (map != null) return map;
                try { map = JsonConvert.DeserializeObject<Dictionary<string, string>>(PlayerPrefs.GetString(Key, "{}")); }
                catch (JsonException) { map = null; }
                return map ??= new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            }
        }

        /// <summary>"set#number" for this card, or null (no preference).</summary>
        public static string Get(string name) =>
            string.IsNullOrEmpty(name) ? null : Map.TryGetValue(CardData.Front(name), out string p) ? p : null;

        static HashSet<string> DeckPicks
        {
            get
            {
                if (deckPicks != null) return deckPicks;
                IEnumerable<string> saved = null;
                try { saved = JsonConvert.DeserializeObject<List<string>>(PlayerPrefs.GetString(DeckKey, "[]")); }
                catch (JsonException) { }
                return deckPicks = new HashSet<string>(saved ?? new List<string>(), StringComparer.OrdinalIgnoreCase);
            }
        }

        /// <summary>The printing to show for a card a deck or Forge names as <paramref name="printing"/> (null = any).</summary>
        public static string Resolve(string name, string printing) =>
            printing != null && name != null && DeckPicks.Contains(CardData.Front(name) + "|" + printing) ? printing : Get(name) ?? printing;

        /// <summary>This printing was picked for one deck: a deck that names it shows it, whatever you prefer elsewhere.</summary>
        public static void KeepInDeck(string name, string printing)
        {
            if (string.IsNullOrEmpty(name) || printing == null) return;
            name = CardData.Front(name);
            DeckPicks.Add(name + "|" + printing);
            Saved(name);
        }

        /// <summary>Remembers a printing ("set#number") for every deck; null forgets the preference.</summary>
        public static void Set(string name, string printing)
        {
            if (string.IsNullOrEmpty(name)) return;
            name = CardData.Front(name);
            if (printing == null) Map.Remove(name); else Map[name] = printing;
            DeckPicks.RemoveWhere(pick => pick.StartsWith(name + "|", StringComparison.OrdinalIgnoreCase));
            Saved(name);
        }

        static void Saved(string name)
        {
            PlayerPrefs.SetString(Key, JsonConvert.SerializeObject(Map));
            PlayerPrefs.SetString(DeckKey, JsonConvert.SerializeObject(DeckPicks));
            PlayerPrefs.Save();
            Version++;
            Changed?.Invoke(name);
        }
    }
}
