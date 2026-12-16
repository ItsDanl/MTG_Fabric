using System;

namespace MTGFabric.Game
{
    /// <summary>
    /// An explicitly confirmed reset of one permitted settings section. The setters are the
    /// allowlist: there is no access to other preferences, game data or imported assets.
    /// </summary>
    public sealed class SettingsReset
    {
        public enum Section { Sound, Display, Opponents, Passing }

        readonly Action<float> setVolume;
        readonly Action<bool> setFullscreen, setShowFps;
        readonly Action<int> setFrameLimit;
        readonly Action save;
        readonly Action<int> setOpponentSpeed;
        readonly Func<GameSession.YieldOptions> readYields;
        readonly Action<bool, bool, GameSession.YieldOptions> setPassing;
        static readonly GameSession.YieldOptions DefaultStops = new();

        public Section? Pending { get; private set; }

        public SettingsReset(Action<float> setVolume, Action<bool> setFullscreen, Action<int> setFrameLimit,
                             Action<bool> setShowFps, Action save)
            : this(setVolume, setFullscreen, setFrameLimit, setShowFps, save, null, null, null) { }

        public SettingsReset(Action<float> setVolume, Action<bool> setFullscreen, Action<int> setFrameLimit,
                             Action<bool> setShowFps, Action save, Action<int> setOpponentSpeed,
                             Func<GameSession.YieldOptions> readYields,
                             Action<bool, bool, GameSession.YieldOptions> setPassing)
        {
            this.setVolume = setVolume;
            this.setFullscreen = setFullscreen;
            this.setFrameLimit = setFrameLimit;
            this.setShowFps = setShowFps;
            this.save = save;
            this.setOpponentSpeed = setOpponentSpeed;
            this.readYields = readYields;
            this.setPassing = setPassing;
        }

        // Only the six stops shown on the Settings page belong to Passing. The separate
        // in-game “Ignore my Always…” preference is neither a reason to reset nor a target.
        public static bool PassingChanged(bool autoPass, bool afterCast, GameSession.YieldOptions y) =>
            y != null && (autoPass != Preferences.DefaultAutoPass || afterCast != Preferences.DefaultPassAfterCast
                || y.opponentSpell != DefaultStops.opponentSpell || y.attackers != DefaultStops.attackers
                || y.targeting != DefaultStops.targeting || y.massRemoval != DefaultStops.massRemoval
                || y.reveal != DefaultStops.reveal || y.triggers != DefaultStops.triggers);

        bool Supported(Section section)
        {
            switch (section)
            {
                case Section.Sound:
                case Section.Display: return true;
                case Section.Opponents: return setOpponentSpeed != null;
                case Section.Passing: return readYields != null && setPassing != null;
                default: return false;
            }
        }

        public bool Request(Section section, bool hasChanges)
        {
            if (!hasChanges || !Supported(section)) return false;
            Pending = section;
            return true;
        }

        public void Cancel() => Pending = null;

        public bool Confirm(Section section, bool hasChanges)
        {
            if (Pending != section) return false;
            Cancel();
            if (!hasChanges) return false;

            switch (section)
            {
                case Section.Sound:
                    setVolume(Preferences.DefaultVolume);
                    break;
                case Section.Display:
                    setFullscreen(Preferences.DefaultFullscreen);
                    setFrameLimit(Preferences.DefaultFrameLimit);
                    setShowFps(Preferences.DefaultShowFps);
                    break;
                case Section.Opponents:
                    setOpponentSpeed(Preferences.DefaultOpponentSpeed);
                    break;
                case Section.Passing:
                    var current = readYields();
                    if (current == null) return false;
                    setPassing(Preferences.DefaultAutoPass, Preferences.DefaultPassAfterCast,
                        new GameSession.YieldOptions { disableAutoYields = current.disableAutoYields });
                    break;
                default: return false;
            }
            save();
            return true;
        }
    }
}
