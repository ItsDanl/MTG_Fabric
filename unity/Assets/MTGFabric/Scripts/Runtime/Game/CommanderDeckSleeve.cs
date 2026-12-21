using System;
using System.Globalization;
using System.Collections.Concurrent;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;
using MTGFabric.Cards;

namespace MTGFabric.Game
{
    /// <summary>A device-local sleeve for one physical Windows library file. Nothing is put in
    /// the deck itself. Copies and replacement imports have new file identities, even for the
    /// same name and bytes. Unsupported filesystems fall back to the profile.</summary>
    public sealed class CommanderDeckSleeve
    {
        public enum Result { Saved, Changed, Unavailable, WriteFailed, WriteUnconfirmed }
        // For this process only, keep rendering the last confirmed pin if a late filesystem
        // failure prevents readback of a replacement. Empty represents profile inheritance.
        static readonly ConcurrentDictionary<string, string> uncertain = new ConcurrentDictionary<string, string>();
        readonly string folder;
        readonly CommanderDeckBackdrop slots;
        readonly Action<string, string> replace;
        const FileAttributes Unsafe = FileAttributes.ReparsePoint | FileAttributes.Device | FileAttributes.Offline;
        public CommanderDeckSleeve(string folder) : this(folder, DeckLibrary.ReplaceRetainingPrevious) { }

        internal CommanderDeckSleeve(string folder, Action<string, string> replace)
        {
            this.folder = folder;
            this.replace = replace ?? throw new ArgumentNullException(nameof(replace));
            slots = new CommanderDeckBackdrop(folder, _ => null, (_, __) => { });
        }
        internal static CommanderDeckSleeve Local => new CommanderDeckSleeve(DeckLibrary.UserFolder);

        // File identities are obtained from the very same pinned read handle as the revision.
        // No filename, username, card, content hash or network value is stored in the marker.
        [StructLayout(LayoutKind.Sequential)]
        struct ByHandle
        {
            public uint Attributes, CreatedLow, CreatedHigh, AccessedLow, AccessedHigh,
                WrittenLow, WrittenHigh, Volume, SizeHigh, SizeLow, Links, IndexHigh, IndexLow;
        }
        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool GetFileInformationByHandle(SafeFileHandle handle, out ByHandle info);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        static extern bool GetVolumeInformationByHandleW(SafeFileHandle handle, IntPtr volumeName, uint nameLength,
            out uint serial, out uint maxComponent, out uint flags, StringBuilder fsName, uint fsNameLength);

        internal static string Identity(FileStream stream) => Identity(stream.SafeFileHandle, stream.Name);

        static string Identity(SafeFileHandle handle, string path)
        {
            if (Path.DirectorySeparatorChar != '\\') return null;
            try
            {
                var drive = new DriveInfo(Path.GetPathRoot(path));
                if (drive.DriveType != DriveType.Fixed && drive.DriveType != DriveType.Removable) return null;
                // The 64-bit file index is documented for NTFS. Never treat a truncated ReFS
                // identity or a network volume as sufficiently strong proof for a local pin.
                var fs = new StringBuilder(32);
                if (!GetVolumeInformationByHandleW(handle, IntPtr.Zero, 0,
                    out _, out _, out _, fs, (uint)fs.Capacity) || fs.ToString() != "NTFS") return null;
                if (!GetFileInformationByHandle(handle, out var i) ||
                    i.Links != 1 || i.Volume == 0 || (i.IndexHigh | i.IndexLow) == 0 ||
                    (i.CreatedHigh | i.CreatedLow) == 0 || (((FileAttributes)i.Attributes & Unsafe) != 0)) return null;
                return string.Format(CultureInfo.InvariantCulture, "{0:X8}{1:X8}{2:X8}{3:X8}{4:X8}",
                    i.Volume, i.IndexHigh, i.IndexLow, i.CreatedHigh, i.CreatedLow);
            }
            catch (Exception e) when (Expected(e) || e is DllNotFoundException || e is EntryPointNotFoundException) { return null; }
        }
        static bool Expected(Exception e) => e is IOException || e is UnauthorizedAccessException ||
            e is ArgumentException || e is NotSupportedException || e is System.Security.SecurityException;
        bool Eligible(string file) => slots.IsLocalSlot(file) &&
            (File.GetAttributes(folder) & Unsafe) == 0 && (File.GetAttributes(file) & Unsafe) == 0;
        string Records => Path.Combine(folder, ".fabric-local-sleeves-v1");
        static bool Valid(string choice) => CommanderSleeveChoice.IsKnown(choice);
        string Record(string id) => Path.Combine(Records, id + ".sleeve");

