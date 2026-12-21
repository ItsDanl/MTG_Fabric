using System;

namespace MTGFabric.Cards
{
    /// <summary>Audited written titles whose spelling differs from this Forge snapshot.
    /// Never strip accents or punctuation from other card names. Mirror in bridge DeckText.</summary>
    internal static class KnownCardSpelling
    {
        const string ForgeName = "Ratonhnhak\u00e9:ton";
        internal static bool TryGet(string written, out string rulesName)
        {
            // Forge 24b9d96, ratonhnhake_ton.txt, ACR 62, 150, 244. Printed: modifier letter colon.
            // Accept the NFC/NFD spellings and the unaccented keyboard spelling of this title only.
            rulesName = ForgeName;
            return string.Equals(written, ForgeName, StringComparison.OrdinalIgnoreCase)
                || string.Equals(written, "Ratonhnhak\u00e9\ua789ton", StringComparison.OrdinalIgnoreCase)
                || string.Equals(written, "Ratonhnhake\u0301:ton", StringComparison.OrdinalIgnoreCase)
                || string.Equals(written, "Ratonhnhake\u0301\ua789ton", StringComparison.OrdinalIgnoreCase)
                || string.Equals(written, "Ratonhnhake:ton", StringComparison.OrdinalIgnoreCase)
                || string.Equals(written, "Ratonhnhake\ua789ton", StringComparison.OrdinalIgnoreCase);
        }
    }
}