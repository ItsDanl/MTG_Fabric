using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace MTGFabric.Cards
{
    /// <summary>
    /// A deck in Moxfield "Export for MTG Arena" text form (the format DeckText.java reads):
    /// "Commander" / "Deck" / "Sideboard" headers, lines like "1 Sol Ring (C21) 263", "//" comments.
    /// Also reads Moxfield's other exports: finish marks ("*F*"), headers with a colon ("SIDEBOARD:"), and two-faced
    /// names with one slash ("Fire / Ice", stored as "Fire // Ice" like Scryfall).
    /// </summary>
    public sealed class DeckModel
    {
        public sealed class Entry
        {
            public int Count;
            public string Name;
            public string Set;      // optional printing
            public string Number;
            /// <summary>The printing for card images (exact art when the collector number is known).</summary>
            public string Printing => CardImages.Printing(Set, Number);
        }

        public string Name = "";
        public readonly List<Entry> Commanders = new List<Entry>();
        public readonly List<Entry> Main = new List<Entry>();
        public readonly List<Entry> Sideboard = new List<Entry>();

        static readonly Regex Line = new Regex(@"^(\d+)x?\s+(.+?)(?:\s+\(([A-Za-z0-9]+)\)(?:\s+(\S+))?)?\s*$");
        static readonly Regex Finish = new Regex(@"(\s+\*[A-Za-z]+\*)+$");
        static readonly Regex Slash = new Regex(@"\s+/{1,2}\s+");

        public int MainCount => Main.Sum(e => e.Count);
        public int Total => MainCount + Commanders.Sum(e => e.Count);

        public static DeckModel Parse(string name, string text)
        {
            var deck = new DeckModel { Name = name };
            var section = deck.Main;
            foreach (string raw in (text ?? "").Split('\n'))
            {
                string line = Finish.Replace(raw.Trim(), "");
                if (line.Length == 0 || line.StartsWith("//")) continue;
                string header = line.TrimEnd(':').Trim();
                if (header.Equals("Commander", StringComparison.OrdinalIgnoreCase)) { section = deck.Commanders; continue; }
                if (header.Equals("Deck", StringComparison.OrdinalIgnoreCase)) { section = deck.Main; continue; }
                if (header.Equals("Sideboard", StringComparison.OrdinalIgnoreCase)) { section = deck.Sideboard; continue; }
                var m = Line.Match(line);
                if (!m.Success) continue;
                section.Add(new Entry
                {
                    Count = int.Parse(m.Groups[1].Value), Name = Slash.Replace(m.Groups[2].Value.Trim(), " // "),
                    Set = m.Groups[3].Success ? m.Groups[3].Value : null, Number = m.Groups[4].Success ? m.Groups[4].Value : null,
                });
            }
            return deck;
        }

        public static DeckModel Load(string file) => Parse(Path.GetFileNameWithoutExtension(file), File.ReadAllText(file));

        public string ToText() => ToText(true);

        /// <param name="printings">With each card's printing ("(SET) 123"), or names only (any printing).</param>
        public string ToText(bool printings)
        {
            var sb = new StringBuilder();
            void Section(string header, List<Entry> entries)
            {
                if (entries.Count == 0) return;
                if (sb.Length > 0) sb.Append('\n');
                sb.Append(header).Append('\n');
                foreach (var e in entries)
                {
                    sb.Append(e.Count).Append(' ').Append(e.Name);
                    if (printings && e.Set != null) sb.Append(" (").Append(e.Set).Append(')');
                    if (printings && e.Set != null && e.Number != null) sb.Append(' ').Append(e.Number);
                    sb.Append('\n');
                }
            }
            Section("Commander", Commanders);
            Section("Deck", Main);
            Section("Sideboard", Sideboard);
            return sb.ToString();
        }

        /// <summary>Replaces every card with <paramref name="other"/>'s (the name stays).</summary>
        public void ReplaceCards(DeckModel other)
        {
            Commanders.Clear(); Main.Clear(); Sideboard.Clear();
            AddCards(other);
        }

        /// <summary>Adds <paramref name="other"/>'s cards: a card already in the same section gets the extra copies.</summary>
        public void AddCards(DeckModel other)
        {
            void Merge(List<Entry> into, List<Entry> from)
            {
                foreach (var e in from)
                {
                    var have = into.FirstOrDefault(x => x.Name.Equals(e.Name, StringComparison.OrdinalIgnoreCase));
                    if (have != null) { if (into != Commanders) have.Count += e.Count; }
                    else into.Add(new Entry { Count = e.Count, Name = e.Name, Set = e.Set, Number = e.Number });
                }
            }
            Merge(Commanders, other.Commanders);
            Merge(Main, other.Main);
            Merge(Sideboard, other.Sideboard);
        }

        /// <summary>Adds one copy to the main deck (or a new entry).</summary>
        public void Add(string name, string set = null, string number = null)
        {
            var e = Main.FirstOrDefault(x => x.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
            if (e != null) e.Count++;
            else Main.Add(new Entry { Count = 1, Name = name, Set = set, Number = number });
        }

        public void Remove(Entry e, List<Entry> from)
        {
            if (--e.Count <= 0) from.Remove(e);
        }

        public void MakeCommander(Entry e)
        {
            Main.Remove(e);
            Commanders.Add(new Entry { Count = 1, Name = e.Name, Set = e.Set, Number = e.Number });
            if (e.Count > 1) Main.Add(new Entry { Count = e.Count - 1, Name = e.Name, Set = e.Set, Number = e.Number });
        }
    }
}
