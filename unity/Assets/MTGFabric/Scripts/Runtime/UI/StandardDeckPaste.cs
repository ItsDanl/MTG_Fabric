using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Deck = MTGFabric.UI.StandardQuickPlaySelection.Deck;

namespace MTGFabric.UI
{
    /// <summary>
    /// Structural preview only. Keep the original card names, printings, order and comments;
    /// LocalStandardDeckBounds and the pinned Forge catalog remain authoritative on Play.
    /// </summary>
    public sealed class StandardDeckPaste
    {
        // A bounded paste field, not a limit on files opened by the existing picker.
        public const int MaxCharacters = 32768; // even 3 UTF-8 bytes per character fits the 256 KiB snapshot
        public const int MaxName = 64;
        const int MaxEntry = 512, MaxCards = 256;
        static readonly Regex Entry = new Regex(@"^([0-9]+)x?[ \t]+\S");
        static readonly Regex Reserved = new Regex(
            @"^(?:CON|PRN|AUX|NUL|CLOCK\$|CONIN\$|CONOUT\$|(?:COM|LPT)[0-9\u00B9\u00B2\u00B3])(?: *\.|$)",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        static readonly UTF8Encoding Utf8 = new UTF8Encoding(false, true);

        readonly string text;
        public int Main { get; }
        public int Sideboard { get; }

        StandardDeckPaste(string text, int main, int sideboard)
        {
            this.text = text;
            Main = main;
            Sideboard = sideboard;
        }

        public static bool TryPreview(string source, out StandardDeckPaste preview, out string error)
        {
            preview = null;
            error = "Paste a deck list with one quantity and card name per line.";
            if (string.IsNullOrEmpty(source)) return false;
            if (source.Length > MaxCharacters)
            {
                error = "Paste up to 32,768 characters, or use a saved .txt file.";
                return false;
            }

            if (!ValidUnicode(source))
            {
                error = "Paste plain text without incomplete characters.";
                return false;
            }

            string text = source.Replace("\r\n", "\n").Replace('\r', '\n');
            int main = 0, side = 0, number = 0;
            bool inSideboard = false;
            using var reader = new StringReader(text);
            while (reader.ReadLine() is string raw)
            {
                number++;
                if (raw.Any(c => (char.IsControl(c) && c != '\t') || c == '\u2028' || c == '\u2029'))
                {
                    error = $"Line {number}: use plain text without control characters.";
                    return false;
                }
                string line = raw.Trim(' ', '\t');
                if (line.Length == 0 || line.StartsWith("//", StringComparison.Ordinal)) continue;
                if (line.Length > MaxEntry)
                {
                    error = $"Line {number}: entries can have at most {MaxEntry} characters.";
                    return false;
                }
                string header = line.EndsWith(":", StringComparison.Ordinal)
                    ? line.Substring(0, line.Length - 1).TrimEnd(' ', '\t') : line;
                if (header.Equals("Deck", StringComparison.OrdinalIgnoreCase)) { inSideboard = false; continue; }
                if (header.Equals("Sideboard", StringComparison.OrdinalIgnoreCase)) { inSideboard = true; continue; }
                var entry = Entry.Match(line);
                if (!entry.Success || line.Contains("://") || !int.TryParse(entry.Groups[1].Value, NumberStyles.None,
                        CultureInfo.InvariantCulture, out int count) || count < 1)
                {
                    error = $"Line {number}: use Deck, Sideboard or a positive quantity and card name.";
                    return false;
                }
                if (count > MaxCards - main - side)
                {
                    error = $"Line {number}: at most {MaxCards} cards, including the sideboard.";
                    return false;
                }
                if (inSideboard) side += count;
                else main += count;
            }
            if (main + side == 0) return false;
            preview = new StandardDeckPaste(text, main, side);
            error = null;
            return true;
        }

        static bool ValidUnicode(string value)
        {
            try { Utf8.GetByteCount(value); return true; }
            catch (EncoderFallbackException) { return false; }
        }

        public static string NameError(string name)
        {
            if (string.IsNullOrWhiteSpace(name)) return "Give the new deck a name.";
            if (name.Length > MaxName) return $"Use at most {MaxName} characters for the deck name.";
            if (!ValidUnicode(name) || name != name.Trim() || name[0] == '.' || name[name.Length - 1] == '.' || Reserved.IsMatch(name)
                || name.Any(c => "<>:\"/\\|?*".IndexOf(c) >= 0 || char.IsControl(c)
                    || char.GetUnicodeCategory(c) == UnicodeCategory.Format || c == '\u2028' || c == '\u2029'))
                return "Choose a plain file name, not a path or reserved name.";
            if (name.EndsWith(".txt", StringComparison.OrdinalIgnoreCase)) return "Enter a deck name without .txt.";
            return null;
        }

        /// <summary>Replace a selection with a complete, valid filename or leave the field unchanged.</summary>
        public static bool TryPasteName(string current, int anchor, int focus, string input, out string name, out int cursor)
        {
            name = current;
            cursor = focus;
            if (current == null || string.IsNullOrEmpty(input) || input.Length > MaxName) return false;
            anchor = Math.Clamp(anchor, 0, current.Length);
            focus = Math.Clamp(focus, 0, current.Length);
            int start = Math.Min(anchor, focus), length = Math.Abs(anchor - focus);
            if (current.Length - length > MaxName - input.Length) return false;
            string candidate = current.Remove(start, length).Insert(start, input);
            if (NameError(candidate) != null) return false;
            name = candidate;
            cursor = start + input.Length;
            return true;
        }

        /// <summary>Called only by Save &amp; select. The folder is supplied by the page, never the text fields.</summary>
        public bool TrySave(string directory, string name, out Deck saved, out string error)
        {
            saved = default;
            error = NameError(name);
            if (error != null) return false;
            error = "Couldn't save to your local Decks folder. Check the folder and try again.";
            string temporary = null;
            try
            {
                if (string.IsNullOrEmpty(directory) || directory.Split('/', '\\').Any(s => s == "." || s == "..")
                    || !string.Equals(Path.GetFileName(directory), "Decks", StringComparison.OrdinalIgnoreCase))
                    return false;
                string folder = StandardQuickPlayDeckFiles.LocalFolder(directory);
                if (folder == null) return false;

                string file = name + ".txt";
                if (Directory.EnumerateFileSystemEntries(folder).Any(path =>
                    string.Equals(Path.GetFileName(path), file, StringComparison.OrdinalIgnoreCase)))
                {
                    error = "That name is already in use. Choose a different name.";
                    return false;
                }

                // Stage beside the destination without a .txt extension. Move refuses an existing
                // destination even if another save creates it between the name check and publication.
                string destination = Path.Combine(folder, file);
                string stage = Path.Combine(folder, ".standard-" + Guid.NewGuid().ToString("N") + ".tmp");
                byte[] bytes = Utf8.GetBytes(text);
                using (var output = new FileStream(stage, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    temporary = stage;
                    output.Write(bytes, 0, bytes.Length);
                }
                File.Move(stage, destination);
                temporary = null;
                saved = new Deck(name, destination);
                error = null;
                return true;
            }
            catch (Exception e) when (FileError(e)) { return false; }
            finally
            {
                if (temporary != null)
                {
                    try { File.Delete(temporary); }
                    catch (Exception e) when (FileError(e)) { /* Only our own unpublished temporary file. */ }
                }
            }
        }

        static bool FileError(Exception e) => e is IOException || e is UnauthorizedAccessException
            || e is ArgumentException || e is NotSupportedException || e is System.Security.SecurityException;
    }
}
