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
        public static string Key(string id) => "scryfall-thumb-" + id;
        public static bool IsThumbnailKey(string key) => key.Length == 51 && key.StartsWith("scryfall-thumb-", StringComparison.Ordinal)
            && Id(key.Substring(15)) != null;
    }
}
