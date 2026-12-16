using System;
using System.Collections.Generic;
using System.Text;

namespace MTGFabric.Cards
{
    /// <summary>
    /// A snapshot of one local deck's searchable names. Build alongside its tile, never from disk while typing.
    /// Keep names separate: a phrase cannot match the tail of one card and the start of the next.
    /// </summary>
    public sealed class DeckLibrarySearch
    {
        readonly string names;

        public DeckLibrarySearch(DeckModel deck)
        {
            var buffer = new StringBuilder();
            AppendName(buffer, deck.Name);
            Add(deck.Commanders);
            Add(deck.Main);
            Add(deck.Sideboard);
            names = buffer.ToString();

            void Add(List<DeckModel.Entry> entries)
            {
                foreach (var entry in entries)
                {
                    if (entry.Count <= 0) continue;
                    buffer.Append('\n');
                    AppendName(buffer, entry.Name);
                }
            }
        }

        /// <summary>One literal phrase per query. Trim and fold it once for the whole grid.</summary>
        public static Predicate<DeckLibrarySearch> Compile(string query)
        {
            if (string.IsNullOrWhiteSpace(query)) return _ => true;
            var buffer = new StringBuilder(query.Length);
            AppendName(buffer, query);
            string term = buffer.ToString();
            return deck => term.Length > 0 && deck.names.IndexOf(term, StringComparison.Ordinal) >= 0;
        }

        // Treat file separators and title punctuation as spaces: e.g. "green omnath", "Omnath Locus".
        static void AppendName(StringBuilder buffer, string name)
        {
            int start = buffer.Length;
            bool space = false;
            foreach (char c in name ?? "")
            {
                if (char.IsWhiteSpace(c) || c == '-' || c == '_' || c == ',' || c == '/')
                {
                    space = buffer.Length > start;
                    continue;
                }
                if (space) buffer.Append(' ');
                space = false;
                buffer.Append(c == '\u2019' ? '\'' : char.ToUpperInvariant(c));
            }
        }
    }
}
