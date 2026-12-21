using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using MTGFabric.Cards;
using MTGFabric.Engine;
using MTGFabric.Protocol;
using UnityEngine;

namespace MTGFabric.Game
{
    /// <summary>
    /// Local presentation only. As with DeckLegality, a local file slot identifies a deck.
    /// Never amend a deck export, join message, rejoin ticket, or the server's setup.
    /// No override (including unknown future IDs) means follow the current profile.
    /// </summary>
    public sealed class CommanderDeckBackdrop
    {
        public enum Mat { Stone, Astral }

        readonly string folder;
        readonly Func<string, string> read;
        readonly Action<string, string> write;
        readonly Func<string, string> readSleeve;
        readonly Func<string, FileRevision, string> readVerifiedSleeve;

        // A null write removes just this versioned per-deck key. Tests inject a memory store.
        public CommanderDeckBackdrop(string folder, Func<string, string> read, Action<string, string> write,
            Func<string, string> readSleeve = null, Func<string, FileRevision, string> readVerifiedSleeve = null)
        {
            this.folder = folder;
            this.read = read ?? throw new ArgumentNullException(nameof(read));
            this.write = write ?? throw new ArgumentNullException(nameof(write));
            this.readSleeve = readSleeve;
            this.readVerifiedSleeve = readVerifiedSleeve;
        }

        internal static CommanderDeckBackdrop Local => new CommanderDeckBackdrop(DeckLibrary.UserFolder,
            key => PlayerPrefs.GetString(key, ""), (key, id) =>
            {
                if (id != null) PlayerPrefs.SetString(key, id);
                else if (PlayerPrefs.HasKey(key)) PlayerPrefs.DeleteKey(key);
                else return;
                PlayerPrefs.Save();
            }, readVerifiedSleeve: (file, revision) => CommanderDeckSleeve.Local.Read(file, revision));

        internal static Mat? Parse(string id) => id switch
        {
            CommanderBackdropChoice.Stone => Mat.Stone,
            CommanderBackdropChoice.Astral => Mat.Astral,
            _ => null,
        };
        static string Id(Mat? mat) => mat switch
        {
            Mat.Stone => CommanderBackdropChoice.Stone,
            Mat.Astral => CommanderBackdropChoice.Astral,
            _ => null,
        };

        // Table paint must never read files or query PlayerPrefs every frame.
        public static string Resolve(GameSession session, string profile) =>
            Id(session?.LocalDeckBackdrop ?? Parse(profile)) ?? CommanderBackdropChoice.Stone;

