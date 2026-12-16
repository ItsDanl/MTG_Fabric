using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.Networking;

namespace MTGFabric.Cards
{
    /// <summary>
    /// Card images from Scryfall, downloaded on first use and cached on disk (never bundled).
    /// Scryfall asks for at most ~10 requests per second and a User-Agent; requests are queued accordingly.
    /// </summary>
    public sealed class CardImages : MonoBehaviour
    {
        const float SecondsBetweenRequests = 0.1f;
        const string UserAgent = "MTGFabric/0.1 (free fan project)";

        static CardImages instance;
        readonly Dictionary<string, Texture2D> memory = new Dictionary<string, Texture2D>();
        readonly Dictionary<string, List<Action<Texture2D>>> waiting = new Dictionary<string, List<Action<Texture2D>>>();
        // Two lines: cards on screen now (first), and cards fetched ahead of time (a deck at the start of a game).
        readonly Queue<(string key, string name, string set, bool face)> queue = new Queue<(string, string, string, bool)>();
        readonly Queue<(string key, string name, string set, bool face)> later = new Queue<(string, string, string, bool)>();
        /// <summary>Downloads at once. Scryfall allows about 10 requests a second; each worker waits for its answer
        /// and then a moment, so three stay under that while loading about three times faster than one.</summary>
        const int Workers = 3;
        readonly HashSet<string> ahead = new HashSet<string>();
        readonly HashSet<string> failed = new HashSet<string>();
        string folder;
        CardImagesFetchPolicy fetchPolicy = default;

        public static CardImages Instance
        {
            get
            {
                if (instance == null)
                {
                    var go = new GameObject("Card Images");
                    DontDestroyOnLoad(go);
                    instance = go.AddComponent<CardImages>();
                }
                return instance;
            }
        }

        void Awake()
        {
#if UNITY_EDITOR
            // Read before the first menu/game request; builds always retain the default policy.
            fetchPolicy = new CardImagesFetchPolicy(true,
                Environment.GetEnvironmentVariable(CardImagesFetchPolicy.EditorCacheOnlyVariable));
#endif
            folder = Path.Combine(Application.persistentDataPath, "CardImages");
            Directory.CreateDirectory(folder);
            for (int i = 0; i < Workers; i++) StartCoroutine(DownloadLoop());
        }

        /// <summary>Calls <paramref name="onReady"/> with the image (now if in memory, later after loading). Never called on failure.</summary>
        /// <param name="face">True when <paramref name="name"/> may be one side of a double-faced card (e.g. its back,
        /// "The Prismatic Bridge"): the card is looked up first so the picture of that side is used, not the front.</param>
        /// <param name="art">The art alone (Scryfall's art crop), not the whole card: encounter cards frame it themselves.</param>
        /// <param name="exact">This printing, even if you prefer another (the printing pickers).</param>
        /// <param name="small">Scryfall's small image (146×204, a few KB): for grids of many printings.</param>
        public void Get(string name, string setCode, Action<Texture2D> onReady, bool face = false, bool art = false, bool exact = false, bool small = false)
        {
            if (string.IsNullOrEmpty(name)) return;
            if (!art && !exact) setCode = PreferredPrintings.Get(name) ?? setCode; // the art you picked (P) wins everywhere
            string key = Key(name, setCode) + (art ? ArtSuffix : "") + (small ? SmallTag : "");
            if (memory.TryGetValue(key, out var tex)) { onReady(tex); return; }
            if (failed.Contains(key)) return;

            if (!waiting.TryGetValue(key, out var list))
            {
                string path = FilePath(key);
                var source = fetchPolicy.OnCacheLookup(File.Exists(path));
                if (source == CardImagesFetchPolicy.Source.TextOnly) return;
                waiting[key] = list = new List<Action<Texture2D>>();
                string slot = art ? ArtSuffix : small ? (setCode ?? "") + SmallTag : setCode;
                if (source == CardImagesFetchPolicy.Source.DiskCache)
                    StartCoroutine(LoadFromDisk(key, name, slot, path, face));
                else queue.Enqueue((key, name, slot, face));
            }
            else if (fetchPolicy.AllowsRemote && ahead.Remove(key)) queue.Enqueue((key, name, art ? ArtSuffix : small ? (setCode ?? "") + SmallTag : setCode, face)); // fetched ahead, needed now: jump the line
            list.Add(onReady);
        }

        // Cached images are decoded on a background thread (decoding on the main thread froze frames).
        IEnumerator LoadFromDisk(string key, string name, string set, string path, bool face)
        {
            using (var req = new UnityWebRequest(new Uri(path).AbsoluteUri, "GET", Decoder(), null))
            {
                yield return req.SendWebRequest();
                var tex = req.result == UnityWebRequest.Result.Success ? DownloadHandlerTexture.GetContent(req) : null;
                if (tex != null) Ready(key, tex);
                else if (fetchPolicy.OnCacheDecodeFailure() == CardImagesFetchPolicy.Source.Remote)
                    queue.Enqueue((key, name, set, face)); // damaged cache file: download it again
                else
                {
                    failed.Add(key);
                    waiting.Remove(key);
                }
            }
        }

