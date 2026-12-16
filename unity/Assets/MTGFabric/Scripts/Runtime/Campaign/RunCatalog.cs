using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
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

        internal RunCheckpoint(string id, DateTime? lastWriteUtc, RunCheckpointProblem problem)
        {
            Id = id;
            LastWriteUtc = lastWriteUtc;
            Availability = RunCheckpointAvailability.Unavailable;
            Problem = problem;
            Party = Array.Empty<RunPartyMember>();
        }

        internal RunCheckpoint(string id, DateTime lastWriteUtc, string status, string difficulty, int act, int floor,
            string room, string encounterKind, string encounterEnemy, List<RunPartyMember> party)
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
            if (string.IsNullOrWhiteSpace(campaignDirectory))
                throw new ArgumentException("Provide the campaign save directory.", nameof(campaignDirectory));

            string root = Path.GetFullPath(campaignDirectory);
            var checkpoints = new List<RunCheckpoint>();
            var legacy = Read(Path.Combine(root, LegacyFile), LegacyId, optional: true);
            if (legacy != null) checkpoints.Add(legacy);

            bool incomplete = false;
            string slots = Path.Combine(root, SlotsFolder);
            string[] files = Array.Empty<string>();
            try
            {
                FileAttributes attributes = File.GetAttributes(slots);
                if ((attributes & FileAttributes.Directory) == 0 || (attributes & FileAttributes.ReparsePoint) != 0)
                    incomplete = true;
                else
                    files = Directory.GetFiles(slots);
            }
            catch (FileNotFoundException) { } // no slot directory yet
            catch (DirectoryNotFoundException) { }
            catch (IOException) { incomplete = true; }
            catch (UnauthorizedAccessException) { incomplete = true; }

            foreach (string file in files)
            {
                string name = Path.GetFileName(file);
                if (!name.EndsWith(".json", StringComparison.Ordinal)) continue;
                string id = Path.GetFileNameWithoutExtension(name);
                if (!Guid.TryParseExact(id, "N", out Guid guid) || id != guid.ToString("N")) continue;
                checkpoints.Add(Read(file, id));
            }

            return new RunCatalog(checkpoints, incomplete);
        }

        static RunCheckpoint Read(string file, string id, bool optional = false)
        {
            DateTime? lastWrite = null;
            try
            {
                var attributes = File.GetAttributes(file);
                if ((attributes & (FileAttributes.ReparsePoint | FileAttributes.Directory)) != 0)
                    return new RunCheckpoint(id, null, RunCheckpointProblem.UnsafeLocation);
                lastWrite = File.GetLastWriteTimeUtc(file);
                // Do not block the host from atomically publishing a new generation while the menu is reading.
                using (var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete))
                using (var input = new StreamReader(stream))
                using (var reader = new JsonTextReader(input) { DateParseHandling = DateParseHandling.None })
                {
                    var json = JObject.Load(reader, JsonOptions);
                    if (reader.Read()) return new RunCheckpoint(id, lastWrite, RunCheckpointProblem.InvalidSave);
                    return Describe(id, lastWrite.Value, json);
                }
            }
            catch (FileNotFoundException) when (optional) { return null; }
            catch (DirectoryNotFoundException) when (optional) { return null; }
            catch (JsonException) { return new RunCheckpoint(id, lastWrite, RunCheckpointProblem.InvalidSave); }
            catch (IOException) { return new RunCheckpoint(id, lastWrite, RunCheckpointProblem.Unreadable); }
            catch (UnauthorizedAccessException) { return new RunCheckpoint(id, lastWrite, RunCheckpointProblem.Unreadable); }
        }

        static RunCheckpoint Describe(string id, DateTime lastWrite, JObject json)
        {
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
            var run = json.ToObject<RunState>();
            if (status == RunState.Status.Fight && (run.Current == null || !run.Current.IsFight || run.Current.id < 1))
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
            return new RunCheckpoint(id, lastWrite, status, Text(json, "difficulty"), act.Value, floor.Value,
                Text(json, "room"), Text(encounter, "kind"), Text(encounter, "enemy"), party);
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
