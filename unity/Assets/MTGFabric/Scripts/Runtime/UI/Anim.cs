using System;
using System.Collections;
using System.IO;
using UnityEngine;

namespace MTGFabric.UI
{
    /// <summary>
    /// The table's clock, easing curves and timing table: every animation reads its time and its durations here,
    /// so the whole game moves with one rhythm.
    ///
    /// The rhythm (Dan's rule, from watching MTG Arena): fast, smooth, clear. Nothing makes you wait, but every move
    /// is slow enough to see and read. In practice: small moves 0.12-0.2 s, a card crossing the table 0.3-0.4 s,
    /// a "moment" that tells you something (a spell showcased, a hit landing) holds 0.5-0.9 s at most. Motion starts
    /// fast and settles softly (ease-out), and big moves overshoot a hair so they land with weight.
    ///
    /// The clock: normally Unity's unscaled time (pausing never freezes the table). In the developer capture rig
    /// (MTGFABRIC_CAPTURE) the game renders a fixed 30 frames per game second however slow the machine is, and saves
    /// each frame, so recordings play back perfectly smooth (see tools/capture/README.md).
    /// </summary>
    public static class Anim
    {
        // ------------------------------------------------------------------
        //  Clock
        // ------------------------------------------------------------------

        static bool capture;
        static string markers;
        static int captureFrame;

        /// <summary>Capture rig only: notes "frame event" in markers.txt so recordings can be cut at each moment.</summary>
        public static void Mark(string what)
        {
            if (markers == null) return;
            try { File.AppendAllText(markers, captureFrame + " " + what + "\n"); } catch (IOException) { }
        }

        /// <summary>Seconds since the game started, for animations (never paused).</summary>
        public static float Now => capture ? Time.time : wall ? (float)Game.Latency.Clock : Time.unscaledTime;

        /// <summary>Developer rig only (MTGFABRIC_WALLCLOCK=1): a Stopwatch clock in real time, for timing measurements
        /// under Wine, whose Unity unscaled clock is broken.</summary>
        static readonly bool wall = Environment.GetEnvironmentVariable("MTGFABRIC_WALLCLOCK") == "1";
        static int wallFrame = -1;
        static float wallDt, wallLast;
        static float WallDt()
        {
            if (Time.frameCount != wallFrame)
            {
                wallFrame = Time.frameCount;
                float n = Now;
                wallDt = wallLast > 0 ? n - wallLast : 0f;
                wallLast = n;
            }
            return wallDt;
        }

        /// <summary>Seconds since the last frame, for animations (never paused). Capped, so a hitch never teleports things.</summary>
        /// <summary>Until when a "hero" animation (a card leaving, a spell flying) is still playing. Big moments
        /// such as the turn banner wait for it, so only one important thing happens at a time.</summary>
        public static float BusyUntil;
        public static void Busy(float seconds) => BusyUntil = Mathf.Max(BusyUntil, Now + seconds);
        public static float BusyLeft => Mathf.Max(0, BusyUntil - Now);

        /// <summary>The player asked for less motion (Settings): decorative effects step aside, information stays.</summary>
        public static bool Reduced => Game.Preferences.ReducedMotion;

        public static float Dt => Mathf.Min(capture ? Time.deltaTime : wall ? WallDt() : Time.unscaledDeltaTime, 0.1f);

        /// <summary>Waits <paramref name="seconds"/> on the animation clock (use instead of WaitForSecondsRealtime).</summary>
        public static IEnumerator Wait(float seconds)
        {
            float end = Now + seconds;
            while (Now < end) yield return null;
        }

        /// <summary>Exponential smoothing factor for this frame: <c>Lerp(a, b, Smooth(rate))</c> moves the same on any frame rate.</summary>
        public static float Smooth(float rate) => 1f - Mathf.Exp(-rate * Dt);

        /// <summary>Called once at startup (by FabricApp): turns the capture rig on when MTGFABRIC_CAPTURE is set.</summary>
        public static void StartCapture()
        {
            if (capture) return;
            string folder = Environment.GetEnvironmentVariable("MTGFABRIC_CAPTURE");
            if (string.IsNullOrEmpty(folder)) return;
            capture = true;
            Directory.CreateDirectory(folder);
            Time.captureFramerate = 30;
            // MTGFABRIC_CAPTURE_FRAMES=0: the fixed game clock only (timing measurements), no PNGs.
            if (Environment.GetEnvironmentVariable("MTGFABRIC_CAPTURE_FRAMES") != "0")
            {
                var go = new GameObject("Frame capture");
                UnityEngine.Object.DontDestroyOnLoad(go);
                go.AddComponent<FrameCapture>().Folder = folder;
            }
            markers = Path.Combine(folder, "markers.txt");
        }

