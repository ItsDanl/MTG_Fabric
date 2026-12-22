using System;
using System.Collections.Generic;
using UnityEngine;

namespace MTGFabric.UI
{
    /// <summary>
    /// The built-in borders and titles a player can pick, by the ids that travel to the others. Everything is free.
    /// A border is one material for the whole banner: the carved ring round the picture, the metal edge under the art
    /// and the separator (Resources/Profile, drawn by tools/art/profile-art.py).
    /// </summary>
    public static class ProfileLook
    {
        public static readonly IReadOnlyList<(string id, string label)> Borders = new[]
        {
            ("ivory", "Ivory"), ("jade", "Jade"), ("laurel", "Laurel"), ("eclipse", "Eclipse"),
        };

        public static readonly IReadOnlyList<(string id, string label)> Titles = new[]
        {
            ("keeper", "Keeper of the Grove"), ("wings", "Wings of War"), ("tactician", "Table Tactician"),
            ("brewer", "Deck Brewer"), ("stormcaller", "Stormcaller"), ("gravewalker", "Gravewalker"),
            ("dragonfriend", "Friend of Dragons"), ("lastone", "Last One Standing"),
        };

        /// <summary>A title's words, or "" for none or one from a newer version.</summary>
        public static string Title(string id)
        {
            foreach (var t in Titles) if (t.id == id) return t.label;
            return "";
        }

        /// <summary>The computer's border; people can't pick it.</summary>
        public const string Steel = "steel";

        /// <summary>The border picture is this much wider than the round picture inside it.</summary>
        public const float BorderScale = 1.6f;

        static readonly Dictionary<string, Texture2D> loaded = new Dictionary<string, Texture2D>();

        public static Texture2D Border(string id) => Load("border-" + Known(id));
        /// <summary>The metal edge, laid along a curve: it repeats sideways.</summary>
        public static Texture2D EdgeStrip(string id) => Load("edge-" + Known(id));
        /// <summary>The separator: a thin line with a small eclipse in the middle.</summary>
        public static Texture2D Rule(string id) => Load("rule-" + Known(id));

        /// <summary>Ivory for none, or one from a newer version.</summary>
        static string Known(string id)
        {
            if (id == Steel) return id;
            foreach (var b in Borders) if (b.id == id) return id;
            return "ivory";
        }

        static Texture2D Load(string name)
        {
            if (loaded.TryGetValue(name, out var tex) && tex != null) return tex;
            return loaded[name] = Flat.RawTexture("Profile/" + name, name.StartsWith("edge") ? TextureWrapMode.Repeat : TextureWrapMode.Clamp);
        }
    }
}
