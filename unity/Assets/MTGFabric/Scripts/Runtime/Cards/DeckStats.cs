using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace MTGFabric.Cards
{
    /// <summary>
    /// A deck's numbers, EDHPlay-style: count, average mana value, lands / spells, the mana curve, colour pips, card
    /// types, what the cards do (ramp, draw, removal... read from their rules text) and the top keywords. Pure logic
    /// over <see cref="CardInfo"/> (cards whose facts aren't known yet are counted but not classified).
    /// </summary>
    public sealed class DeckStats
    {
        public int cards, lands, spells, unknown;
        public float averageMv;
        /// <summary>Spells (not lands) per mana value: 0, 1, ... 6, and 7+ in the last slot.</summary>
        public int[] curve = new int[8];
        /// <summary>Mana symbols in costs, by colour: W U B R G (and C for colourless symbols).</summary>
        public Dictionary<char, int> pips = new Dictionary<char, int>();
        /// <summary>Lands that can make each colour (W U B R G), so you can compare them with the pips.</summary>
        public Dictionary<char, int> sources = new Dictionary<char, int>();
        public List<(string name, int count)> types = new List<(string, int)>();
        public List<(string name, int count)> functions = new List<(string, int)>();
        public List<(string name, int count)> keywords = new List<(string, int)>();

        /// <summary>The section a card goes in, in the order sections are shown.</summary>
        public static readonly string[] Groups = { "Creature", "Planeswalker", "Battle", "Instant", "Sorcery", "Artifact", "Enchantment", "Land", "Other" };

        public static string Group(CardInfo c)
        {
            string t = c?.type_line ?? "";
            if (t.Length == 0) return "Other";
            string front = t.Split(new[] { " // " }, StringSplitOptions.None)[0];
            if (front.Contains("Creature")) return "Creature";
            if (front.Contains("Land")) return "Land";
            foreach (string g in Groups) if (front.Contains(g)) return g;
            return "Other";
        }

        static readonly (string name, Regex rx)[] Functions =
        {
            ("Ramp", new Regex(@"add \{|search your library for (a|up to \w+) basic land|put (a|up to \w+) land cards? .*onto the battlefield", RegexOptions.IgnoreCase)),
            ("Card draw", new Regex(@"\bdraws? (a|an|one|two|three|four|x|\d+|that many)( additional)? cards?", RegexOptions.IgnoreCase)),
            ("Removal", new Regex(@"(destroy|exile) target (creature|permanent|artifact|enchantment|planeswalker|nonland)|deals? \d+ damage to (any target|target creature)|target creature gets -\d+/-\d+|fights? (up to one )?target", RegexOptions.IgnoreCase)),
            ("Board wipe", new Regex(@"(destroy|exile) all (creatures|nonland|permanents|artifacts|enchantments)|deals? \d+ damage to each creature|all creatures get -\d+/-\d+", RegexOptions.IgnoreCase)),
            ("Counterspell", new Regex(@"counter target", RegexOptions.IgnoreCase)),
            ("Tutor", new Regex(@"search your library for an? (?!basic land|land)", RegexOptions.IgnoreCase)),
            ("Protection", new Regex(@"(gains?|have|has) (hexproof|indestructible|shroud|protection)", RegexOptions.IgnoreCase)),
            ("Recursion", new Regex(@"return .* from your graveyard", RegexOptions.IgnoreCase)),
            ("Lifegain", new Regex(@"\bgain \d+ life|\bgains? x life|\blifelink", RegexOptions.IgnoreCase)),
            ("Tokens", new Regex(@"create .*token", RegexOptions.IgnoreCase)),
            ("Anthems", new Regex(@"(other )?creatures you control get \+", RegexOptions.IgnoreCase)),
        };

        static readonly string[] Keywords =
        {
            "Flying", "Trample", "Haste", "Vigilance", "Deathtouch", "Lifelink", "Reach", "First strike", "Double strike",
            "Menace", "Hexproof", "Indestructible", "Flash", "Ward", "Defender", "Prowess",
        };

        /// <summary>What a card does, from its rules text (several functions at once is normal).</summary>
        public static List<string> FunctionsOf(CardInfo c)
        {
            var list = new List<string>();
            string text = c?.oracle_text;
            if (string.IsNullOrEmpty(text)) return list;
            bool land = Group(c) == "Land";
            foreach (var (name, rx) in Functions)
            {
                if (land && name == "Ramp") continue; // every land makes mana: not ramp
                if (rx.IsMatch(text)) list.Add(name);
            }
            return list;
        }

        static readonly (char colour, string landType)[] BasicTypes = { ('W', "Plains"), ('U', "Island"), ('B', "Swamp"), ('R', "Mountain"), ('G', "Forest") };

        /// <summary>
        /// The colours a land can make, from its rules text: "Add {G}" (not "{W}, {T}: ..." costs), "any color", or a basic land type it has
        /// or fetches ("Forest", "search ... for a Plains or Island card"). A good estimate, not a rules engine.
        /// </summary>
        public static string ColoursProduced(CardInfo c)
        {
            string text = c?.oracle_text ?? "", type = c?.type_line ?? "";
            if (Regex.IsMatch(text, @"any (one )?colou?r|mana of any type", RegexOptions.IgnoreCase)) return "WUBRG";
            var found = new StringBuilder();
            foreach (var (colour, landType) in BasicTypes)
                if (Regex.IsMatch(text, @"\badd [^.]*\{" + colour + @"\}", RegexOptions.IgnoreCase) || type.Contains(landType) || text.Contains(landType))
                    found.Append(colour);
            return found.ToString();
        }

        public static DeckStats Of(IEnumerable<string> deck, Func<string, CardInfo> info)
        {
            var s = new DeckStats();
            var typeCounts = new Dictionary<string, int>();
            var functionCounts = new Dictionary<string, int>();
            var keywordCounts = new Dictionary<string, int>();
            float mvSum = 0;
            foreach (string name in deck)
            {
                s.cards++;
                var c = info(name);
                if (c == null || string.IsNullOrEmpty(c.type_line)) { s.unknown++; continue; }
                string group = Group(c);
                typeCounts[group] = typeCounts.TryGetValue(group, out int tc) ? tc + 1 : 1;
                if (group == "Land")
                {
                    s.lands++;
                    foreach (char ch in ColoursProduced(c)) s.sources[ch] = s.sources.TryGetValue(ch, out int sc) ? sc + 1 : 1;
                }
                else
                {
                    s.spells++;
                    mvSum += c.cmc;
                    s.curve[Math.Min(7, (int)Math.Round(c.cmc))]++;
                }
                foreach (Match m in Regex.Matches(c.mana_cost ?? "", @"\{([^}]+)\}"))
                    foreach (char ch in m.Groups[1].Value)
                        if ("WUBRGC".IndexOf(ch) >= 0) s.pips[ch] = s.pips.TryGetValue(ch, out int p) ? p + 1 : 1;
                foreach (string f in FunctionsOf(c)) functionCounts[f] = functionCounts.TryGetValue(f, out int fc) ? fc + 1 : 1;
                string text = c.oracle_text ?? "";
                foreach (string k in Keywords)
                    if (Regex.IsMatch(text, @"(^|\n|, )" + k + @"\b", RegexOptions.IgnoreCase))
                        keywordCounts[k] = keywordCounts.TryGetValue(k, out int kc) ? kc + 1 : 1;
            }
            s.averageMv = s.spells == 0 ? 0 : mvSum / s.spells;
            s.types = Groups.Where(typeCounts.ContainsKey).Select(g => (g, typeCounts[g])).ToList();
            s.functions = Functions.Select(f => f.name).Where(functionCounts.ContainsKey).Select(f => (f, functionCounts[f])).ToList();
            s.keywords = keywordCounts.OrderByDescending(k => k.Value).ThenBy(k => k.Key).Take(8).Select(k => (k.Key, k.Value)).ToList();
            return s;
        }
    }

    /// <summary>Local estimate only. Intent (Exhibition/cEDH) needs the pilot's input.</summary>
    public static class CommanderBracket
    {
        // Use the same data files as Forge's CommanderBracketCalculator. Read once
        // per process so opening the library never launches a JVM per deck.
        static readonly StringComparer Names = StringComparer.OrdinalIgnoreCase;
        static string Front(string name) => name.Split('/')[0].Trim().Replace('\u2019', '\'');
        static readonly Dictionary<string, List<(string other, bool early)>> Combos =
            new Dictionary<string, List<(string, bool)>>(Names);
        static readonly HashSet<string> Changers = new HashSet<string>(Names);
        static readonly HashSet<string> Denial = new HashSet<string>(Names);
        static readonly HashSet<string> Turns = new HashSet<string>(Names);
        static readonly HashSet<string> Chained = new HashSet<string>(Names);
        static readonly bool Available;

        static CommanderBracket()
        {
            string root = Engine.ForgeServerSettings.FindRoot(UnityEngine.Application.dataPath);
            if (root == null) return;
            string folder = System.IO.Path.Combine(Engine.ForgeServerSettings.FindForgeGui(root), "res", "lists");
            IEnumerable<string> Read(string file) => System.IO.File.ReadLines(System.IO.Path.Combine(folder, file + ".txt"))
                .Where(line => !string.IsNullOrWhiteSpace(line) && !line.StartsWith("#"));
            try
            {
                Changers.UnionWith(Read("gamechangers").Select(Front));
                Denial.UnionWith(Read("mass-land-denial").Select(Front));
                Turns.UnionWith(Read("extra-turns").Select(Front));
                Chained.UnionWith(Read("chained-extra-turns").Select(Front));
                foreach (var line in Read("commander-bracket-combos"))
                {
                    var fields = line.Split('|');
                    if (fields.Length != 3) continue;
                    var first = Front(fields[1]);
                    if (!Combos.TryGetValue(first, out var pairs))
                        Combos[first] = pairs = new List<(string, bool)>();
                    pairs.Add((Front(fields[2]), fields[0].Trim() == "early_game"));
                }
                Available = Changers.Count > 0;
            }
            catch (Exception e) when (e is System.IO.IOException || e is UnauthorizedAccessException)
            {
                UnityEngine.Debug.LogWarning("Commander estimates unavailable. " + e.Message);
            }
        }

        public static string Label(int level) => level > 0 ? $"Est. bracket {level}" : "Unrated";

        public static (int level, string reason) Estimate(DeckModel deck)
        {
            if (!Available) return (0, "Forge bracket data unavailable");
            var cards = new HashSet<string>(deck.Main.Concat(deck.Commanders).Where(e => e.Count > 0)
                .Select(e => Front(e.Name)), Names);
            int count = cards.Count(Changers.Contains);
            int turns = cards.Count(Turns.Contains);
            bool denial = cards.Overlaps(Denial), chain = cards.Overlaps(Chained);
            bool early = false, late = false;
            foreach (string name in cards)
                if (Combos.TryGetValue(name, out var pairs))
                    foreach (var pair in pairs)
                        if (cards.Contains(pair.other))
                        {
                            if (pair.early) early = true;
                            else late = true;
                        }
            int level = count > 3 || denial || early || chain || turns >= 4 ? 4
                : count > 0 || late || turns >= 3 ? 3 : 2;
            string reason = count + (count == 1 ? " Game Changer" : " Game Changers")
                + (denial ? " / land denial" : "") + (chain ? " / repeatable turns" : turns > 0 ? $" / {turns} extra turn cards" : "")
                + (early ? " / early combo" : late ? " / late combo" : "");
            return (level, reason);
        }
    }
}