        bool SafeRecords()
        {
            if ((File.GetAttributes(folder) & Unsafe) != 0) return false;
            try { return (File.GetAttributes(Records) & (Unsafe | FileAttributes.Directory)) == FileAttributes.Directory; }
            catch (FileNotFoundException) { return true; }
            catch (DirectoryNotFoundException) { return true; }
        }
        static bool SafeRecord(string record)
        {
            try { return (File.GetAttributes(record) & (Unsafe | FileAttributes.Directory)) == 0; }
            catch (FileNotFoundException) { return true; }
            catch (DirectoryNotFoundException) { return true; }
        }
        // Cleanup is best-effort and stale records are inert. A caller obtains this action
        // before deleting or replacing a known local file and invokes it only after success.
        internal Action UponRetirement(string file)
        {
            try
            {
                if (!Eligible(file) || !SafeRecords()) return null;
                using var deck = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read);
                string id = Identity(deck);
                return id != null && File.Exists(Record(id)) ? () => Write(id, null) : (Action)null;
            }
            catch (Exception e) when (Expected(e)) { return null; }
        }

        public string Read(string file) => ReadCore(file, null, false);

        public string Read(string file, CommanderDeckBackdrop.FileRevision expected) =>
            ReadCore(file, expected, true);

        internal bool HasUnconfirmedSave(CommanderDeckBackdrop.FileRevision revision) =>
            revision?.SleeveIdentity != null && uncertain.ContainsKey(Record(revision.SleeveIdentity));

