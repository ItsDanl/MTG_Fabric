using System;
using System.IO;
using MTGFabric.Protocol;
using UnityEngine;

namespace MTGFabric.Game
{
    // Resolve a local preference at the selection boundary; never expose its key, source or path.
    internal static class PublicCosmeticSelection
    {
        internal static PublicSeatCosmetics Defaults() => Read(null, null);
        internal static PublicSeatCosmetics Read(string file, CommanderDeckBackdrop.FileRevision revision)
        {
            try
            {
                var mat = Preferences.CommanderBackdrop;
                var sleeve = Preferences.SleeveProfile.Selected;
                // Keep the same physical file locked from revision comparison through choice lookup.
                if (file != null && revision?.SleeveIdentity != null)
                {
                    using var guard = CommanderDeckSleeve.Local.HoldDestination(file, revision);
                    if (guard != null)
                    {
                        var choice = CommanderDeckBackdrop.Local.Read(file);
                        if (choice.HasValue) mat = choice == CommanderDeckBackdrop.Mat.Astral ? "astral" : "stone";
                        sleeve = CommanderDeckSleeve.Local.Read(file, revision) ?? sleeve;
                    }
                }
                return new PublicSeatCosmetics(mat, Preferences.HeroIconProfile.Selected, sleeve);
            }
            catch (Exception e) when (e is PlayerPrefsException || e is IOException || e is UnauthorizedAccessException ||
                e is System.Security.SecurityException || e is ArgumentException || e is NotSupportedException)
            {
                return null; // an optional visual setting cannot stop a deck submission
            }
        }
    }
}
