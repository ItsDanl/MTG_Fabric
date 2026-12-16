using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace MTGFabric.Campaign
{
    public enum RunCheckpointAvailability { Resumable, Completed, Unavailable }

    public enum RunCheckpointProblem { None, Unreadable, InvalidSave, UnsupportedVersion, UnsafeLocation }

    /// <summary>A party member as the local save picker can show them, without a reconnect identity or cards.</summary>
    public sealed class RunPartyMember
    {
        public string Name { get; }
        public bool IsAi { get; }
        public int? Health { get; }
        public int? MaxHealth { get; }

        internal RunPartyMember(string name, bool isAi, int? health, int? maxHealth)
        {
            Name = name;
            IsAi = isAi;
            Health = health;
            MaxHealth = maxHealth;
        }
    }

    /// <summary>Local display data only. No invite codes, decks, inventory, or writable path.</summary>
    public sealed class RunCheckpoint
    {
        public string Id { get; }
        public bool IsLegacy => Id == RunCatalog.LegacyId;
        public DateTime? LastWriteUtc { get; }
        public RunCheckpointAvailability Availability { get; }
        public RunCheckpointProblem Problem { get; }
        public string Status { get; }
        public string Difficulty { get; }
        public int? Act { get; }
        public int? Floor { get; }
        public string Room { get; }
        public string EncounterKind { get; }
        public string EncounterEnemy { get; }
        public IReadOnlyList<RunPartyMember> Party { get; }
        internal byte[] Fingerprint { get; }

        internal RunCheckpoint(string id, DateTime? lastWriteUtc, RunCheckpointProblem problem)
        {
            Id = id;
            LastWriteUtc = lastWriteUtc;
            Availability = RunCheckpointAvailability.Unavailable;
            Problem = problem;
            Party = Array.Empty<RunPartyMember>();
        }

        internal RunCheckpoint(string id, DateTime lastWriteUtc, string status, string difficulty, int act, int floor,
            string room, string encounterKind, string encounterEnemy, List<RunPartyMember> party, byte[] fingerprint)
        {
            Id = id;
            LastWriteUtc = lastWriteUtc;
            Status = status;
            Availability = status == RunState.Status.Won || status == RunState.Status.Lost
                ? RunCheckpointAvailability.Completed : RunCheckpointAvailability.Resumable;
            Difficulty = difficulty;
            Act = act;
            Floor = floor;
            Room = room;
            EncounterKind = encounterKind;
            EncounterEnemy = encounterEnemy;
            Party = party.AsReadOnly();
            Fingerprint = fingerprint;
        }
    }

    /// <summary>
    /// Read-only snapshots of the host's adventure saves. The legacy run.json remains exactly where it is;
    /// future slots can appear beside it in saves/&lt;lowercase GUID&gt;.json. Opening the catalog never migrates data.
    /// </summary>
    public sealed class RunCatalog
    {
        public const string LegacyId = "legacy";
        public const string SlotsFolder = "saves";
        const string LegacyFile = "run.json";
        static readonly int LatestVersion = new RunState().version;
        static readonly JsonLoadSettings JsonOptions = new JsonLoadSettings
        {
            DuplicatePropertyNameHandling = DuplicatePropertyNameHandling.Error,
            LineInfoHandling = LineInfoHandling.Ignore,
        };

        public IReadOnlyList<RunCheckpoint> Checkpoints { get; }
        /// <summary>Some slots could not be listed; this does not imply that the library is empty.</summary>
        public bool SlotsDirectoryUnavailable { get; }

        RunCatalog(List<RunCheckpoint> checkpoints, bool slotsDirectoryUnavailable)
        {
            Checkpoints = Array.AsReadOnly(checkpoints.OrderByDescending(c => c.LastWriteUtc)
                .ThenBy(c => c.Id, StringComparer.Ordinal).ToArray());
            SlotsDirectoryUnavailable = slotsDirectoryUnavailable;
        }

        public static RunCatalog Discover(string campaignDirectory)
        {
            string root = FullRoot(campaignDirectory);
            var checkpoints = new List<RunCheckpoint>();
            bool? rootReady = SafeDirectory(root);
            if (rootReady != true) return new RunCatalog(checkpoints, rootReady == false);

            var legacy = Read(Path.Combine(root, LegacyFile), LegacyId, out _, optional: true);
            if (legacy != null) checkpoints.Add(legacy);

            string slots = Path.Combine(root, SlotsFolder);
            bool? slotsReady = SafeDirectory(slots);
            if (slotsReady != true) return new RunCatalog(checkpoints, slotsReady == false);

            string[] files;
            try { files = Directory.GetFiles(slots); }
            catch (DirectoryNotFoundException) { return new RunCatalog(checkpoints, false); }
            catch (IOException) { return new RunCatalog(checkpoints, true); }
            catch (UnauthorizedAccessException) { return new RunCatalog(checkpoints, true); }

            foreach (string file in files)
            {
                string name = Path.GetFileName(file);
                if (!name.EndsWith(".json", StringComparison.Ordinal)) continue;
                string id = Path.GetFileNameWithoutExtension(name);
                if (!IsSlotId(id)) continue;
                checkpoints.Add(Read(file, id, out _));
            }

            return new RunCatalog(checkpoints, false);
        }

        /// <summary>
        /// Load the exact saved checkpoint chosen from the catalog. A different generation, even with the same
        /// file timestamp, must be selected again. No disk writes or legacy migration happen here.
        /// </summary>
        public static bool TryReadResumable(string campaignDirectory, RunCheckpoint selected, out RunState run, out string path)
        {
            run = null;
            path = null;
            if (!TryResolveResumablePath(campaignDirectory, selected, out string file)) return false;
            var reread = Read(file, selected.Id, out RunState candidate, expectedFingerprint: selected.Fingerprint);
            if (reread?.Availability != RunCheckpointAvailability.Resumable) return false;
            CampaignRules.Upgrade(candidate);
            run = candidate;
            path = file;
            return true;
        }

        // Resolve the validated identity before the host takes its lease. The exact contents are read afterward.
        internal static bool TryResolveResumablePath(string campaignDirectory, RunCheckpoint selected, out string path)
        {
            path = null;
            if (selected?.Availability != RunCheckpointAvailability.Resumable || selected.Fingerprint == null) return false;
            string root = FullRoot(campaignDirectory);
            if (SafeDirectory(root) != true) return false;
            if (selected.Id == LegacyId) path = Path.Combine(root, LegacyFile);
            else
            {
                if (!IsSlotId(selected.Id)) return false;
                string slots = Path.Combine(root, SlotsFolder);
                if (SafeDirectory(slots) != true) return false;
                path = Path.Combine(slots, selected.Id + ".json");
            }
            return true;
        }

        static string FullRoot(string campaignDirectory)
        {
            if (string.IsNullOrWhiteSpace(campaignDirectory))
                throw new ArgumentException("Provide the campaign save directory.", nameof(campaignDirectory));
            return Path.GetFullPath(campaignDirectory);
        }

        static bool IsSlotId(string id) => Guid.TryParseExact(id, "N", out Guid guid) && id == guid.ToString("N");

        // Null means absent. A linked, inaccessible or non-directory location is not an empty library.
        static bool? SafeDirectory(string path)
        {
            try
            {
                var attributes = File.GetAttributes(path);
                return (attributes & FileAttributes.Directory) != 0 && (attributes & FileAttributes.ReparsePoint) == 0;
            }
            catch (FileNotFoundException) { return null; }
            catch (DirectoryNotFoundException) { return null; }
            catch (IOException) { return false; }
            catch (UnauthorizedAccessException) { return false; }
        }

        static RunCheckpoint Read(string file, string id, out RunState run, bool optional = false, byte[] expectedFingerprint = null)
        {
            run = null;
            DateTime? lastWrite = null;
            try
            {
                var attributes = File.GetAttributes(file);
                if ((attributes & (FileAttributes.ReparsePoint | FileAttributes.Directory)) != 0)
                    return new RunCheckpoint(id, null, RunCheckpointProblem.UnsafeLocation);
                lastWrite = File.GetLastWriteTimeUtc(file);
                using (var snapshot = new MemoryStream())
                {
                    // Scanning does not block an atomic save. For a selected slot, briefly prevent replacement
                    // while taking the exact snapshot that will be validated and returned.
                    FileShare share = expectedFingerprint == null ? FileShare.Read | FileShare.Delete : FileShare.Read;
                    using (var stream = new FileStream(file, FileMode.Open, FileAccess.Read, share)) stream.CopyTo(snapshot);
                    byte[] fingerprint;
                    using (var sha = SHA256.Create()) fingerprint = sha.ComputeHash(snapshot.GetBuffer(), 0, (int)snapshot.Length);
                    if (expectedFingerprint != null && !expectedFingerprint.SequenceEqual(fingerprint)) return null;
                    snapshot.Position = 0;
                    using (var input = new StreamReader(snapshot))
                    using (var reader = new JsonTextReader(input) { DateParseHandling = DateParseHandling.None })
                    {
                        var json = JObject.Load(reader, JsonOptions);
                        if (reader.Read()) return new RunCheckpoint(id, lastWrite, RunCheckpointProblem.InvalidSave);
                        return Describe(id, lastWrite.Value, json, fingerprint, out run);
                    }
                }
            }
            catch (FileNotFoundException) when (optional) { return null; }
            catch (DirectoryNotFoundException) when (optional) { return null; }
            catch (JsonException) { return new RunCheckpoint(id, lastWrite, RunCheckpointProblem.InvalidSave); }
            catch (IOException) { return new RunCheckpoint(id, lastWrite, RunCheckpointProblem.Unreadable); }
            catch (UnauthorizedAccessException) { return new RunCheckpoint(id, lastWrite, RunCheckpointProblem.Unreadable); }
        }

        static RunCheckpoint Describe(string id, DateTime lastWrite, JObject json, byte[] fingerprint, out RunState run)
        {
            run = null;
            RunCheckpoint Invalid() => new RunCheckpoint(id, lastWrite, RunCheckpointProblem.InvalidSave);
            int? version = Number(json, "version");
            if (version > LatestVersion)
                return new RunCheckpoint(id, lastWrite, RunCheckpointProblem.UnsupportedVersion);
            if (json["version"] != null && (!version.HasValue || version < 1)) return Invalid();

            // Older saves may omit optional fields. Require real party data, so a corrupt object like {} cannot
            // accidentally look like a valid empty lobby.
            string status = Text(json, "status");
            if (json["status"] == null) status = RunState.Status.Lobby;
            if (!KnownStatus(status)) return Invalid();
            int? act = json["act"] == null ? 1 : Number(json, "act");
            int? floor = json["floor"] == null ? 0 : Number(json, "floor");
            if (!act.HasValue || act < 1 || !floor.HasValue || floor < 0) return Invalid();
            var heroes = json["heroes"] as JArray;
            if (heroes == null || heroes.Count == 0) return Invalid();

            // The menu shows only the header, but a file with malformed deck or encounter data should not
            // look resumable. Check that the same save model can read the complete snapshot, without writing it.
            var candidate = json.ToObject<RunState>();
            if (status == RunState.Status.Fight && (candidate.Current == null || !candidate.Current.IsFight || candidate.Current.id < 1))
                return Invalid();

            var party = new List<RunPartyMember>(heroes.Count);
            var ids = new HashSet<string>(StringComparer.Ordinal);
            bool hasHuman = false;
            foreach (var token in heroes)
            {
                var hero = token as JObject;
                string heroId = Text(hero, "id");
                // Hero IDs also name per-seat deck files on resume. Keep persisted IDs as identifiers,
                // not filesystem paths, while accepting short IDs in legacy data.
                if (string.IsNullOrEmpty(heroId) ||
                    heroId.Any(c => !(c >= 'a' && c <= 'z' || c >= 'A' && c <= 'Z' || c >= '0' && c <= '9' || c == '-' || c == '_')) ||
                    !ids.Add(heroId)) return Invalid();
                var ai = hero["ai"];
                if (ai != null && ai.Type != JTokenType.Boolean) return Invalid();
                bool isAi = ai != null && ai.Value<bool>();
                hasHuman |= !isAi;
                party.Add(new RunPartyMember(Text(hero, "name"), isAi, Number(hero, "hp"), Number(hero, "maxHp")));
            }
            if (!hasHuman) return Invalid();

            var encounter = json["current"] as JObject;
            run = candidate;
            return new RunCheckpoint(id, lastWrite, status, Text(json, "difficulty"), act.Value, floor.Value,
                Text(json, "room"), Text(encounter, "kind"), Text(encounter, "enemy"), party, fingerprint);
        }

        static bool KnownStatus(string status)
        {
            switch (status)
            {
                case RunState.Status.Lobby:
                case RunState.Status.Map:
                case RunState.Status.Fight:
                case RunState.Status.Reward:
                case RunState.Status.Room:
                case RunState.Status.Won:
                case RunState.Status.Lost: return true;
                default: return false;
            }
        }

        static string Text(JObject obj, string name)
        {
            JToken token = obj?[name];
            return token?.Type == JTokenType.String ? token.Value<string>() : null;
        }

        static int? Number(JObject obj, string name)
        {
            JToken token = obj?[name];
            if (token?.Type == JTokenType.Integer &&
                int.TryParse(token.ToString(Formatting.None), NumberStyles.Integer, CultureInfo.InvariantCulture, out int value))
                return value;
            return null;
        }
    }
}
