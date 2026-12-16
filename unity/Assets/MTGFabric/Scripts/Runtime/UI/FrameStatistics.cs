using System;

namespace MTGFabric.UI
{
    /// <summary>
    /// FPS and worst frame cover the last refresh interval. The optional percentiles cover the latest
    /// 120 frames (or fewer while warming up), so short stalls stay visible across multiple refreshes.
    /// </summary>
    public sealed class FrameStatistics
    {
        public const int Capacity = 120;
        const float RefreshSeconds = 0.5f;
        float[] samples, sorted;
        int cursor, frames;
        float elapsed, worst;

        public bool Detailed { get; private set; }
        public int Fps { get; private set; }
        public float WorstMs { get; private set; }
        public int Count { get; private set; }
        public float P95Ms { get; private set; }
        public float P99Ms { get; private set; }

        public void Reset(bool detailed)
        {
            Detailed = detailed;
            cursor = frames = Count = Fps = 0;
            elapsed = worst = WorstMs = P95Ms = P99Ms = 0;
            if (detailed && samples == null)
            {
                samples = new float[Capacity];
                sorted = new float[Capacity];
            }
        }

        /// <summary>Returns true only when a new readout is ready. Pass unscaled seconds.</summary>
        public bool Sample(float seconds)
        {
            if (!(seconds > 0) || float.IsInfinity(seconds)) return false;
            if (Detailed)
            {
                samples[cursor] = seconds;
                cursor = (cursor + 1) % Capacity;
                if (Count < Capacity) Count++;
            }
            frames++;
            elapsed += seconds;
            worst = Math.Max(worst, seconds);
            if (elapsed < RefreshSeconds) return false;

            Fps = (int)Math.Round(frames / elapsed);
            WorstMs = worst * 1000;
            frames = 0;
            elapsed = worst = 0;
            if (Detailed)
            {
                // Sort into reusable scratch space only on refresh. Array.Sort allocates on Unity's
                // Mono; insertion sort is bounded at 120 values and leaves eviction order untouched.
                for (int i = 0; i < Count; i++)
                {
                    float value = samples[i];
                    int j = i;
                    while (j > 0 && sorted[j - 1] > value)
                    {
                        sorted[j] = sorted[j - 1];
                        j--;
                    }
                    sorted[j] = value;
                }
                P95Ms = PercentileMs(95);
                P99Ms = PercentileMs(99);
            }
            return true;
        }

        // Nearest rank: ceil(percent * count / 100) minus one for a zero-based index.
        float PercentileMs(int percent) => sorted[(percent * Count - 1) / 100] * 1000;
    }
}
