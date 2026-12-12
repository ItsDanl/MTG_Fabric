using System.IO;
using Newtonsoft.Json;

namespace MTGFabric.Campaign
{
    /// <summary>Saves and loads a run (the host's copy) as JSON, and turns it into the text sent to every hero.</summary>
    public static class RunStore
    {
        public static string ToJson(RunState run, bool indented = false) =>
            JsonConvert.SerializeObject(run, indented ? Formatting.Indented : Formatting.None);

        /// <summary>Reads a run (a save, or the run the host sent) and brings an older one up to date.</summary>
        public static RunState FromJson(string json)
        {
            var run = JsonConvert.DeserializeObject<RunState>(json);
            if (run != null) CampaignRules.Upgrade(run);
            return run;
        }

        /// <summary>Writes to a temporary file first, so a crash mid-save never leaves a broken save behind.</summary>
        public static void Save(RunState run, string path)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            string tmp = path + ".tmp";
            File.WriteAllText(tmp, ToJson(run, true));
            if (File.Exists(path)) File.Delete(path);
            File.Move(tmp, path);
        }

        /// <summary>Where the host's game keeps its run (one at a time).</summary>
        public static string DefaultPath => Path.Combine(UnityEngine.Application.persistentDataPath, "Campaign", "run.json");

        public static RunState Load(string path) => File.Exists(path) ? FromJson(File.ReadAllText(path)) : null;
    }
}
