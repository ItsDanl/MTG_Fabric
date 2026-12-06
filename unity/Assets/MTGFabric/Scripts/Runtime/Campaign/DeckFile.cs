using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace MTGFabric.Campaign
{
    /// <summary>Reads a Forge .dck deck's main section ("2 Llanowar Elves|DOM|1") into one entry per copy.</summary>
    public static class DeckFile
    {
        public static List<string> ReadMain(string path) => ParseMain(File.ReadAllLines(path));

        public static List<string> ParseMain(IEnumerable<string> lines)
        {
            var cards = new List<string>();
            bool main = false;
            foreach (string raw in lines)
            {
                string line = raw.Trim();
                if (line.StartsWith("[")) { main = line.Equals("[Main]", System.StringComparison.OrdinalIgnoreCase); continue; }
                if (!main || line.Length == 0) continue;
                int space = line.IndexOf(' ');
                if (space <= 0 || !int.TryParse(line.Substring(0, space), out int n)) continue;
                string name = line.Substring(space + 1).Split('|')[0].Trim();
                cards.AddRange(Enumerable.Repeat(name, n));
            }
            return cards;
        }

        /// <summary>The starter decks a hero can pick: "Adventure - Low Green" → its file.</summary>
        public static Dictionary<string, string> Starters(string contentRoot)
        {
            string folder = Path.Combine(contentRoot, "campaign", "starters");
            return Directory.Exists(folder)
                ? Directory.GetFiles(folder, "*.dck").ToDictionary(Path.GetFileNameWithoutExtension, f => f)
                : new Dictionary<string, string>();
        }

        static readonly System.Collections.Generic.HashSet<string> Basics = new System.Collections.Generic.HashSet<string>
            { "Plains", "Island", "Swamp", "Mountain", "Forest", "Wastes" };

        /// <summary>
        /// The cards that give a deck its character, for a quick preview: non-basic cards it has only one copy of
        /// (in these starters, the rares and stars), then the rest.
        /// </summary>
        public static List<string> KeyCards(List<string> deck, int count) =>
            deck.Where(c => !Basics.Contains(c)).GroupBy(c => c).OrderBy(g => g.Count()).Select(g => g.Key).Take(count).ToList();

        /// <summary>"Adventure - Low Golgari" → "Golgari".</summary>
        public static string ShortName(string starter) =>
            starter == null ? "" : starter.Replace("Adventure - Low ", "").Trim();
    }
}