        // Only a direct child of DeckLibrary.UserFolder can own a slot. Keep deck paths, names,
        // card identities and file contents out of the value. The opaque key never leaves this PC.
        string Key(string file)
        {
            if (string.IsNullOrWhiteSpace(folder) || string.IsNullOrWhiteSpace(file) ||
                file.IndexOf('\0') >= 0 || file.StartsWith(@"\\", StringComparison.Ordinal) ||
                file.StartsWith("//", StringComparison.Ordinal) ||
                !Path.IsPathFullyQualified(file) || !Path.IsPathFullyQualified(folder)) return null;
            try
            {
                var comparison = Path.DirectorySeparatorChar == '\\' ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
                string path = Path.GetFullPath(file);
                if (!string.Equals(Path.GetDirectoryName(path), Path.GetFullPath(folder)
                    .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar), comparison)) return null;
                string name = Path.GetFileName(path);
                if (name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 ||
                    !name.EndsWith(".txt", StringComparison.OrdinalIgnoreCase) ||
                    string.IsNullOrWhiteSpace(Path.GetFileNameWithoutExtension(path))) return null;
                if (comparison == StringComparison.OrdinalIgnoreCase) path = path.ToUpperInvariant();
                using var sha = SHA256.Create();
                return "commanderBackdrop.deck.v1." +
                    BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(path))).Replace("-", "");
            }
            catch (Exception e) when (e is ArgumentException || e is IOException || e is NotSupportedException ||
                e is System.Security.SecurityException || e is CryptographicException) { return null; }
        }

        internal bool IsLocalSlot(string file) => Key(file) != null;

        /// <summary>Local, in-memory byte identity. Never put the hash or deck text in the preference store.</summary>
        public sealed class FileRevision
        {
            readonly byte[] digest;
            public string Name { get; }
            public string Text { get; }

            internal string SleeveIdentity { get; }

            FileRevision(string name, string text, byte[] digest, string sleeveIdentity)
            {
                Name = name;
                Text = text;
                this.digest = digest;
                SleeveIdentity = sleeveIdentity;
            }

            public static FileRevision Read(string file)
            {
                using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read);
                return Read(file, stream);
            }

            internal static FileRevision Read(string file, FileStream stream)
            {
                stream.Position = 0;
                string id = CommanderDeckSleeve.Identity(stream);
                using var sha = SHA256.Create();
                byte[] digest = sha.ComputeHash(stream);
                stream.Position = 0;
                using var input = new StreamReader(stream, Encoding.UTF8, detectEncodingFromByteOrderMarks: true,
                    bufferSize: 1024, leaveOpen: true);
                return new FileRevision(Path.GetFileNameWithoutExtension(file), input.ReadToEnd(), digest, id);
            }

            public bool SameBytes(FileRevision other) => other != null && digest.SequenceEqual(other.digest);
            internal bool SamePhysicalRevision(FileRevision other) =>
                SleeveIdentity != null && SleeveIdentity == other?.SleeveIdentity && SameBytes(other);
            internal bool MatchesFile(FileStream stream) =>
                (SleeveIdentity == null || SleeveIdentity == CommanderDeckSleeve.Identity(stream)) && Matches(stream);

            public bool ReuseEditor(FileRevision next, string path, string nextPath, string baseline, string edited,
                out string restoredName)
            {
                bool reuse = next != null && nextPath != null && string.Equals(path, nextPath, StringComparison.Ordinal) &&
                    SleeveIdentity == next.SleeveIdentity && SameBytes(next) && string.Equals(baseline, edited, StringComparison.Ordinal);
                restoredName = reuse ? next.Name : null; // never carry an abandoned text-box rename on reopen
                return reuse;
            }

            internal bool Matches(Stream stream)
            {
                using var sha = SHA256.Create();
                return sha.ComputeHash(stream).SequenceEqual(digest);
            }

            public bool IsCurrent(string file)
            {
                try
                {
                    using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read);
                    return MatchesFile(stream);
                }
                catch (Exception error) when (Unreadable(error)) { return false; }
            }
        }

        static bool Unreadable(Exception error) => error is IOException || error is UnauthorizedAccessException ||
            error is ArgumentException || error is NotSupportedException || error is System.Security.SecurityException;

        public enum PreferenceSave { Saved, Changed, Unavailable, WriteFailed }

        /// <summary>
        /// Write only the cosmetic key, never the deck. On Windows, keep a shared-read handle open
        /// to block ordinary writes and replacement of this exact local file until the commit finishes.
        /// </summary>
        public PreferenceSave SaveOnly(string file, FileRevision expected, Mat? edit, Retirements pending = null)
        {
            if (Key(file) == null || expected == null) return PreferenceSave.Unavailable;
            try
            {
                if ((File.GetAttributes(file) & (FileAttributes.ReparsePoint | FileAttributes.Offline | FileAttributes.Device)) != 0)
                    return PreferenceSave.Unavailable;
                using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read);
                if (!expected.Matches(stream)) return PreferenceSave.Changed;
                if (!Set(file, edit)) return PreferenceSave.WriteFailed;
                pending?.AfterWrite(this, file);
                return PreferenceSave.Saved;
            }
            catch (Exception error) when (Unreadable(error)) { return PreferenceSave.Unavailable; }
        }

        /// <summary>Retry cleanup only after the destination choice is durable; never clear a reused filename.</summary>
        public sealed class Retirements
        {
            readonly Dictionary<string, string> paths = new Dictionary<string, string>();
            internal void Hold(string key, string file) => paths[key] = file;
            public void Clear() => paths.Clear();

            internal void AfterWrite(CommanderDeckBackdrop store, string current)
            {
                string activeKey = store.Key(current);
                foreach (var item in paths.ToArray())
                {
                    if (item.Key == activeKey) { paths.Remove(item.Key); continue; }
                    try
                    {
                        File.GetAttributes(item.Value); // regenerated/another deck now owns this slot
                        paths.Remove(item.Key);
                    }
                    catch (FileNotFoundException) { if (store.Set(item.Value, null)) paths.Remove(item.Key); }
                    catch (DirectoryNotFoundException) { if (store.Set(item.Value, null)) paths.Remove(item.Key); }
                    catch (Exception error) when (Unreadable(error)) { /* unsafe to infer a deletion */ }
                }
            }
        }

        /// <summary>Staged with the deck editor's other unsaved changes, not recorded by a tile click.</summary>
        public sealed class EditChoice
        {
            public bool Editable { get; private set; }
            public Mat? Saved { get; private set; }
            public Mat? Selected { get; private set; }
            public bool Failed { get; private set; }
            public bool Dirty => Editable && (Failed || Saved != Selected);

            public void Open(bool editable, Mat? saved)
            {
                Editable = editable;
                Saved = Selected = editable ? saved : null;
                Failed = false;
            }

            public bool Select(Mat? choice)
            {
                if (!Editable || (choice.HasValue && Id(choice) == null) || choice == Selected) return false;
                Selected = choice;
                return true;
            }

            public void RetainAfterFailure(Mat? intended)
            {
                Editable = true;
                Selected = intended;
                Failed = true; // SetString can succeed in memory while the save still fails
            }
        }

        public Mat? Read(string file)
        {
            string key = Key(file);
            if (key == null) return null;
            try { return Parse(read(key)); }
            catch (PlayerPrefsException) { return null; }
        }

        public bool Set(string file, Mat? choice)
        {
            string key = Key(file);
            string id = Id(choice);
            if (key == null || (choice.HasValue && id == null)) return false;
            try { write(key, id); return true; }
            catch (PlayerPrefsException) { return false; } // a full preference store must not block a deck save
        }

        // Called only after the editor has saved successfully. A same-slot edit keeps its choice.
        // Duplicating, importing or overwriting an occupied destination inherits unless explicitly equipped.
        public bool Saved(string previous, string target, bool existed, bool renamed,
            bool hasEdit = false, Mat? edit = null, Retirements pending = null)
        {
            string to = Key(target);
            if (to == null) return !hasEdit;
            string from = Key(previous);
            if (existed && from == to && !hasEdit) return true;
            bool moved = renamed && from != null && from != to;
            if (moved) pending?.Hold(from, previous);
            if (!Set(target, hasEdit ? edit : moved && !existed ? Read(previous) : null))
                return false; // keep old preferences pending when writing the replacement failed
            if (pending != null) pending.AfterWrite(this, target);
            else if (moved) Set(previous, null);
            return true;
        }

        // Only the first human's own file in an ordinary local setup is known here.
        // For online hosts, remember this opaque slot only until their first submission.
        internal static string SetupSleeveFile(GameSetup setup) =>
            setup?.mode == "Commander" && !setup.dev && setup.HostPort == 0 &&
            setup.seats?.Count >= 3 && setup.seats[0]?.human == true ? setup.seats[0].deck : null;

        public void BindLocal(GameSession session, GameSetup setup, FileRevision launchRevision = null)
        {
            if (session == null) return;
            session.ClearLocalLobbyBackdrop();
            session.LocalHostDeckSlot = null;
            session.LocalHostSleeveRevision = null;
            string file = SetupSleeveFile(setup);
            if (file == null) return;
            if (setup.seats.Skip(1).All(s => s?.human == false))
            {
                session.LocalDeckBackdrop = Read(file);
                var sleeve = readVerifiedSleeve != null ? readVerifiedSleeve(file, launchRevision) : readSleeve?.Invoke(file);
                session.BindDeckSleeve(sleeve, 1, launchDependent: true);
            }
            else if (setup.seats.Skip(1).Any(s => s?.human == true && s.deck == null))
            {
                session.LocalHostDeckSlot = Key(file);
                session.LocalHostSleeveRevision = launchRevision;
            }
        }

        internal bool TakeInitialHostSlot(GameSession session, string file)
        {
            if (session == null) return false;
            string slot = session.LocalHostDeckSlot;
            session.LocalHostDeckSlot = null; // even a failed or different first submission consumes this fact
            return slot != null && string.Equals(slot, Key(file), StringComparison.Ordinal);
        }

        internal void BindLobby(GameSession session, LobbyMessage lobby, string file, string name, bool sent,
            double queuedAt, bool sameHostSlot)
        {
            session?.QueueLocalLobbyBackdrop(lobby, name, sent ? Read(file) : null, sent, queuedAt, sameHostSlot,
                sent ? readSleeve?.Invoke(file) : null);
        }

        internal void BindVerifiedLobby(GameSession session, LobbyMessage lobby, string file, FileRevision snapshot,
            bool sent, double queuedAt, bool sameHostSlot, bool sameHostRevision)
        {
            session?.QueueLocalLobbyBackdrop(lobby, snapshot.Name, sent ? Read(file) : null, sent, queuedAt, sameHostSlot,
                sent ? readVerifiedSleeve?.Invoke(file, snapshot) : null, sameHostRevision);
        }

        /// <summary>
        /// On older peers lobbyDeck is an ordered TCP command, but its send result means only queued.
        /// Use the next demonstrably different server deck echo for this connection/seat, not MyDeck
        /// or a coincidentally matching name from an old/ambiguous send. No new wire field.
        /// </summary>
        public sealed class LobbyChoice
        {
            readonly HashSet<string> outstandingNames = new HashSet<string>(StringComparer.Ordinal);
            string name;
            Mat? choice;
            double queuedAt;
            int seat;
            bool accepted;
            string sleeve;
            // Both cosmetics use the same one-shot host exemption and the same server echo.
            public string AcceptedSleeve => accepted ? sleeve : null;
            internal void DiscardLaunchSleeve() => sleeve = null;

            public void Clear()
            {
                name = null;
                choice = null;
                sleeve = null;
                accepted = false;
                // A previous send may still arrive; remember its name until a newer send is confirmed.
            }

            static LobbySeat OwnSeat(LobbyMessage lobby)
            {
                if (lobby?.mode != "Commander" || lobby.you <= 0 || lobby.seats == null || lobby.seats.Count < 3)
                    return null;
                LobbySeat own = null;
                foreach (var entry in lobby.seats)
                {
                    if (entry == null || entry.seat != lobby.you) continue;
                    if (own != null || entry.ai || !entry.connected) return null;
                    own = entry;
                }
                return own;
            }

            public Mat? Queue(LobbyMessage current, string deckName, Mat? selected, bool sent, double now,
                bool sameHostSlot = false, string sleeve = null, bool sameHostRevision = true)
            {
                Clear();
                if (!sent || string.IsNullOrWhiteSpace(deckName) || !(now > 0) || double.IsInfinity(now)) return null;
                var me = OwnSeat(current);
                if (me == null) return null;
                bool sameName = string.Equals(me.deckName, deckName, StringComparison.Ordinal);
                // Only the owner of the first seat can know its exact setup slot. The existing
                // and replacement decks then point to the same local slot even before Forge reads the queue.
                bool preserved = sameHostSlot && me.seat == 1 && sameName;
                if (!outstandingNames.Add(deckName) || (sameName && !preserved)) return null;
                name = deckName;
                choice = selected;
                bool validSleeve = CommanderSleeveChoice.IsKnown(sleeve);
                this.sleeve = validSleeve && (!preserved || sameHostRevision) ? sleeve : null;
                seat = me.seat;
                queuedAt = now;
                accepted = preserved;
                if (preserved) outstandingNames.Clear();
                return preserved ? choice : null;
            }

            public Mat? Receive(LobbyMessage message)
            {
                if (name == null) return null;
                var me = OwnSeat(message);
                if (me == null || me.seat != seat) { Clear(); return null; }
                if (!(message.ReceivedAt > queuedAt)) return accepted ? choice : null;
                bool same = string.Equals(me.deckName, name, StringComparison.Ordinal);
                if (accepted)
                {
                    if (!same) Clear();
                    return choice;
                }
                if (!same || me.ready) return null;
                accepted = true;
                outstandingNames.Clear(); // the ordered transport has processed earlier deck edits
                return choice;
            }
        }
    }
}