        string ReadCore(string file, CommanderDeckBackdrop.FileRevision expected, bool verify)
        {
            try
            {
                if (!Eligible(file) || (verify && expected?.SleeveIdentity == null)) return null;
                using var deck = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read);
                string id = Identity(deck);
                if (verify && (id != expected.SleeveIdentity || !expected.Matches(deck))) return null;
                return ReadRecord(id);
            }
            catch (Exception e) when (Expected(e)) { return null; }
        }

        string ReadRecord(string id)
        {
            if (id == null || !SafeRecords()) return null;
            string record = Record(id);
            if (uncertain.TryGetValue(record, out string confirmed)) return Valid(confirmed) ? confirmed : null;
            string actual = ReadRawRecord(record);
            return Valid(actual) ? actual : null;
        }

        static string ReadRawRecord(string record)
        {
            if (!SafeRecord(record)) throw new IOException("Unsafe sleeve record.");
            try
            {
                using var data = new FileStream(record, FileMode.Open, FileAccess.Read, FileShare.Read);
                if (data.Length != 7 && data.Length != 9) return "";
                using var reader = new StreamReader(data, Encoding.ASCII, false);
                return reader.ReadToEnd();
            }
            catch (FileNotFoundException) { return null; }
            catch (DirectoryNotFoundException) { return null; }
        }

        internal sealed class DestinationLease : IDisposable
        {
            readonly CommanderDeckSleeve store;
            FileStream deck;
            internal DestinationLease(CommanderDeckSleeve store, FileStream deck)
            {
                this.store = store;
                this.deck = deck;
            }

            // A rename must not retire the source unless the exact newly saved
            // destination is still pinned against writes/replacement, even for inheritance.
            internal bool TryRetireSource(string path, CommanderDeckBackdrop.FileRevision expected) =>
                deck != null && store.TryRetireDeck(path, expected);

            public void Dispose()
            {
                deck?.Dispose();
                deck = null;
            }
        }

        internal DestinationLease HoldDestination(string file, CommanderDeckBackdrop.FileRevision expected)
        {
            if (expected?.SleeveIdentity == null) return null;
            FileStream deck = null;
            try
            {
                if (!Eligible(file)) return null;
                deck = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read);
                if (Identity(deck) != expected.SleeveIdentity || !expected.Matches(deck)) return null;
                var lease = new DestinationLease(this, deck);
                deck = null;
                return lease;
            }
            catch (Exception e) when (Expected(e)) { return null; }
            finally { deck?.Dispose(); }
        }

        // Forge's local config references a path rather than deck bytes. A pinned launch
        // blocks ordinary writes until its first board, timeout, or cleanup. Inheritance
        // retains no launch lease and nothing changes on the wire.
        internal sealed class LaunchLease : IDisposable
        {
            readonly FileStream deck;
            internal CommanderDeckBackdrop.FileRevision Revision { get; }
            internal LaunchLease(FileStream deck, CommanderDeckBackdrop.FileRevision revision)
            {
                this.deck = deck;
                Revision = revision;
            }
            public void Dispose() => deck.Dispose();
        }

        internal LaunchLease PinForLaunch(string file) => OpenLaunchLease(file, includeUnsleeved: false);

        // A mat-only host must still keep the configured file under the same launch proof.
        internal LaunchLease PinAppearanceForLaunch(string file) => OpenLaunchLease(file, includeUnsleeved: true);

        LaunchLease OpenLaunchLease(string file, bool includeUnsleeved)
        {
            FileStream deck = null;
            try
            {
                if (!Eligible(file)) return null;
                deck = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read);
                var identity = Identity(deck);
                if (identity == null || (!includeUnsleeved && ReadRecord(identity) == null)) return null;
                var pin = new LaunchLease(deck, CommanderDeckBackdrop.FileRevision.Read(file, deck));
                deck = null;
                return pin;
            }
            catch (Exception e) when (Expected(e)) { return null; }
            finally { deck?.Dispose(); }
        }

        public Result SaveOnly(string file, CommanderDeckBackdrop.FileRevision expected, string sleeve)
        {
            if (expected?.SleeveIdentity == null || (sleeve != null && !Valid(sleeve))) return Result.Unavailable;
            try
            {
                if (!Eligible(file)) return Result.Unavailable;
                using var deck = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read);
                string id = Identity(deck);
                if (id == null) return Result.Unavailable;
                if (id != expected.SleeveIdentity || !expected.Matches(deck)) return Result.Changed;
                return Write(id, sleeve);
            }
            catch (Exception e) when (Expected(e)) { return Result.Unavailable; }
        }

        // Save failures before the atomic publish cannot truncate the equipped record.
        // Unknown/failed files are never overwritten by deleting them and then retrying.
        Result Write(string id, string sleeve)
        {
            string scratch = null, record = Record(id), previous = null;
            bool attemptedPublish = false;
            Result Unconfirmed()
            {
                uncertain.TryAdd(record, Valid(previous) ? previous : "");
                return Result.WriteUnconfirmed;
            }
            try
            {
                if (!SafeRecords()) return uncertain.ContainsKey(record) ? Result.WriteUnconfirmed : Result.WriteFailed;
                previous = ReadRawRecord(record);
                if (sleeve == null)
                {
                    attemptedPublish = true;
                    try { File.Delete(record); } catch (DirectoryNotFoundException) { }
                }
                else
                {
                    Directory.CreateDirectory(Records);
                    if (!SafeRecords()) return uncertain.ContainsKey(record) ? Result.WriteUnconfirmed : Result.WriteFailed;
                    string candidate = Path.Combine(Records, Guid.NewGuid().ToString("N") + ".tmp");
                    using (var file = new FileStream(candidate, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                    {
                        scratch = candidate;
                        byte[] bytes = Encoding.ASCII.GetBytes(sleeve);
                        file.Write(bytes, 0, bytes.Length);
                        file.Flush(true);
                    }
                    attemptedPublish = true;
                    if (previous != null) replace(scratch, record); else File.Move(scratch, record);
                    scratch = null;
                }
                uncertain.TryRemove(record, out _);
                return Result.Saved;
            }
            catch (Exception e) when (Expected(e))
            {
                if (uncertain.ContainsKey(record)) return Result.WriteUnconfirmed;
                if (!attemptedPublish) return Result.WriteFailed;
                try { return ReadRawRecord(record) == previous ? Result.WriteFailed : Unconfirmed(); }
                catch (Exception confirm) when (Expected(confirm)) { return Unconfirmed(); }
            }
            finally
            {
                if (scratch != null) try { File.Delete(scratch); } catch (Exception e) when (Expected(e)) { }
            }
        }

        public Result CarryTo(string previousSleeve, string target, CommanderDeckBackdrop.FileRevision expected,
            bool renamed, bool existed)
        {
            if (!renamed || existed || previousSleeve == null) return Result.Saved;
            return SaveOnly(target, expected, previousSleeve);
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        static extern SafeFileHandle CreateFileW(string name, uint access, FileShare share, IntPtr security,
            uint disposition, uint flags, IntPtr template);

        [DllImport("kernel32.dll")]
        static extern bool SetFileInformationByHandle(SafeFileHandle handle, uint infoClass, ref byte delete, uint size);

        // A true rename retires this exact file, not whatever is later installed at its
        // old path. A failed proof or deletion leaves the source and its sleeve intact.
        internal bool TryRetireDeck(string path, CommanderDeckBackdrop.FileRevision retired)
        {
            if (retired?.SleeveIdentity == null) return false;
            try
            {
                if (!Eligible(path)) return false;
                const uint GenericReadAndDelete = 0x80010000, OpenExisting = 3, OpenReparsePoint = 0x00200000;
                using var handle = CreateFileW(path, GenericReadAndDelete, FileShare.Read, IntPtr.Zero,
                    OpenExisting, OpenReparsePoint, IntPtr.Zero);
                if (handle.IsInvalid || Identity(handle, path) != retired.SleeveIdentity) return false;
                using (var stream = new FileStream(handle, FileAccess.Read))
                {
                    if (!retired.Matches(stream)) return false;
                    byte delete = 1;
                    const uint FileDispositionInfo = 4;
                    if (!SetFileInformationByHandle(handle, FileDispositionInfo, ref delete, 1)) return false;
                }
                Write(retired.SleeveIdentity, null);
                return true;
            }
            catch (Exception e) when (Expected(e) || e is DllNotFoundException || e is EntryPointNotFoundException)
            {
                return false;
            }
        }
    }
}
