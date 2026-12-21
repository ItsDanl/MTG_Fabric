using UnityEngine;

namespace MTGFabric.Game
{
    /// <summary>
    /// The player's settings, saved with Unity's PlayerPrefs (per user, survives restarts). Set from the Settings
    /// page; each game reads them when it starts (sound volume, opponent speed, auto-pass, yield options).
    /// </summary>
    public static class Preferences
    {
        internal const float DefaultVolume = 0.35f;
        internal const bool DefaultFullscreen = true;
        internal const int DefaultFrameLimit = 0;
        internal const bool DefaultShowFps = false;

        const string HeroIconKey = "commanderLocalHeroIcon";
        static CommanderHeroIconChoice heroIcon;
        internal static CommanderHeroIconChoice HeroIconProfile => heroIcon ??= CommanderHeroIconChoice.Open(
            () => PlayerPrefs.HasKey(HeroIconKey) ? PlayerPrefs.GetString(HeroIconKey) : null,
            id =>
            {
                if (id == null) PlayerPrefs.DeleteKey(HeroIconKey);
                else PlayerPrefs.SetString(HeroIconKey, id);
            },
            PlayerPrefs.Save,
            e => e is PlayerPrefsException || e is System.IO.IOException ||
                e is System.UnauthorizedAccessException || e is System.Security.SecurityException);

        const string BackdropKey = "commanderBackdrop";
        static CommanderBackdropChoice backdrop;
        internal static CommanderBackdropChoice BackdropProfile => backdrop ??= new CommanderBackdropChoice(
            PlayerPrefs.GetString(BackdropKey, CommanderBackdropChoice.Stone),
            id => { PlayerPrefs.SetString(BackdropKey, id); PlayerPrefs.Save(); });

        /// <summary>The local profile's default Commander Focus surface. Never sent to Forge.</summary>
        public static string CommanderBackdrop => BackdropProfile.Selected;

        const string SleeveKey = "commanderLocalLibrarySleeve";
        static CommanderSleeveChoice sleeves;
        internal static CommanderSleeveChoice SleeveProfile => sleeves ??= new CommanderSleeveChoice(
            PlayerPrefs.GetString(SleeveKey, CommanderSleeveChoice.Compass), id =>
                CommanderSleeveChoice.Store(id,
                    () => PlayerPrefs.HasKey(SleeveKey) ? PlayerPrefs.GetString(SleeveKey) : null,
                    prior =>
                    {
                        if (prior == null) PlayerPrefs.DeleteKey(SleeveKey);
                        else PlayerPrefs.SetString(SleeveKey, prior);
                    },
                    PlayerPrefs.Save,
                    e => e is PlayerPrefsException || e is System.IO.IOException || e is System.UnauthorizedAccessException));

        /// <summary>Sound effects volume, 0..1.</summary>
        public static float Volume
        {
            get => PlayerPrefs.GetFloat("volume", DefaultVolume);
            set { PlayerPrefs.SetFloat("volume", Mathf.Clamp01(value)); UI.Sfx.Volume = Mathf.Clamp01(value); }
        }

        /// <summary>
        /// Reduced motion: decorative movement (shake, sparks, drifting motes, punches, pulses, the coin's spin) is
        /// left out; everything that tells you what happened still shows. Off by default; applies at once.
        /// </summary>
        public static bool ReducedMotion
        {
            get => reducedMotion ?? (reducedMotion = PlayerPrefs.GetInt("reducedMotion", 0) == 1).Value;
            set { reducedMotion = value; PlayerPrefs.SetInt("reducedMotion", value ? 1 : 0); PlayerPrefs.Save(); }
        }
        static bool? reducedMotion;

        // Receiver-only accessibility preference. Never transmitted or used to change gameplay state.
        static bool? opponentCosmetics;
        public static bool ShowOpponentCosmetics
        {
            get => opponentCosmetics ?? (opponentCosmetics = PlayerPrefs.GetInt("showOpponentCosmetics", 1) != 0).Value;
            set { PlayerPrefs.SetInt("showOpponentCosmetics", value ? 1 : 0); PlayerPrefs.Save(); opponentCosmetics = value; }
        }