        sealed class FrameCapture : MonoBehaviour
        {
            public string Folder;
            int frame;
            void LateUpdate()
            {
                // Skip the boot frames; then one numbered PNG per frame (ffmpeg turns them into a 30 fps video).
                if (Time.frameCount < 5) return;
                captureFrame = frame;
                ScreenCapture.CaptureScreenshot(Path.Combine(Folder, "f" + (frame++).ToString("000000") + ".png"));
            }
        }

        // ------------------------------------------------------------------
        //  Timing table (seconds)
        // ------------------------------------------------------------------

        /// <summary>A card flying between zones (hand → battlefield, battlefield → graveyard, library → hand).</summary>
        public const float Flight = 0.34f;
        /// <summary>A card shuffling over inside a row or the hand (others making room).</summary>
        public const float Reflow = 0.22f;
        /// <summary>Gap between cards in a sequence (several draws, several deaths): reads as a ripple, not a wait.</summary>
        public const float Stagger = 0.07f;
        /// <summary>Drawing a card: off the library, flipping face up, into the hand.</summary>
        public const float Draw = 0.42f;
        /// <summary>A permanent landing on the battlefield: the slam at the end of its flight.</summary>
        public const float Land = 0.16f;
        /// <summary>A card leaving play for the graveyard / exile (after its flight: the dissolve or fade).</summary>
        public const float Dissolve = 0.38f;
        /// <summary>Tapping and untapping.</summary>
        public const float Tap = 0.16f;
        /// <summary>A spell arriving on the stack showcase.</summary>
        public const float Showcase = 0.3f;
        /// <summary>Mana flowing from a land to the spell being paid for.</summary>
        public const float ManaFlight = 0.24f;
        /// <summary>A spell's effect shooting from the stack to its target.</summary>
        public const float Strike = 0.2f;
        /// <summary>An attacker sliding forward when declared.</summary>
        public const float Attack = 0.24f;
        /// <summary>Panels and popups opening/closing.</summary>
        public const float Panel = 0.18f;
        /// <summary>Hover lift/grow.</summary>
        public const float Hover = 0.1f;

        // ------------------------------------------------------------------
        //  Easing (t from 0 to 1 → progress)
        // ------------------------------------------------------------------

        public static float Linear(float t) => Mathf.Clamp01(t);
        public static float OutQuad(float t) { t = Mathf.Clamp01(t); return 1 - (1 - t) * (1 - t); }
        public static float OutCubic(float t) { t = Mathf.Clamp01(t); float u = 1 - t; return 1 - u * u * u; }
        public static float OutQuint(float t) { t = Mathf.Clamp01(t); float u = 1 - t; return 1 - u * u * u * u * u; }
        public static float InQuad(float t) { t = Mathf.Clamp01(t); return t * t; }
        public static float InCubic(float t) { t = Mathf.Clamp01(t); return t * t * t; }
        public static float InOutCubic(float t)
        {
            t = Mathf.Clamp01(t);
            return t < 0.5f ? 4 * t * t * t : 1 - Mathf.Pow(-2 * t + 2, 3) / 2;
        }
        /// <summary>Ease-out with a small overshoot (lands with weight). <paramref name="s"/> 1.0 ≈ 6% past, 1.7 ≈ 10%.</summary>
        public static float OutBack(float t, float s = 1.2f)
        {
            t = Mathf.Clamp01(t);
            float u = t - 1;
            return 1 + (s + 1) * u * u * u + s * u * u;
        }
        /// <summary>0 → 1 → 0 bump (e.g. a lift during a flight).</summary>
        public static float Bump(float t) { t = Mathf.Clamp01(t); return 4 * t * (1 - t); }

        /// <summary>A point on a quadratic Bezier curve (a flight's arc).</summary>
        public static Vector3 Arc(Vector3 a, Vector3 control, Vector3 b, float t)
        {
            float u = 1 - t;
            return u * u * a + 2 * u * t * control + t * t * b;
        }

        /// <summary>
        /// The control point that bends a flight from <paramref name="a"/> to <paramref name="b"/> into a gentle arc
        /// (perpendicular to the path, <paramref name="bend"/> × its length, curving up the screen).
        /// </summary>
        public static Vector3 ArcControl(Vector3 a, Vector3 b, float bend = 0.18f)
        {
            Vector3 mid = (a + b) * 0.5f, d = b - a;
            var n = new Vector3(-d.y, d.x, 0);
            if (n.y < 0) n = -n; // always arc upward on screen
            return mid + n.normalized * d.magnitude * bend;
        }
    }
}
