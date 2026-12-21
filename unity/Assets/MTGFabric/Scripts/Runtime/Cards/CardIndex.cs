using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;

namespace MTGFabric.Cards
{
    /// <summary>One card from Forge's card index (written by mtgbridge.CardIndex; short field names keep the file small).</summary>
    public sealed class IndexCard
    {
        [JsonProperty("n")] public string Name;
        [JsonProperty("m")] public string ManaCost;
        [JsonProperty("v")] public float ManaValue;
        [JsonProperty("t")] public string TypeLine;
        /// <summary>Colours as WUBRG letters ("" = colourless).</summary>
        [JsonProperty("c")] public string Colors = "";
        [JsonProperty("i")] public string Identity = "";
        [JsonProperty("o")] public string Text;
        [JsonProperty("p")] public string Power;
        [JsonProperty("h")] public string Toughness;
        [JsonProperty("l")] public string Loyalty;
        [JsonProperty("d")] public string Defense;
        [JsonProperty("k")] public List<string> Keywords;
        /// <summary>Rarity of the newest printing: C, U, R, M (S special, L land, T token).</summary>
        [JsonProperty("r")] public string Rarity;
        /// <summary>Printings as "SET:number", newest first.</summary>
        [JsonProperty("s")] public List<string> Printings;
        /// <summary>Formats it is legal in (indexes into <see cref="CardIndex.Formats"/>).</summary>
        [JsonProperty("f")] public List<int> Legal;
        [JsonProperty("cmd")] public bool CanBeCommander;
        /// <summary>Back face (two-faced, split, adventure): name, type line, rules text.</summary>
        [JsonProperty("bn")] public string BackName;
        [JsonProperty("bt")] public string BackType;
        [JsonProperty("bo")] public string BackText;

        public string NewestSet => Printings != null && Printings.Count > 0 ? Printings[0].Split(':')[0] : null;
        public string NewestNumber => Printings != null && Printings.Count > 0 && Printings[0].Contains(":") ? Printings[0].Split(':')[1] : null;

        /// <summary>The same facts in the deck editor's shape, so the editor and its stats work unchanged.</summary>
        public CardInfo ToInfo() => new CardInfo
        {
            name = Name, type_line = TypeLine, mana_cost = ManaCost, cmc = ManaValue,
            oracle_text = Text, power = Power, toughness = Toughness, loyalty = Loyalty, v = 2,
            // No set: Forge's set codes don't always match Scryfall's, and the art comes from Scryfall.
            color_identity = Identity.Select(ch => ch.ToString()).ToList(),
        };
    }

    /// <summary>
    /// Every card Forge knows, loaded in memory from the index file (see <see cref="CardIndexFile"/>): instant,
    /// offline search, and every card in it is one Forge can play. Pure C#: tests load it from text.
    /// </summary>
    public sealed class CardIndex
    {
        sealed class FileShape
        {
            public int version;
            public List<string> formats = new List<string>();
            public List<IndexCard> cards = new List<IndexCard>();
        }

        public IReadOnlyList<IndexCard> Cards { get; private set; } = new List<IndexCard>();
        /// <summary>Format names, in the order <see cref="IndexCard.Legal"/> refers to.</summary>
        public IReadOnlyList<string> Formats { get; private set; } = new List<string>();
        readonly Dictionary<string, IndexCard> byName = new Dictionary<string, IndexCard>(StringComparer.OrdinalIgnoreCase);

        public static CardIndex Parse(TextReader reader)
        {
            var shape = JsonSerializer.CreateDefault().Deserialize<FileShape>(new JsonTextReader(reader)) ?? new FileShape();
            var index = new CardIndex { Cards = shape.cards ?? new List<IndexCard>(), Formats = shape.formats ?? new List<string>() };
            foreach (var c in index.Cards)
            {
                if (string.IsNullOrEmpty(c.Name)) continue;
                index.byName[c.Name] = c;
                // Also findable by the front face of "Front // Back" and by the back face's own name.
                string front = CardData.Front(c.Name);
                if (front != c.Name && !index.byName.ContainsKey(front)) index.byName[front] = c;
                if (!string.IsNullOrEmpty(c.BackName) && !index.byName.ContainsKey(c.BackName)) index.byName[c.BackName] = c;
            }
            return index;
        }

        public static CardIndex Parse(string json) => Parse(new StringReader(json));

        public IndexCard Find(string name) =>
            string.IsNullOrEmpty(name) ? null
            : byName.TryGetValue(name, out var c) ? c
            : byName.TryGetValue(CardData.Front(name), out c) ? c
            : KnownCardSpelling.TryGet(name, out var spelling) && byName.TryGetValue(spelling, out c) ? c : null;

        public bool IsLegal(IndexCard card, string format)
        {
            if (card?.Legal == null) return false;
            for (int i = 0; i < Formats.Count; i++)
                if (string.Equals(Formats[i], format, StringComparison.OrdinalIgnoreCase)) return card.Legal.Contains(i);
            return false;
        }
    }
}
