using System;
using System.Collections.Generic;
using System.Diagnostics;

namespace MTGFabric.Cards
{
    // Missing external cache files may appear later (another running client, or repaired disk).
    // Use a small bounded window, not a permanent negative result or a second card database.
    public sealed class CardDiskMissWindow
    {
        readonly int capacity;
        readonly long lifetime;
        readonly Func<long> clock;
        readonly Dictionary<string,long> missing = new Dictionary<string,long>(StringComparer.OrdinalIgnoreCase);
        readonly Queue<(string key,long until)> order = new Queue<(string,long)>();
        public CardDiskMissWindow() : this(2048, 30L * Stopwatch.Frequency, Stopwatch.GetTimestamp) { }
        public CardDiskMissWindow(int capacity, long lifetime, Func<long> clock)
        {
            if (capacity < 1 || lifetime < 1) throw new ArgumentOutOfRangeException();
            this.capacity = capacity;
            this.lifetime = lifetime;
            this.clock = clock;
        }
        public bool Contains(string key) => missing.TryGetValue(key, out long until) && until > clock();
        public void Add(string key)
        {
            long now = clock();
            while (order.Count > 0 && (order.Peek().until <= now || order.Count >= capacity))
                missing.Remove(order.Dequeue().key);
            if (missing.ContainsKey(key)) return;
            long until = now + lifetime;
            missing.Add(key, until);
            order.Enqueue((key, until));
        }
    }

    // Only unbound gallery textures enter this LRU. Visible UI holds leases, so eviction
    // never destroys a texture still on screen. Normal/preview art cannot enter this pool.
    public sealed class GalleryRetention
    {
        readonly Dictionary<string,int> pins = new Dictionary<string,int>();
        readonly Dictionary<string,LinkedListNode<string>> nodes = new Dictionary<string,LinkedListNode<string>>();
        readonly LinkedList<string> idle = new LinkedList<string>();
        readonly int capacity;
        public GalleryRetention(int capacity) => this.capacity = capacity;
        public void Hold(string key)
        {
            if (nodes.TryGetValue(key, out var node)) { idle.Remove(node); nodes.Remove(key); }
            pins.TryGetValue(key, out int n);
            pins[key] = n + 1;
        }
        public string Release(string key)
        {
            if (!pins.TryGetValue(key,out int n)) return null;
            if (n > 1) { pins[key] = n - 1; return null; }
            pins.Remove(key);
            return Idle(key);
        }
        public string Idle(string key)
        {
            if (pins.ContainsKey(key) || nodes.ContainsKey(key)) return null;
            nodes.Add(key,idle.AddLast(key));
            if (idle.Count <= capacity) return null;
            var old = idle.First.Value;
            idle.RemoveFirst(); nodes.Remove(old);
            return old;
        }
    }

    public static class PrintingThumbnail
    {
        // ID from Scryfall's printing list, not Forge's (sometimes different) collector numbering.
        public static string Id(string raw) => Guid.TryParseExact(raw, "D", out var id) && id != Guid.Empty
            ? id.ToString("D") : null;
        /// <summary>What a gallery shows of one exact printing: the whole card small or large, or its picture alone.</summary>
        public enum Size { Small, Card, Art }
        static readonly string[] Prefixes = { "scryfall-thumb-", "scryfall-cards-", "scryfall-crops-" }; // one length
        static readonly string[] Versions = { "small", "normal", "art_crop" };
        public static string Key(string id, Size size = Size.Small) => Prefixes[(int)size] + id;
        static int Kind(string key) => key.Length == 51 && Id(key.Substring(15)) != null
            ? Array.FindIndex(Prefixes, p => key.StartsWith(p, StringComparison.Ordinal)) : -1;
        public static bool IsThumbnailKey(string key) => Kind(key) >= 0;
        /// <summary>Scryfall's name for the size a gallery key asks for.</summary>
        public static string Version(string key) => Versions[Kind(key)];
        /// <summary>Where the picture lies: straight on Scryfall's picture server, which has no queue (the card service does).</summary>
        public static string Url(string key)
        {
            string id = Id(key.Substring(15));
            return "https://cards.scryfall.io/" + Version(key) + "/front/" + id[0] + "/" + id[1] + "/" + id + ".jpg";
        }
        /// <summary>Larger pictures are drawn at many sizes, so they need their smaller copies (mipmaps).</summary>
        public static bool IsSmall(string key) => Kind(key) == (int)Size.Small;
    }
}
