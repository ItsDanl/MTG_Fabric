using System;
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

        /// <summary>Publish a complete checkpoint without deleting the previous one first.</summary>
        public static void Save(RunState run, string path)
        {
            if (run == null) throw new ArgumentNullException(nameof(run));
            string json = ToJson(run, true);
            path = Path.GetFullPath(path);
            string folder = Path.GetDirectoryName(path);
            Directory.CreateDirectory(folder);

            // Stage beside the save so the move/replace stays on one volume. Never truncate a stale
            // temporary file from a different save, or clean up a file we didn't create.
            string tmp = Path.Combine(folder, Path.GetRandomFileName());
            var stream = new FileStream(tmp, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            try
            {
                using (stream)
                using (var writer = new StreamWriter(stream))
                {
                    writer.Write(json);
                    writer.Flush();
                    stream.Flush(true);
                }

                if (!File.Exists(path))
                {
                    File.Move(tmp, path);
                    return;
                }

                // On Windows a late ReplaceFile failure can leave the old file under its backup
                // name. Restore it in that case, and always tell the host that the save failed.
                string previous = tmp + ".previous";
                try { File.Replace(tmp, path, previous); }
                catch when (File.Exists(previous) && !File.Exists(path))
                {
                    File.Move(previous, path);
                    throw;
                }
                File.Delete(previous);
            }
            finally
            {
                if (File.Exists(tmp)) File.Delete(tmp);
            }
        }

        /// <summary>Where the host's game keeps its run (one at a time).</summary>
        public static string DefaultPath => Path.Combine(UnityEngine.Application.persistentDataPath, "Campaign", "run.json");

        public static RunState Load(string path) => File.Exists(path) ? FromJson(File.ReadAllText(path)) : null;
    }
}
