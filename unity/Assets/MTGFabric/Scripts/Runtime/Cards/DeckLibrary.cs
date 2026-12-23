using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using MTGFabric.Game;
using UnityEngine;

namespace MTGFabric.Cards
{
    /// <summary>
    /// Deck files in Moxfield "Export for MTG Arena" text format (parsed and validated by Forge's side, DeckText.java).
    /// Your imported decks live in the user data folder; the repo's test decks are listed too.
    /// </summary>
    public static class DeckLibrary
    {
        public static string UserFolder => Path.Combine(Application.persistentDataPath, "Decks");

        public static List<string> List(string repoRoot)
        {
            Directory.CreateDirectory(UserFolder);
            var files = Directory.GetFiles(UserFolder, "*.txt").OrderBy(Path.GetFileName).ToList();
            string testDecks = repoRoot == null ? null : Path.Combine(repoRoot, "bridge", "test-decks");
            if (testDecks != null && Directory.Exists(testDecks))
                // "test-*" decks only exist for the automated tests (they start games directly): not for players.
                files.AddRange(Directory.GetFiles(testDecks, "*.txt").Where(f => !Path.GetFileName(f).StartsWith("test-"))
                    .OrderBy(Path.GetFileName));
            return files;
        }

        public static string DisplayName(string file) => Path.GetFileNameWithoutExtension(file);

        /// <summary>A deck named like a file ("green-omnath") reads like a name; any other name stays as its owner wrote it.</summary>
        public static string SpokenName(string name) => string.IsNullOrEmpty(name) || name.Any(char.IsUpper) || name.Contains(' ') ? name
            : System.Globalization.CultureInfo.InvariantCulture.TextInfo.ToTitleCase(name.Replace('-', ' ').Replace('_', ' '));

        /// <summary>Saves pasted deck text. Returns the file path, or null with an explanation in <paramref name="error"/>.</summary>
        public static string Save(string name, string text, out string error) =>
            SaveFreshIn(UserFolder, name, text, false, out error, out _); // replacement imports never reuse a sleeve identity

        internal static string Save(string name, string text, out string error, out bool existed, bool copyOnly = false) =>
            SaveIn(UserFolder, name, text, copyOnly, out error, out existed);

        internal static string SaveIn(string folder, string name, string text, bool copyOnly, out string error, out bool existed)
            => SaveCore(folder, name, text, copyOnly, false, null, out error, out existed, out _);

        internal static string SaveFreshIn(string folder, string name, string text, bool copyOnly, out string error, out bool existed)
            => SaveCore(folder, name, text, copyOnly, true, null, out error, out existed, out _);

        internal static string SaveEditor(string name, string text, bool fresh,
            CommanderDeckBackdrop.FileRevision expected, out string error, out bool existed,
            out CommanderDeckBackdrop.FileRevision published) =>
            SaveEditorIn(UserFolder, name, text, fresh, expected, out error, out existed, out published);

        internal static string SaveEditorIn(string folder, string name, string text, bool fresh,
            CommanderDeckBackdrop.FileRevision expected, out string error, out bool existed,
            out CommanderDeckBackdrop.FileRevision published) =>
            SaveCore(folder, name, text, fresh, false, fresh ? null : expected, out error, out existed, out published,
                captureRevision: true);

        static string FileStem(string name)
        {
            name = (name ?? "").Trim();
            foreach (char c in Path.GetInvalidFileNameChars()) name = name.Replace(c, '_');
            return name;
        }

        internal static string SaveImport(string name, string text, out string error, System.Func<string, System.Action> retire)
        {
            string stem = FileStem(name);
            var forget = stem.Length == 0 ? null : retire?.Invoke(Path.Combine(UserFolder, stem + ".txt"));
            string result = Save(name, text, out error);
            if (result != null) forget?.Invoke();
            return result;
        }

        internal static bool SameTarget(string file, string name) => file != null &&
            string.Equals(Path.GetFileNameWithoutExtension(file), FileStem(name),
                Path.DirectorySeparatorChar == '\\' ? System.StringComparison.OrdinalIgnoreCase : System.StringComparison.Ordinal);

