using System;
using System.Collections.Generic;
using Newtonsoft.Json;
using UnityEngine;

namespace MTGFabric.Cards
{
    /// <summary>
    /// The printing (art) you like best for a card, by name: used wherever the game shows that card (table, hand,
    /// shop, deck editors), over the printing a deck or Forge names. Set with P while hovering a card. Saved on this
    /// computer only; what your friends see is theirs to choose.
    /// </summary>
    public static class PreferredPrintings
    {
        const string Key = "preferredPrintings";
        static Dictionary<string, string> map;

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
            string.IsNullOrEmpty(name) ? null : Map.TryGetValue(name, out string p) ? p : null;

        /// <summary>Remembers a printing ("set#number"); null forgets the preference.</summary>
        public static void Set(string name, string printing)
        {
            if (string.IsNullOrEmpty(name)) return;
            if (printing == null) Map.Remove(name); else Map[name] = printing;
            PlayerPrefs.SetString(Key, JsonConvert.SerializeObject(Map));
            PlayerPrefs.Save();
            Version++;
            Changed?.Invoke(name);
        }
    }
}
