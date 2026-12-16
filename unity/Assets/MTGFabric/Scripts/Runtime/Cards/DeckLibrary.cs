using System.Collections.Generic;
using System.IO;
using System.Linq;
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

        /// <summary>Saves pasted deck text. Returns the file path, or null with an explanation in <paramref name="error"/>.</summary>
        public static string Save(string name, string text, out string error) => Save(name, text, out error, out _);

        internal static string Save(string name, string text, out string error, out bool existed)
        {
            existed = false;
            error = null;
            name = (name ?? "").Trim();
            foreach (char c in Path.GetInvalidFileNameChars()) name = name.Replace(c, '_');
            if (name.Length == 0) { error = "Give the deck a name."; return null; }
            Directory.CreateDirectory(UserFolder);
            string path = Path.Combine(UserFolder, name + ".txt");
            existed = File.Exists(path);
            File.WriteAllText(path, text.Replace("\r\n", "\n"));
            return path;
        }
    }
}
