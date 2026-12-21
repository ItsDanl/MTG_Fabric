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

        // Available during cold start, before the full card index has finished building.
        static readonly Lazy<Dictionary<string, List<Entry>>> Aliases = new Lazy<Dictionary<string, List<Entry>>>(() =>
        {
            var result = new Dictionary<string, List<Entry>>(StringComparer.OrdinalIgnoreCase);
            var root = Engine.ForgeServerSettings.FindRoot(UnityEngine.Application.dataPath);
            if (root == null) return result;
            var path = Path.Combine(root, "content", "card-aliases.tsv");
            if (!File.Exists(path)) return result;
            foreach (var line in File.ReadLines(path))
            {
                var f = line.Split('\t');
                if (f.Length != 4) continue;
                foreach (string key in new[] { f[0], CardData.Front(f[0]) }.Distinct())
                {
                    if (!result.TryGetValue(key, out var variants)) result[key] = variants = new List<Entry>();
                    variants.Add(new Entry { Name = f[1], Set = f[2], Number = f[3] });
                }
            }
            return result;
        });

        static void ResolveTitle(Entry e)
        {
            if (KnownCardSpelling.TryGet(e.Name, out var spelling))
            {
                // An exact catalog title still wins; the verified spelling works even before the index loads.
                e.Name = CardIndexFile.Current?.Find(e.Name)?.Name ?? spelling;
                return; // a name variant, not a printing alias: never assign or change set/number
            }
            if (!Aliases.Value.TryGetValue(e.Name, out var variants)) return;
            var match = variants.FirstOrDefault(v => (e.Set == null || e.Set.Equals(v.Set, StringComparison.OrdinalIgnoreCase))
                && (e.Number == null || e.Number.Equals(v.Number, StringComparison.OrdinalIgnoreCase)));
            if (match == null && variants.All(v => v.Name == variants[0].Name)) match = variants[0];
            if (match == null) return;
            e.Name = match.Name;
            if (e.Set == null) e.Set = match.Set;
            if (e.Number == null && e.Set.Equals(match.Set, StringComparison.OrdinalIgnoreCase)) e.Number = match.Number;
        }

        enum ImportSection { Deck, Commander, Sideboard }

        static string CleanImportLine(string raw) => Finish.Replace(raw.Trim(), "");

        static ImportSection? ReadImportSection(string line)
        {
            string header = line.TrimEnd(':').Trim();
            if (header.Equals("Commander", StringComparison.OrdinalIgnoreCase)) return ImportSection.Commander;
            if (header.Equals("Deck", StringComparison.OrdinalIgnoreCase)) return ImportSection.Deck;
            if (header.Equals("Sideboard", StringComparison.OrdinalIgnoreCase)) return ImportSection.Sideboard;
            return null;
        }

        // Parsing an isolated fragment starts in Deck. Preserve that default when concatenating drafts.
        internal static bool NeedsDeckHeaderBeforeAppend(string draft, string fragment)
        {
            var section = ImportSection.Deck;
            foreach (string raw in draft.Split('\n'))
                section = ReadImportSection(CleanImportLine(raw)) ?? section;
            if (section == ImportSection.Deck) return false;

            foreach (string raw in fragment.Split('\n'))
            {
                string line = CleanImportLine(raw);
                if (ReadImportSection(line).HasValue) return false;
                if (Line.IsMatch(line)) return true;
            }
            return false;
        }

        // Clipboard feedback checks the same card-line grammar without resolving cards or touching disk.
        internal enum ImportLines { NoCards, Valid, QuantityTooLarge }

        internal static ImportLines CheckImportLines(string text)
        {
            long count = 0;
            foreach (string raw in text.Split('\n'))
            {
                var m = Line.Match(CleanImportLine(raw));
                if (!m.Success) continue;
                if (!int.TryParse(m.Groups[1].Value, out int quantity)) return ImportLines.QuantityTooLarge;
                count += quantity;
                if (count > int.MaxValue) return ImportLines.QuantityTooLarge;
            }
            return count > 0 ? ImportLines.Valid : ImportLines.NoCards;
        }

        public static DeckModel Parse(string name, string text)
        {
            var deck = new DeckModel { Name = name };
            var section = deck.Main;
            foreach (string raw in (text ?? "").Split('\n'))
            {
                string line = CleanImportLine(raw);
                if (line.Length == 0 || line.StartsWith("//")) continue;
                var header = ReadImportSection(line);
                if (header.HasValue)
                {
                    section = header.Value switch
                    {
                        ImportSection.Commander => deck.Commanders,
                        ImportSection.Sideboard => deck.Sideboard,
                        _ => deck.Main
                    };
                    continue;
                }
                var m = Line.Match(line);
                if (!m.Success) continue;
                var entry = new Entry
                {
                    Count = int.Parse(m.Groups[1].Value), Name = Slash.Replace(m.Groups[2].Value.Trim(), " // "),
                    Set = m.Groups[3].Success ? m.Groups[3].Value : null, Number = m.Groups[4].Success ? m.Groups[4].Value : null,
                };
                ResolveTitle(entry);
                section.Add(entry);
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

        /// <summary>Whole-deck Commander imports treat the first main entry as commander when no commanders
        /// were specified. Do not use for loading, non-Commander formats, or adding to an existing deck.</summary>
        public bool ApplyCommanderImportFallback()
        {
            if (Commanders.Count != 0 || Main.Count == 0) return false;
            MakeCommander(Main[0]);
            return true;
        }

        public void MakeCommander(Entry e)
        {
            Main.Remove(e);
            Commanders.Add(new Entry { Count = 1, Name = e.Name, Set = e.Set, Number = e.Number });
            if (e.Count > 1) Main.Add(new Entry { Count = e.Count - 1, Name = e.Name, Set = e.Set, Number = e.Number });
        }
    }
}
