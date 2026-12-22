using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.TextCore;
using UnityEngine.UI;

namespace MTGFabric.UI
{
    // A type grid inside the existing Commander seat geometry; nothing here can receive input.
    public static class CommanderSeatType
    {
        internal const string Gap = "<space=11px>";
        internal const int CountSize = 20;

        static void SetType(TextMeshProUGUI text)
        {
            text.characterSpacing = 0;
            text.textWrappingMode = TextWrappingModes.NoWrap;
            text.fontFeatures = new List<OTL_FeatureTag> { OTL_FeatureTag.kern, OTL_FeatureTag.mark, OTL_FeatureTag.mkmk };
        }

        /// <summary>Encode a display-only, one-line string for TMP's backslash escape parser.</summary>
        public static string EncodeName(string value) =>
            value.Replace(@"\", @"\\") // TMP also decodes \u / \U when parseCtrlCharacters is off.
                 .Replace('\0', ' ').Replace('\r', ' ').Replace('\n', ' ').Replace('\t', ' ')
                 .Replace('\v', ' ').Replace('\f', ' ').Replace('\u0085', ' ')
                 .Replace('\u2028', ' ').Replace('\u2029', ' ');

        internal static TextMeshProUGUI Badge(TextMeshProUGUI details, string playerName)
        {
            const float inset = 8;
            // Keep the original, clickable details rect. Its single line's baseline is centered at
            // y=31 in the seat; lower the ink to y=48 without moving the hitbox (y=4..58).
            SetType(details);
            details.alignment = TextAlignmentOptions.BaselineLeft;
            details.margin = new Vector4(inset, 0, inset, 0);
            details.text = "<voffset=-17px>" + details.text + "</voffset>";

            // Independently ellipsize *only* the literal name. The full name stays in the tooltip
            // and no hand count, tax, counter or commander damage number can be ellipsized with it.
            var name = Ui.Text(details.rectTransform, "", 24, details.color, TextAlignmentOptions.BaselineLeft, "Seat name");
            name.richText = false;
            name.parseCtrlCharacters = true; // Consume our doubled slashes, not the original player's escapes.
            name.text = EncodeName(playerName);
            name.fontStyle = FontStyles.Bold; // Ui.Text's Alegreya face supplies its real bold font.
            SetType(name);
            name.enableAutoSizing = true; // a long name gets smaller before it is cut off
            name.fontSizeMin = 15;
            name.fontSizeMax = 24;
            name.overflowMode = TextOverflowModes.Ellipsis;
            name.margin = new Vector4(inset, 0, inset, 0);
            name.rectTransform.anchorMin = new Vector2(0, 1);
            name.rectTransform.anchorMax = Vector2.one;
            name.rectTransform.offsetMin = new Vector2(0, -40);
            name.rectTransform.offsetMax = Vector2.zero;
            return name;
        }

        internal static void Life(TextMeshProUGUI value)
        {
            SetType(value);
            value.fontStyle = FontStyles.Normal;
            value.alignment = TextAlignmentOptions.Midline;
        }

        internal static void Zone(Button chip)
        {
            var t = chip.GetComponentInChildren<TextMeshProUGUI>();
            SetType(t);
            t.alignment = TextAlignmentOptions.Midline;
        }
    }
}
