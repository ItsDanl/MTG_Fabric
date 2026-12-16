using System;

namespace MTGFabric.Game
{
    /// <summary>
    /// An explicitly confirmed reset of one permitted settings section. The setters are the
    /// allowlist: there is no access to other preferences, game data or imported assets.
    /// </summary>
    public sealed class SettingsReset
    {
        public enum Section { Sound, Display }

        readonly Action<float> setVolume;
        readonly Action<bool> setFullscreen, setShowFps;
        readonly Action<int> setFrameLimit;
        readonly Action save;

        public Section? Pending { get; private set; }

        public SettingsReset(Action<float> setVolume, Action<bool> setFullscreen, Action<int> setFrameLimit,
                             Action<bool> setShowFps, Action save)
        {
            this.setVolume = setVolume;
            this.setFullscreen = setFullscreen;
            this.setFrameLimit = setFrameLimit;
            this.setShowFps = setShowFps;
            this.save = save;
        }

        public bool Request(Section section, bool hasChanges)
        {
            if (!hasChanges || (section != Section.Sound && section != Section.Display)) return false;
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
                default: return false;
            }
            save();
            return true;
        }
    }
}
