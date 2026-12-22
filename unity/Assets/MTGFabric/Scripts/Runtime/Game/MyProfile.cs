using System;
using MTGFabric.Protocol;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace MTGFabric.Game
{
    /// <summary>Your own name and looks, kept on this PC. Friends get them when you join a table together.</summary>
    public static class MyProfile
    {
        public const int MaxName = 24; // the engine cuts longer ones

        /// <summary>The name you gave yourself, or "" if you never did.</summary>
        public static string Name
        {
            get => PlayerPrefs.GetString("PlayerName", "").Trim();
            set => PlayerPrefs.SetString("PlayerName", (value ?? "").Trim());
        }

        /// <summary>Your looks (a fresh copy, safe to change); empty if you never picked any.</summary>
        public static PlayerProfile Load() => Read(PlayerPrefs.GetString("PlayerProfile", ""));

        public static void Save(PlayerProfile profile)
        {
            PlayerPrefs.SetString("PlayerProfile", profile.ToWire().ToString(Formatting.None));
            PlayerPrefs.Save();
        }

        public static PlayerProfile Read(string saved)
        {
            try { return string.IsNullOrEmpty(saved) ? new PlayerProfile() : JObject.Parse(saved).ToObject<PlayerProfile>(); }
            catch (JsonException) { return new PlayerProfile(); } // damaged: start again rather than fail to join
        }

        /// <summary>Adds your looks to a message that joins a table.</summary>
        public static JObject Dress(JObject join)
        {
            var profile = Load().ToWire();
            if (profile.Count > 0) join["profile"] = profile;
            return join;
        }
    }
}
