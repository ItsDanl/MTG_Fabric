using UnityEngine;

namespace MTGFabric.Game
{
    /// <summary>
    /// The player's settings, saved with Unity's PlayerPrefs (per user, survives restarts). Set from the Settings
    /// page; each game reads them when it starts (sound volume, opponent speed, auto-pass, yield options).
    /// </summary>
    public static class Preferences
    {
        /// <summary>Sound effects volume, 0..1.</summary>
        public static float Volume
        {
            get => PlayerPrefs.GetFloat("volume", 0.35f);
            set { PlayerPrefs.SetFloat("volume", Mathf.Clamp01(value)); UI.Sfx.Volume = Mathf.Clamp01(value); }
        }

        /// <summary>How long Forge pauses after each opponent action so you can follow it: 0 slow … 3 instant.</summary>
        public static int OpponentSpeed
        {
            get => PlayerPrefs.GetInt("opponentSpeed", 1);
            set => PlayerPrefs.SetInt("opponentSpeed", Mathf.Clamp(value, 0, 3));
        }

        public static readonly string[] SpeedNames = { "Slow", "Normal", "Fast", "Instant" };

        /// <summary>The bridge's read time per opponent action for <see cref="OpponentSpeed"/>.</summary>
        public static int ReadTimeMs => new[] { 2600, 1600, 800, 0 }[OpponentSpeed];

        /// <summary>Pass priority automatically when you have nothing you could do (Arena's default).</summary>
        public static bool AutoPass
        {
            get => PlayerPrefs.GetInt("autoPass", 1) == 1;
            set => PlayerPrefs.SetInt("autoPass", value ? 1 : 0);
        }

        /// <summary>Developer mode: shows the Test table (any board, any card) on the Play page.</summary>
        public static bool DevMode
        {
            get => PlayerPrefs.GetInt("devMode", Application.isEditor ? 1 : 0) == 1;
            set => PlayerPrefs.SetInt("devMode", value ? 1 : 0);
        }

        /// <summary>Full screen or a window.</summary>
        public static bool Fullscreen
        {
            get => PlayerPrefs.GetInt("fullscreen", 1) == 1;
            set { PlayerPrefs.SetInt("fullscreen", value ? 1 : 0); Screen.fullScreen = value; }
        }

        /// <summary>Forge's yield interrupts (what stops "pass to end of turn" / "resolve all").</summary>
        public static GameSession.YieldOptions Yields
        {
            get
            {
                try { return Newtonsoft.Json.JsonConvert.DeserializeObject<GameSession.YieldOptions>(PlayerPrefs.GetString("yieldOptions", "{}")) ?? new GameSession.YieldOptions(); }
                catch (Newtonsoft.Json.JsonException) { return new GameSession.YieldOptions(); }
            }
            set => PlayerPrefs.SetString("yieldOptions", Newtonsoft.Json.JsonConvert.SerializeObject(value));
        }

        /// <summary>Applies what takes effect immediately (volume, window mode); called once at startup.</summary>
        public static void ApplyAtStartup()
        {
            UI.Sfx.Volume = Volume;
            if (!Application.isEditor) Screen.fullScreen = Fullscreen;
        }
    }
}
