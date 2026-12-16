using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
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

        /// <summary>Publish a complete standalone snapshot without deleting the previous file first.</summary>
        public static void Save(RunState run, string path) => Write(run, path, createOnly: false, expected: null);

        // The host holds the writer lease through both operations. Return the hash of exactly the bytes we wrote,
        // never a hash reread from disk after publication, which might already be a different writer's save.
        internal static byte[] CreateCheckpoint(RunState run, string path) => Write(run, path, createOnly: true, expected: null);

        internal static byte[] AdvanceCheckpoint(RunState run, string path, byte[] expected) =>
            Write(run, path, createOnly: false, expected: expected ?? throw new ArgumentNullException(nameof(expected)));

        internal sealed class CheckpointChangedException : IOException
        {
            internal CheckpointChangedException() : base("The active adventure checkpoint changed on disk.") { }
        }

        static byte[] Write(RunState run, string path, bool createOnly, byte[] expected)
        {
            if (run == null) throw new ArgumentNullException(nameof(run));
            byte[] bytes = Encoding.UTF8.GetBytes(ToJson(run, true));
            path = Path.GetFullPath(path);
            string folder = Path.GetDirectoryName(path);
            if (expected == null && !createOnly) Directory.CreateDirectory(folder);

            // Stage and flush beside the save, so the final move/replace stays on one volume.
            string tmp = Path.Combine(folder, Path.GetRandomFileName());
            var stream = new FileStream(tmp, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            try
            {
                using (stream)
                {
                    stream.Write(bytes, 0, bytes.Length);
                    stream.Flush(true);
                }
                using var sha = SHA256.Create();
                if (expected != null)
                {
                    // Exclude other cooperative hosts via the lease, and deny in-place writers until replacement.
                    // Deletion sharing is required for File.Replace; an outside program doing its own atomic
                    // replacement can still race this check. This is not an OS-wide compare-and-swap.
                    using var target = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
                    if (!sha.ComputeHash(target).SequenceEqual(expected)) throw new CheckpointChangedException();
                    Replace(tmp, path);
                }
                else if (createOnly || !File.Exists(path))
                    File.Move(tmp, path); // never clobber someone else's file while allocating the first checkpoint
                else Replace(tmp, path);
                return sha.ComputeHash(bytes);
            }
            finally
            {
                if (File.Exists(tmp)) File.Delete(tmp);
            }
        }

        static void Replace(string tmp, string path)
        {
            // On Windows a late ReplaceFile failure can leave the old file under the backup name.
            string previous = tmp + ".previous";
            try { File.Replace(tmp, path, previous); }
            catch when (File.Exists(previous) && !File.Exists(path))
            {
                File.Move(previous, path);
                throw;
            }
            File.Delete(previous);
        }

        /// <summary>The legacy single-save path; it remains a normal checkpoint in the adventure library.</summary>
        public static string DefaultPath => Path.Combine(UnityEngine.Application.persistentDataPath, "Campaign", "run.json");

        public static RunState Load(string path) => File.Exists(path) ? FromJson(File.ReadAllText(path)) : null;
    }
}
