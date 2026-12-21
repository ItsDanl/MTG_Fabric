using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using TMPro;
using UnityEngine;

namespace MTGFabric.UI
{
    /// <summary>
    /// Icon glyphs from two icon fonts (see Resources/Fonts/LICENSES.md):
    /// Mana (MTG symbols) and RPG Awesome (game icons). Used inline in TextMeshPro text via &lt;font&gt; tags,
    /// so an icon and its number sit in one text element, e.g. Icons.Game(Icons.Heart) + " 40".
    /// </summary>
    public static class Icons
    {
        // RPG Awesome
        public const string Sword = "\ue946", Shield = "\uea96", Skull = "\ueaa1", Book = "\ue93a", Tombstone = "\ueacf",
            Hourglass = "\uea09", Cog = "\ue970", Heart = "\ue9fa", Cards = "\ueaa9", Exile = "\uea6d", Crown = "\ue97f",
            Target = "\ueac5", Poison = "\uea71", CrossedSwords = "\ue97d", Player = "\uea6f";

        // Keywords
        public static readonly Dictionary<string, string> KeywordIcons = new Dictionary<string, string>
        {
            ["Flying"] = "\ue9bc", ["Reach"] = "\ue911", ["Deathtouch"] = "\ueaa1",
            ["Lifelink"] = "\ue9fa", ["Hexproof"] = "\ue9b4", ["Shroud"] = "\ue9b4",
            ["Indestructible"] = "\ue909", ["Menace"] = "\uea05", ["Haste"] = "\uea2d",
            ["Trample"] = "\ue93c", ["Vigilance"] = "\ue9b5", ["First Strike"] = "\ue946",
            ["Double Strike"] = "\ue97d", ["Defender"] = "\uead2", ["Infect"] = "\ue92d",
            ["Ward"] = "\ue935", ["Annihilator"] = "\ue9b3",
        };

        public const string Sun = "\ueabd", MoonSun = "\uea45", Scroll = "\uea8f";

        // Mana
        public const string Tap = "\ue61a";
        /// <summary>
        /// MTGO counter symbols (Mana font, ms-counter-*), keyed by Forge's counter names ("+1/+1", "Loyalty", "Charge"...).
        /// Counters Forge has no symbol for here keep Forge's short label.
        /// </summary>
        static readonly Dictionary<string, string> CounterGlyphs = new Dictionary<string, string>(System.StringComparer.OrdinalIgnoreCase)
        {
            ["+1/+1"] = "\ue93d", ["-1/-1"] = "\ue939", ["Loyalty"] = "\ue937", ["Charge"] = "\ue92d", ["Time"] = "\ue942",
            ["Lore"] = "\ue936", ["Shield"] = "\ue9c3", ["Stun"] = "\ue9c2", ["Rad"] = "\uea50", ["Void"] = "\ue9ec",
            ["Doom"] = "\ue92f", ["Flood"] = "\ue932", ["Fungus"] = "\ue933", ["Ki"] = "\ue935", ["Muster"] = "\ue93a",
            ["Paw"] = "\ue93b", ["Pin"] = "\ue93c", ["Slime"] = "\ue941", ["Verse"] = "\ue945", ["Vortex"] = "\ue946",
            ["Brick"] = "\ue92c", ["Arrow"] = "\ue92b", ["Echo"] = "\ue930", ["Flame"] = "\ue931", ["Gold"] = "\ue934",
            ["Mining"] = "\ue938", ["Scream"] = "\ue93e", ["Skeleton"] = "\ue93f", ["Skull"] = "\ue940", ["Devotion"] = "\ue92e",
            ["Damage"] = "\ue9dd", ["Deathtouch"] = "\uea51", ["Finality"] = "\uea54", ["Goad"] = "\ue9c9",
        };

        /// <summary>The counter's symbol (Mana font glyph), or null if it has none.</summary>
        public static string CounterGlyph(string forgeName) =>
            forgeName != null && CounterGlyphs.TryGetValue(forgeName, out var g) ? g : null;
        /// <summary>Card type symbols (Mana font, ms-artifact … ms-battle).</summary>
        public static readonly Dictionary<string, string> TypeGlyphs = new Dictionary<string, string>
        {
            ["Artifact"] = "\ue61e", ["Creature"] = "\ue61f", ["Enchantment"] = "\ue620", ["Instant"] = "\ue621",
            ["Land"] = "\ue622", ["Planeswalker"] = "\ue623", ["Sorcery"] = "\ue624", ["Battle"] = "\ue9d1",
        };

