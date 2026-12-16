namespace MTGFabric.UI
{
    /// <summary>Allocation-free voice routing for the table's short sound cues.</summary>
    public static class SfxVoicePolicy
    {
        public const int VoiceCount = 10;
        const int ReservedVoices = 2;
        const int MaxSameCue = 2;
        const int Routine = 0;

        static int Priority(string cue)
        {
            switch (cue)
            {
                case "win":
                case "lose": return 3;
                case "open": // a popup or a Forge choice waiting for input
                case "error":
                case "counter": return 2;
                case "hit": return 1;
                default: return Routine;
            }
        }

        public static float MinGap(string cue)
        {
            switch (cue)
            {
                case "hover": return .14f;
                case "trigger":
                case "untap": return .09f;
                default: return .045f;
            }
        }

        // Preserve the existing crowd attenuation curve and do not count a victim replaced by a more important cue.
        public static float Crowding(string cue) => Priority(cue) > Routine ? .10f : .28f;

        /// <summary>
        /// Active cues by slot (null for idle). Keep two slots clear of routine activity. When no eligible
        /// slot is free, only a strictly stronger cue may displace the lowest-priority cue.
        /// </summary>
        public static int Select(string cue, string[] active, out int otherVoices)
        {
            int priority = Priority(cue), free = -1, replace = -1, weakest = priority, same = 0;
            otherVoices = 0;
            for (int i = 0; i < active.Length; i++)
            {
                var current = active[i];
                if (current == null)
                {
                    if (free < 0 && (priority > Routine || i < active.Length - ReservedVoices)) free = i;
                    continue;
                }

                otherVoices++;
                if (current == cue) same++;
                int currentPriority = Priority(current);
                if (currentPriority < weakest)
                {
                    weakest = currentPriority;
                    replace = i;
                }
            }

            if (same >= MaxSameCue) return -1;
            if (free >= 0) return free;
            if (replace >= 0) otherVoices--;
            return replace;
        }
    }
}
