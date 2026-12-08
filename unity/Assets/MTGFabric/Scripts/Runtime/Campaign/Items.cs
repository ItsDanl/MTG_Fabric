using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;

namespace MTGFabric.Campaign
{
    /// <summary>
    /// Equipment from content/campaign/items.json (Forge Adventure's items, plus our deck-size bags).
    /// A hero wears one item per slot (Neck, Left, Right, Body, Boots); bags stack.
    /// </summary>
    public sealed class Item
    {
        public string name, slot, about;
        public int price, maxHp;
        /// <summary>Cards or tokens in play at the start of every fight.</summary>
        public List<string> battlefield = new List<string>();
        /// <summary>Cards in the command zone at the start of every fight.</summary>
        public List<string> command = new List<string>();

        public bool Stacks => slot == "Bag";
    }

    public static class Items
    {
        static List<Item> cache;
        static string cachedRoot;

        public static List<Item> Load(string contentRoot)
        {
            if (contentRoot == null) return new List<Item>();
            if (cache != null && cachedRoot == contentRoot) return cache;
            string path = Path.Combine(contentRoot, "campaign", "items.json");
            cache = File.Exists(path) ? JsonConvert.DeserializeObject<List<Item>>(File.ReadAllText(path)) : new List<Item>();
            cachedRoot = contentRoot;
            return cache;
        }

        public static Item Find(string contentRoot, string name) =>
            Load(contentRoot).FirstOrDefault(i => i.name == name) ?? (name != null && equipped.TryGetValue(name, out var i2) ? i2 : null);

        /// <summary>Items equipped this session (so an item not in the file, e.g. in tests, can still be replaced).</summary>
        static readonly Dictionary<string, Item> equipped = new Dictionary<string, Item>();

        /// <summary>The hero's items as data (unknown names skipped).</summary>
        public static IEnumerable<Item> Of(Hero h, string contentRoot) =>
            h.items.Select(n => Find(contentRoot, n)).Where(i => i != null);

        /// <summary>
        /// Puts the item on the hero: it replaces what the hero wore in that slot (that item is gone), and max HP
        /// changes by the difference (never below 1; current HP follows, never below 1).
        /// </summary>
        public static void Equip(Hero h, Item item, string contentRoot)
        {
            int hp = item.maxHp;
            if (!item.Stacks)
            {
                var old = Of(h, contentRoot).FirstOrDefault(i => i.slot == item.slot);
                if (old != null)
                {
                    h.items.Remove(old.name);
                    hp -= old.maxHp;
                }
            }
            h.items.Add(item.name);
            equipped[item.name] = item;
            h.maxHp = System.Math.Max(1, h.maxHp + hp);
            h.hp = System.Math.Max(1, System.Math.Min(h.maxHp, h.hp + hp));
        }

        /// <summary>Takes the item off the hero (into the shared equipment): its max HP goes with it (never below 1).</summary>
        public static bool Unequip(Hero h, string itemName, string contentRoot)
        {
            if (!h.items.Remove(itemName)) return false;
            int hp = Find(contentRoot, itemName)?.maxHp ?? 0;
            h.maxHp = System.Math.Max(1, h.maxHp - hp);
            h.hp = System.Math.Max(1, System.Math.Min(h.maxHp, h.hp));
            return true;
        }
    }
}