        static TMP_FontAsset mana, game;

        public static TMP_FontAsset ManaFont => mana != null ? mana : mana = Load("Fonts/Mana", true);
        public static TMP_FontAsset GameFont => game != null ? game : game = Load("Fonts/RpgAwesome", false);

        /// <summary>
        /// Both icon fonts use private-use codes, and some codes exist in both (E9xx): as fallbacks, whichever was
        /// loaded first won, so "crossed swords" could come out as a mana symbol. The mana font stays a fallback
        /// (mana costs are written without tags everywhere); game icons are always tagged with their font, which
        /// TextMeshPro asks for by name here.
        /// </summary>
        static Icons()
        {
            TMP_Text.OnFontAssetRequest += (hash, name) =>
                name == "RpgAwesome" ? GameFont : name == "Mana" ? ManaFont : null;
        }

        static TMP_FontAsset Load(string path, bool fallback)
        {
            var font = Resources.Load<Font>(path);
            if (font == null) { Debug.LogError("[MTG Fabric] Icon font missing: " + path); return null; }
            var asset = TMP_FontAsset.CreateFontAsset(font);
            if (asset == null) return null;
            asset.name = font.name;
            // TMP initializes dynamic assets before this name is set. Re-key the new
            // asset before it enters either the rich-text registry or fallback list;
            // otherwise Mana and RpgAwesome share the unnamed atlas-material key.
            asset.hashCode = TMP_TextUtilities.GetHashCode(asset.name);
            asset.materialHashCode = TMP_TextUtilities.GetSimpleHashCode(asset.name + " Atlas Material");
            if (fallback && !TMP_Settings.fallbackFontAssets.Contains(asset)) TMP_Settings.fallbackFontAssets.Add(asset);
            return asset;
        }

        /// <summary>A game icon (RPG Awesome) for inline rich text, tagged with its font (see the static constructor).</summary>
        public static string Game(string glyph, string color = null)
        {
            _ = GameFont;
            return "<font=\"RpgAwesome\">" + Colored(glyph, color) + "</font>";
        }

        public static string Mana(string glyph, string color = null) { _ = ManaFont; return Colored(glyph, color); }

        static string Colored(string glyph, string color) => color == null ? glyph : "<color=" + color + ">" + glyph + "</color>";

        static readonly Regex Symbol = new Regex(@"\{([^}]+)\}");

        /// <summary>"{2}{G}{G}" → mana symbols (coloured), also Phyrexian ({G/P}) and hybrid ({W/U}, {2/B}); unknown symbols stay as text.</summary>
        public static string ManaCost(string cost)
        {
            if (string.IsNullOrEmpty(cost) || cost == "no cost") return "";
            var sb = new StringBuilder();
            foreach (Match m in Symbol.Matches(JoinDigits(cost))) sb.Append(Render(m.Groups[1].Value) ?? m.Value);
            return sb.Length > 0 ? sb.ToString() : cost;
        }

        /// <summary>
        /// One symbol (without braces) as rich text, or null if the font has no glyph for it.
        /// Phyrexian: the Phyrexian glyph in the mana's colour (as the Mana font's own CSS draws it).
        /// Hybrid: both halves side by side, a little smaller (the CSS draws them on a split circle).
        /// </summary>
        public static string Render(string symbol)
        {
            if (string.IsNullOrEmpty(symbol)) return null;
            string s = symbol.ToUpperInvariant();
            string glyph = ManaGlyph(s);
            if (glyph != null) return Mana(glyph, ManaColor(s));
            if (int.TryParse(s, out int big) && big > 20) return "<b>" + big + "</b>"; // no glyph that large
            var parts = s.Split('/');
            if (parts.Length < 2) return null;
            bool phyrexian = parts[parts.Length - 1] == "P";
            var colours = phyrexian ? parts.Take(parts.Length - 1).ToArray() : parts;
            if (phyrexian)
            {
                // {W/P}: the Phyrexian glyph in white. {G/W/P} (hybrid Phyrexian, e.g. Ajani, Sleeper Agent): ONE glyph
                // shaded diagonally from green to white, like the split circle on the printed card.
                if (colours.Length == 1) return Mana(Phyrexian, ManaColor(colours[0]));
                return "<gradient=\"" + SplitGradient(colours[0], colours[1]) + "\">" + Mana(Phyrexian) + "</gradient>";
            }
            // {W/U}, {2/B}, {C/W}: both halves.
            var halves = new StringBuilder("<size=75%>");
            foreach (var c in colours)
            {
                string g = ManaGlyph(c);
                if (g == null) return null;
                halves.Append(Mana(g, ManaColor(c)));
            }
            return halves.Append("</size>").ToString();
        }