        internal const int DefaultOpponentSpeed = 1;
        internal const bool DefaultAutoPass = true;
        internal const bool DefaultPassAfterCast = true;

        /// <summary>How long Forge pauses after each opponent action so you can follow it: 0 slow … 3 instant.</summary>
        public static int OpponentSpeed
        {
            get => PlayerPrefs.GetInt("opponentSpeed", DefaultOpponentSpeed);
            set => PlayerPrefs.SetInt("opponentSpeed", Mathf.Clamp(value, 0, 3));
        }

        public static readonly string[] SpeedNames = { "Slow", "Normal", "Fast", "Instant" };

        /// <summary>The bridge's read time per opponent action for <see cref="OpponentSpeed"/>.</summary>
        public static int ReadTimeMs => new[] { 2600, 1600, 800, 0 }[OpponentSpeed];

        /// <summary>Pass priority automatically when you have nothing you could do (Arena's default).</summary>
        public static bool AutoPass
        {
            get => PlayerPrefs.GetInt("autoPass", DefaultAutoPass ? 1 : 0) == 1;
            set => PlayerPrefs.SetInt("autoPass", value ? 1 : 0);
        }

        /// <summary>
        /// Pass priority right after you cast a spell or your ability goes on the stack (Arena's default): you don't
        /// have to press Resolve for your own plays. Hold Ctrl (full control) to keep priority for one play.
        /// </summary>
        public static bool PassAfterCast
        {
            get => PlayerPrefs.GetInt("passAfterCast", DefaultPassAfterCast ? 1 : 0) == 1;
            set => PlayerPrefs.SetInt("passAfterCast", value ? 1 : 0);
        }

        /// <summary>Developer mode: shows the Test table (any board, any card) on the Play page.</summary>
        public static bool DevMode
        {
            get => PlayerPrefs.GetInt("devMode", Application.isEditor ? 1 : 0) == 1;
            set => PlayerPrefs.SetInt("devMode", value ? 1 : 0);
        }

        /// <summary>Full screen (borderless, at the monitor's own resolution and shape: ultrawide included) or a window.</summary>
        public static bool Fullscreen
        {
            get => PlayerPrefs.GetInt("fullscreen", DefaultFullscreen ? 1 : 0) == 1;
            set { PlayerPrefs.SetInt("fullscreen", value ? 1 : 0); ApplyWindow(); }
        }

        static void ApplyWindow()
        {
            if (Application.isEditor) return;
            if (Fullscreen)
            {
                // The monitor's native size: a 1920×1080 picture stretched over a 21:9 screen would waste the extra width.
                var d = Display.main;
                Screen.SetResolution(d.systemWidth, d.systemHeight, FullScreenMode.FullScreenWindow);
            }
            else Screen.fullScreenMode = FullScreenMode.Windowed;
        }

        /// <summary>Frame rate cap: index into <see cref="FrameLimitNames"/>.</summary>
        public static int FrameLimit
        {
            get => PlayerPrefs.GetInt("frameLimit", DefaultFrameLimit);
            set { PlayerPrefs.SetInt("frameLimit", Mathf.Clamp(value, 0, FrameLimitNames.Length - 1)); ApplyFrameLimit(); }
        }

        public static readonly string[] FrameLimitNames = { "Monitor", "60", "120", "144", "240", "Unlimited" };

        static void ApplyFrameLimit()
        {
            int i = FrameLimit;
            // "Monitor" = vertical sync: as many frames as the screen shows, no tearing, no wasted power.
            QualitySettings.vSyncCount = i == 0 ? 1 : 0;
            Application.targetFrameRate = i == 0 ? -1 : i == 5 ? -1 : int.Parse(FrameLimitNames[i]);
        }

        /// <summary>Show frames per second in the top right corner.</summary>
        public static bool ShowFps
        {
            get => PlayerPrefs.GetInt("showFps", DefaultShowFps ? 1 : 0) == 1;
            set { PlayerPrefs.SetInt("showFps", value ? 1 : 0); UI.FpsCounter.Visible = value; }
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
            ApplyWindow();
            ApplyFrameLimit();
        }
    }
}
