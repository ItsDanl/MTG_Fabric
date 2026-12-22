using System.Diagnostics;

namespace MTGFabric.Game
{
    /// <summary>
    /// How long messages from Forge waited in the client before they were shown (the table's pacing holds them
    /// so an animation can finish). For tuning the game's feel; read by the timing test and the dev panel.
    /// </summary>
    public static class Latency
    {
        static readonly Stopwatch watch = Stopwatch.StartNew();
        /// <summary>Seconds since start, safe on any thread.</summary>
        public static double Clock => watch.Elapsed.TotalSeconds;

        public static int Count, Prompts, States, DuplicateStates;
        static Newtonsoft.Json.Linq.JObject lastState;
        public static double TotalWait, MaxWait, PromptWait, MaxPromptWait;
        public static string MaxWaitWhat = "";
        public static double Lead, Hold, RedrawTotal, RedrawMax;
        public static int LeadCount, HoldCount, Redraws;
        static readonly System.Collections.Generic.Dictionary<string, double> sections = new System.Collections.Generic.Dictionary<string, double>();
        /// <summary>Adds the time since <paramref name="since"/> (a <see cref="Clock"/> value) to a named part of the redraw.</summary>
        public static void Section(string name, double since)
        {
            sections.TryGetValue(name, out double t);
            sections[name] = t + (Clock - since);
        }
        public static string Sections()
        {
            var sb = new System.Text.StringBuilder();
            foreach (var kv in System.Linq.Enumerable.OrderByDescending(sections, x => x.Value)) sb.Append(kv.Key).Append(' ').Append((kv.Value * 1000).ToString("0")).Append("ms; ");
            return sb.ToString();
        }
        internal static void Redraw(double seconds) { Redraws++; RedrawTotal += seconds; if (seconds > RedrawMax) RedrawMax = seconds; }

        /// <summary>
        /// Developer rig (MTGFABRIC_LATENCY = a file path): waits are measured on the animation clock (the capture rig
        /// renders a fixed 30 frames per game second, so wall time means nothing there) and a summary is appended to
        /// the file every few seconds. Off for players.
        /// </summary>
        public static readonly string DumpPath = System.Environment.GetEnvironmentVariable("MTGFABRIC_LATENCY");
        public static bool GameTime => !string.IsNullOrEmpty(DumpPath);
        static double lastDump, lastDumpFrames; static int frames; static float worst;
        static readonly System.Collections.Generic.Dictionary<string, double> reasons = new System.Collections.Generic.Dictionary<string, double>();
        static readonly System.Collections.Generic.Dictionary<string, int> reasonCounts = new System.Collections.Generic.Dictionary<string, int>();

        /// <summary>Records why the table paused the queue (which pacing rule) and for how long.</summary>
        public static void Reason(string why, float seconds)
        {
            if (seconds <= 0) return;
            reasons.TryGetValue(why, out double t);
            reasons[why] = t + seconds;
            reasonCounts.TryGetValue(why, out int n);
            reasonCounts[why] = n + 1;
        }

        public static string Reasons()
        {
            var sb = new System.Text.StringBuilder();
            foreach (var kv in System.Linq.Enumerable.OrderByDescending(reasons, x => x.Value))
                sb.Append(kv.Key).Append(' ').Append(reasonCounts[kv.Key]).Append("x ").Append(kv.Value.ToString("0.0")).Append("s; ");
            return sb.ToString();
        }

        /// <summary>Rig only: stamps messages the first frame the main thread sees them (game clock).</summary>
        internal static void Seen(System.Collections.Generic.IEnumerable<MTGFabric.Protocol.ServerMessage> queued, double now)
        {
            if (!GameTime) return;
            frames++;
            worst = UnityEngine.Mathf.Max(worst, UnityEngine.Time.unscaledDeltaTime);
            foreach (var m in queued) if (m != null && m.SeenAt <= 0) m.SeenAt = now;
            if (now - lastDump < 2) return;
            double fps = (frames - lastDumpFrames) / (now - lastDump);
            lastDump = now;
            lastDumpFrames = frames;
            float slowest = worst; worst = 0;
            try { System.IO.File.AppendAllText(DumpPath, now.ToString("0.0") + " (" + fps.ToString("0") + " fps, slowest frame " + (slowest * 1000).ToString("0") + " ms)  " + Summary() + "\n    holds by reason: " + Reasons() + "\n"); }
            catch (System.Exception) { }
        }

        public static void Reset() { reasons.Clear(); reasonCounts.Clear(); sections.Clear(); Lead = Hold = RedrawTotal = RedrawMax = 0; LeadCount = HoldCount = Redraws = 0; Count = Prompts = States = DuplicateStates = 0; lastState = null; TotalWait = MaxWait = PromptWait = MaxPromptWait = 0; MaxWaitWhat = ""; }

        /// <summary>A state identical to the one on screen was dropped without a redraw.</summary>
        internal static void Skipped() { States++; DuplicateStates++; }

        internal static void Applied(MTGFabric.Protocol.ServerMessage msg)
        {
            double wait;
            if (GameTime) { if (msg.SeenAt <= 0) return; wait = MTGFabric.UI.Anim.Now - msg.SeenAt; }
            else { if (msg.ReceivedAt <= 0) return; wait = Clock - msg.ReceivedAt; }
            Count++;
            TotalWait += wait;
            if (msg is MTGFabric.Protocol.StateMessage)
            {
                States++;
                if (GameTime && lastState != null && msg.Raw != null && Newtonsoft.Json.Linq.JToken.DeepEquals(lastState, msg.Raw)) DuplicateStates++;
                lastState = GameTime ? msg.Raw : null;
            }
            if (wait > MaxWait) { MaxWait = wait; MaxWaitWhat = msg.type; }
            // A question for the player (buttons, a choice): every moment it waits is a moment the player can't act.
            if (msg.type == "prompt" || msg.type == "request" || msg.type == "buttons")
            {
                Prompts++;
                PromptWait += wait;
                if (wait > MaxPromptWait) MaxPromptWait = wait;
            }
        }

        public static string Summary() =>
            $"{Count} messages, mean wait {(Count == 0 ? 0 : TotalWait / Count * 1000):0} ms, max {MaxWait * 1000:0} ms ({MaxWaitWhat}); " +
            $"{Prompts} prompts, mean {(Prompts == 0 ? 0 : PromptWait / Prompts * 1000):0} ms, max {MaxPromptWait * 1000:0} ms; " +
            $"{States} states ({DuplicateStates} identical to the one shown); " +
            $"leads {LeadCount} = {Lead:0.0}s, holds {HoldCount} = {Hold:0.0}s; {Redraws} redraws, mean {(Redraws == 0 ? 0 : RedrawTotal / Redraws * 1000):0.0} ms, max {RedrawMax * 1000:0} ms";
    }
}