        static readonly HashSet<string> gradients = new HashSet<string>();

        /// <summary>
        /// Registers (once) a TextMeshPro colour-gradient preset going from colour a (top left) to colour b (bottom
        /// right) and returns its name for a &lt;gradient="..."&gt; tag. TextMeshPro looks presets up by a hash of the
        /// name (MaterialReferenceManager), so no asset file is needed.
        /// </summary>
        static string SplitGradient(string a, string b)
        {
            string name = "MANA_SPLIT_" + a + "_" + b;
            if (gradients.Add(name))
            {
                Color ca = Theme.Hex(ManaColor(a)), cb = Theme.Hex(ManaColor(b)), mid = Color.Lerp(ca, cb, 0.5f);
                var g = ScriptableObject.CreateInstance<TMP_ColorGradient>();
                g.colorMode = ColorMode.FourCornersGradient;
                g.topLeft = ca;
                g.bottomRight = cb;
                g.topRight = g.bottomLeft = mid;
                MaterialReferenceManager.AddColorGradientPreset(TagHash(name), g);
            }
            return name;
        }

        /// <summary>The hash TextMeshPro computes for a tag value (TMP_Text: (h &lt;&lt; 5) + h ^ upper-case char).</summary>
        static int TagHash(string value)
        {
            int h = 0;
            foreach (char c in value) h = ((h << 5) + h) ^ char.ToUpperInvariant(c);
            return h;
        }

        /// <summary>The Phyrexian mana symbol (Mana font: .ms-h / .ms-p).</summary>
        public const string Phyrexian = "\ue618";

        /// <summary>Rules text with its symbols drawn: "{T}: Add {G}." keeps the words, the symbols become glyphs.</summary>
        public static string Symbols(string text)
        {
            if (string.IsNullOrEmpty(text)) return text ?? "";
            return Symbol.Replace(JoinDigits(text), m => Render(m.Groups[1].Value) ?? m.Value);
        }

        /// <summary>
        /// Forge writes generic costs above 20 one digit per symbol ("{3}{0}{0}" for 300: the Mana font stops at 20),
        /// which read as three mana circles. Real costs never hold two generic symbols in a row, so a run of digit
        /// symbols is one number again: "{300}", drawn as a plain bold number (see <see cref="Render"/>).
        /// </summary>
        public static string JoinDigits(string text) =>
            string.IsNullOrEmpty(text) ? text : Regex.Replace(text, @"(?:\{\d\}){2,}", m => "{" + m.Value.Replace("{", "").Replace("}", "") + "}");

        public static string ManaGlyph(string symbol)
        {
            switch (symbol)
            {
                case "W": return "\ue600";
                case "U": return "\ue601";
                case "B": return "\ue602";
                case "R": return "\ue603";
                case "G": return "\ue604";
                case "C": return "\ue904";
                case "X": return "\ue615";
                case "S": return "\ue619";
                case "H": return Phyrexian;           // generic Phyrexian {H}
                case "E": return "\ue907";             // energy
                case "Q": return "\ue61b";             // untap
                case "T": return Tap;
            }
            // Generic mana: ms-0..ms-15 are U+E605.., ms-16..ms-20 are U+E62A..
            if (int.TryParse(symbol, out int n) && n >= 0 && n <= 20) return ((char)(n <= 15 ? 0xE605 + n : 0xE62A + n - 16)).ToString();
            return null;
        }

        static string ManaColor(string symbol)
        {
            switch (symbol)
            {
                case "W": return "#F3EBC8";
                case "U": return "#5AA8E8";
                case "B": return "#B9A6C9";
                case "R": return "#F0704F";
                case "G": return "#5CC27A";
                default: return "#C9CED8";
            }
        }
    }
}
