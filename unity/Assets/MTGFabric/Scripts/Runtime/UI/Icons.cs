using System.Collections.Generic;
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

        static TMP_FontAsset mana, game;

        public static TMP_FontAsset ManaFont => mana != null ? mana : mana = Load("Fonts/Mana");
        public static TMP_FontAsset GameFont => game != null ? game : game = Load("Fonts/RpgAwesome");

        static TMP_FontAsset Load(string path)
        {
            var font = Resources.Load<Font>(path);
            if (font == null) { Debug.LogError("[MTG Fabric] Icon font missing: " + path); return null; }
            var asset = TMP_FontAsset.CreateFontAsset(font);
            asset.name = font.name;
            // Register by name so rich text <font="..."> can find it.
            if (!TMP_Settings.fallbackFontAssets.Contains(asset)) TMP_Settings.fallbackFontAssets.Add(asset);
            return asset;
        }

        /// <summary>
        /// An icon for inline rich text. Both icon fonts are registered as TextMeshPro fallbacks, so their
        /// private-use glyphs render inside any text without a font tag.
        /// </summary>
        public static string Game(string glyph, string color = null) { _ = GameFont; return Colored(glyph, color); }

        public static string Mana(string glyph, string color = null) { _ = ManaFont; return Colored(glyph, color); }

        static string Colored(string glyph, string color) => color == null ? glyph : "<color=" + color + ">" + glyph + "</color>";

        static readonly Regex Symbol = new Regex(@"\{([^}]+)\}");

        /// <summary>"{2}{G}{G}" → mana symbols (coloured); unknown symbols (hybrid, phyrexian) stay as text.</summary>
        public static string ManaCost(string cost)
        {
            if (string.IsNullOrEmpty(cost) || cost == "no cost") return "";
            var sb = new StringBuilder();
            foreach (Match m in Symbol.Matches(cost))
            {
                string s = m.Groups[1].Value;
                string glyph = ManaGlyph(s);
                sb.Append(glyph == null ? "{" + s + "}" : Mana(glyph, ManaColor(s)));
            }
            return sb.Length > 0 ? sb.ToString() : cost;
        }

        /// <summary>Rules text with its symbols drawn: "{T}: Add {G}." keeps the words, the symbols become glyphs.</summary>
        public static string Symbols(string text)
        {
            if (string.IsNullOrEmpty(text)) return text ?? "";
            return Symbol.Replace(text, m =>
            {
                string glyph = ManaGlyph(m.Groups[1].Value);
                return glyph == null ? m.Value : Mana(glyph, ManaColor(m.Groups[1].Value));
            });
        }

        static string ManaGlyph(string symbol)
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
