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

        public static int Count, Prompts;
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

        public static void Reset() { sections.Clear(); Lead = Hold = RedrawTotal = RedrawMax = 0; LeadCount = HoldCount = Redraws = 0; Count = Prompts = 0; TotalWait = MaxWait = PromptWait = MaxPromptWait = 0; MaxWaitWhat = ""; }

        internal static void Applied(MTGFabric.Protocol.ServerMessage msg)
        {
            if (msg.ReceivedAt <= 0) return;
            double wait = Clock - msg.ReceivedAt;
            Count++;
            TotalWait += wait;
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
            $"leads {LeadCount} = {Lead:0.0}s, holds {HoldCount} = {Hold:0.0}s; {Redraws} redraws, mean {(Redraws == 0 ? 0 : RedrawTotal / Redraws * 1000):0.0} ms, max {RedrawMax * 1000:0} ms";
    }
}