        // ReplaceFile on Windows can report a late failure after moving the old destination.
        // Restore it if the destination is absent; after a successful publish, failed scratch
        // cleanup is not grounds to report a failed save or to overwrite the new destination.
        internal static void ReplaceRetainingPrevious(string staged, string target)
        {
            string backup = staged + ".previous";
            try { File.Replace(staged, target, backup); }
            catch when (File.Exists(backup) && !File.Exists(target))
            {
                File.Move(backup, target);
                throw;
            }
            try { File.Delete(backup); }
            catch (IOException) { }
            catch (System.UnauthorizedAccessException) { }
        }

        static string SaveCore(string folder, string name, string text, bool copyOnly, bool freshIdentity,
            CommanderDeckBackdrop.FileRevision expected, out string error, out bool existed,
            out CommanderDeckBackdrop.FileRevision published, bool captureRevision = false)
        {
            existed = false;
            published = null;
            error = null;
            name = FileStem(name);
            if (name.Length == 0) { error = "Give the deck a name."; return null; }
            string path = Path.Combine(folder, name + ".txt");
            if (!copyOnly && !freshIdentity)
            {
                if (captureRevision)
                {
                    try
                    {
                        // Do not truncate a file that was swapped since the editor loaded it.
                        using var deck = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.Read);
                        if (expected == null || !expected.MatchesFile(deck))
                        {
                            error = "Deck changed outside Fabric. Reopen it; your edits were not saved.";
                            return null;
                        }
                        existed = true;
                        deck.Position = 0;
                        deck.SetLength(0);
                        using (var writer = new StreamWriter(deck, new UTF8Encoding(false), 1024, leaveOpen: true))
                            writer.Write(text.Replace("\r\n", "\n"));
                        published = CommanderDeckBackdrop.FileRevision.Read(path, deck);
                        return path;
                    }
                    catch (IOException) { error = "Deck unavailable. Reopen it or retry Save."; return null; }
                    catch (System.UnauthorizedAccessException) { error = "Deck is not writable."; return null; }
                }
                Directory.CreateDirectory(folder);
                existed = File.Exists(path);
                File.WriteAllText(path, text.Replace("\r\n", "\n"));
                return path;
            }

            // A deck opened outside the user's library is a new local copy, not permission to
            // replace a same-name local deck. Stage beside the destination, then move without
            // replacing it; a failed write never leaves a partial deck in the library.
            string pending = Path.Combine(folder, System.Guid.NewGuid().ToString("N") + ".decktmp");
            bool ownsStagingFile = false;
            try
            {
                Directory.CreateDirectory(folder);
                if (captureRevision)
                {
                    // Acquire one handle from creation through publication. It identifies this
                    // file even if another process installs a different one at the target name.
                    using var output = new FileStream(pending, FileMode.CreateNew, FileAccess.ReadWrite,
                        FileShare.Read | FileShare.Delete);
                    ownsStagingFile = true;
                    using (var writer = new StreamWriter(output, new UTF8Encoding(false), 1024, leaveOpen: true))
                        writer.Write(text.Replace("\r\n", "\n"));
                    output.Flush(true);
                    existed = File.Exists(path);
                    File.Move(pending, path);
                    ownsStagingFile = false;
                    published = CommanderDeckBackdrop.FileRevision.Read(path, output);
                }
                else
                {
                    using (var output = new FileStream(pending, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                    {
                        ownsStagingFile = true;
                        using var writer = new StreamWriter(output);
                        writer.Write(text.Replace("\r\n", "\n"));
                    }
                    // Imports may replace a slot but never reuse the replaced deck's physical identity.
                    existed = File.Exists(path);
                    if (!copyOnly && existed) ReplaceRetainingPrevious(pending, path);
                    else File.Move(pending, path);
                    ownsStagingFile = false;
                }
                return path;
            }
            catch (IOException)
            {
                existed = File.Exists(path);
                error = copyOnly && existed ? "A local deck already has that name. Choose a different name for this copy."
                    : "Could not save this local copy. Try a different name or check the decks folder.";
                return null;
            }
            catch (System.UnauthorizedAccessException)
            {
                error = "Could not save this local copy. Check that the decks folder is writable.";
                return null;
            }
            finally
            {
                if (ownsStagingFile)
                {
                    try { File.Delete(pending); }
                    catch (IOException) { } // ignored scratch, not visible as a deck
                    catch (System.UnauthorizedAccessException) { }
                }
            }
        }
    }
}