        IEnumerator DownloadLoop()
        {
            if (!fetchPolicy.AllowsRemote) yield break;
            while (true)
            {
                if (queue.Count == 0 && later.Count == 0) { yield return null; continue; }
                var (key, name, set, face) = queue.Count > 0 ? queue.Dequeue() : later.Dequeue();
                if (memory.ContainsKey(key)) continue; // fetched ahead and asked for again: already here
                Texture2D tex = null;
                bool busy = false;
                if (set == ArtSuffix || (set != null && set.EndsWith(SmallTag)))
                {
                    // Art crop of any printing (encounter cards), or a printing's small image (printing grids):
                    // one request, no printing lookups, no mipmaps.
                    string artUrl = set == ArtSuffix
                        ? "https://api.scryfall.com/cards/named?format=image&version=art_crop&exact=" + UnityWebRequest.EscapeURL(name)
                        : Url(name, set.Substring(0, set.Length - SmallTag.Length) is var s0 && s0.Length > 0 ? s0 : null).Replace("version=normal", "version=small");
                    using (var req = new UnityWebRequest(artUrl, "GET", Decoder(set == ArtSuffix), null))
                    {
                        req.SetRequestHeader("User-Agent", UserAgent);
                        req.SetRequestHeader("Accept", "image/*");
                        if (ScryfallGate.IsApi(req.url)) yield return ScryfallGate.Turn(); // one queue with CardData
                        yield return req.SendWebRequest();
                        if (req.result == UnityWebRequest.Result.Success)
                        {
                            tex = DownloadHandlerTexture.GetContent(req);
                            if (tex != null) File.WriteAllBytes(FilePath(key), req.downloadHandler.data);
                        }
                        else if (req.responseCode == 429) busy = true;
                    }
                    if (busy) { queue.Enqueue((key, name, set, face)); yield return new WaitForSecondsRealtime(2f); continue; }
                    if (tex == null) { failed.Add(key); waiting.Remove(key); continue; }
                    Ready(key, tex);
                    continue;
                }
                // Forge's set code can differ from Scryfall's (e.g. very new sets); fall back to any printing.
                // Forge calls tokens "Plant Token" with the parent set code; Scryfall files them as "Plant" in set "t" + code.
                string lookup = name, lookupSet = set;
                if (name.EndsWith(" Token"))
                {
                    lookup = name.Substring(0, name.Length - " Token".Length);
                    if (!string.IsNullOrEmpty(set)) lookupSet = "t" + set;
                }
                string setOnly = lookupSet != null && lookupSet.Contains("#") ? lookupSet.Substring(0, lookupSet.IndexOf('#')) : null;
                // An exact printing is trusted only if Scryfall's card at that set/number has this name: collector
                // numbers in decks (and Forge's) don't always match Scryfall's (e.g. WWK 107 is not Omnath).
                string exact = null;
                if (setOnly != null)
                {
                    using (var info = UnityWebRequest.Get(Url(lookup, lookupSet).Replace("format=image&version=normal", "format=json")))
                    {
                        info.SetRequestHeader("User-Agent", UserAgent);
                        if (ScryfallGate.IsApi(info.url)) yield return ScryfallGate.Turn(); // one queue with CardData
                        yield return info.SendWebRequest();
                        if (info.result == UnityWebRequest.Result.Success) exact = ExactImage(info.downloadHandler.text, lookup);
                    }
                }
                if (exact == null && face)
                {
                    // One side of a double-faced card: find the card by that side's name, then take that side's picture.
                    string json = "https://api.scryfall.com/cards/named?format=json&exact=" + UnityWebRequest.EscapeURL(lookup);
                    using (var info = UnityWebRequest.Get(json))
                    {
                        info.SetRequestHeader("User-Agent", UserAgent);
                        if (ScryfallGate.IsApi(info.url)) yield return ScryfallGate.Turn(); // one queue with CardData
                        yield return info.SendWebRequest();
                        if (info.result == UnityWebRequest.Result.Success) exact = ExactImage(info.downloadHandler.text, lookup);
                    }
                }
                foreach (string url in new[] { exact, setOnly == null ? (string.IsNullOrEmpty(lookupSet) ? null : Url(lookup, lookupSet)) : Url(lookup, setOnly), Url(lookup, null) })
                {
                    if (url == null) continue;
                    using (var req = new UnityWebRequest(url, "GET", Decoder(), null))
                    {
                        req.SetRequestHeader("User-Agent", UserAgent);
                        req.SetRequestHeader("Accept", "image/*");
                        if (ScryfallGate.IsApi(req.url)) yield return ScryfallGate.Turn(); // one queue with CardData
                        yield return req.SendWebRequest();
                        if (req.result == UnityWebRequest.Result.Success)
                        {
                            tex = DownloadHandlerTexture.GetContent(req);
                            if (tex != null) File.WriteAllBytes(FilePath(key), req.downloadHandler.data);
                            break;
                        }
                        if (req.responseCode == 429) { busy = true; break; } // Scryfall: too many requests
                        if (req.responseCode != 404)
                        {
                            Debug.LogWarning($"[MTG Fabric] Card image {name}: {req.responseCode} {req.error}");
                            break;
                        }
                    }
                }
                if (busy)
                {
                    // Slow down and try this card again later (a shop shows 24 new cards at once).
                    queue.Enqueue((key, name, set, face));
                    yield return new WaitForSecondsRealtime(2f);
                    continue;
                }
                if (tex == null) { failed.Add(key); waiting.Remove(key); continue; }
                Ready(key, tex);
            }
        }

        /// <summary>
        /// Fetches pictures ahead of time (cards that will show soon, e.g. your deck when a game starts), behind
        /// anything on screen. Cached ones are left on disk until shown (they load fast from there).
        /// </summary>
        public void Prefetch(IEnumerable<(string name, string set)> cards)
        {
            if (!fetchPolicy.AllowsRemote) return;
            foreach (var (name0, set0) in cards)
            {
                if (string.IsNullOrEmpty(name0)) continue;
                string setCode = PreferredPrintings.Get(name0) ?? set0;
                string key = Key(name0, setCode);
                if (memory.ContainsKey(key) || failed.Contains(key) || waiting.ContainsKey(key) || File.Exists(FilePath(key))) continue;
                waiting[key] = new List<Action<Texture2D>>();
                ahead.Add(key);
                later.Enqueue((key, name0, setCode, false));
            }
        }

        void Ready(string key, Texture2D tex)
        {
            memory[key] = tex;
            if (!waiting.TryGetValue(key, out var callbacks)) return;
            waiting.Remove(key);
            foreach (var cb in callbacks) cb(tex);
        }

        // GPU-only texture with mipmaps (cards are drawn at many sizes); nothing reads card pixels on the CPU.
        static DownloadHandlerTexture Decoder(bool mipmaps = true)
        {
            var p = DownloadedTextureParams.Default;
            p.readable = false;
            p.mipmapChain = mipmaps;
            return new DownloadHandlerTexture(p);
        }

        /// <summary>The normal-size image of a Scryfall card (JSON) if its name is <paramref name="name"/>, else null.</summary>
        static string ExactImage(string json, string name)
        {
            try
            {
                var card = Newtonsoft.Json.Linq.JObject.Parse(json);
                string found = (string)card["name"] ?? "";
                bool same = found.Equals(name, StringComparison.OrdinalIgnoreCase)
                            || found.StartsWith(name + " //", StringComparison.OrdinalIgnoreCase)
                            || found.EndsWith("// " + name, StringComparison.OrdinalIgnoreCase)
                            || found.Contains("// " + name + " //");
                if (!same) return null;
                // One picture for the whole card (split, adventure, flip cards): that one.
                string whole = (string)card["image_uris"]?["normal"];
                if (whole != null) return whole;
                // Double-faced: the picture of the side with this name (front if none matches).
                var faces = card["card_faces"] as Newtonsoft.Json.Linq.JArray;
                if (faces == null) return null;
                foreach (var f in faces)
                    if (string.Equals((string)f["name"], name, StringComparison.OrdinalIgnoreCase) && f["image_uris"] != null)
                        return (string)f["image_uris"]["normal"];
                return (string)faces[0]?["image_uris"]?["normal"];
            }
            catch (Newtonsoft.Json.JsonException) { return null; }
        }

        /// <summary>"set#number" names one exact printing (its art); a set alone means any printing in that set.</summary>
        public static string Printing(string set, string number) =>
            string.IsNullOrEmpty(set) ? null : string.IsNullOrEmpty(number) ? set : set + "#" + number;

        static string Url(string name, string set)
        {
            int hash = set?.IndexOf('#') ?? -1;
            if (hash > 0) // exact printing
                return "https://api.scryfall.com/cards/" + UnityWebRequest.EscapeURL(set.Substring(0, hash).ToLowerInvariant()) + "/"
                       + UnityWebRequest.EscapeURL(set.Substring(hash + 1)) + "?format=image&version=normal";
            string url = "https://api.scryfall.com/cards/named?format=image&version=normal&exact=" + UnityWebRequest.EscapeURL(name);
            if (!string.IsNullOrEmpty(set)) url += "&set=" + UnityWebRequest.EscapeURL(set.ToLowerInvariant());
            return url;
        }

        /// <summary>Marks an art-crop request (in the queue's set slot, and on the cache key).</summary>
        const string ArtSuffix = "#art";
        /// <summary>Marks a small-image request (after the printing in the queue's set slot, and on the cache key).</summary>
        const string SmallTag = "#small";

        static string Key(string name, string set) => (set ?? "any").ToLowerInvariant() + "_" + name;

        string FilePath(string key)
        {
            foreach (char c in Path.GetInvalidFileNameChars()) key = key.Replace(c, '_');
            return Path.Combine(folder, key + ".jpg");
        }
    }
}
