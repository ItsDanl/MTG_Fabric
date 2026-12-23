using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;
using UnityEngine.Networking;

namespace MTGFabric.Cards
{
    /// <summary>The few card facts the deck editor shows (from Scryfall).</summary>
    public sealed class CardInfo
    {
        public string name, type_line, mana_cost, set, collector_number;
        /// <summary>Scryfall's rarity of this printing: common, uncommon, rare, mythic (special, bonus).</summary>
        public string rarity;
        // Set only for results of a print list query.
        [JsonIgnore] public string printingId, illustration_id, artist, set_name, released_at;
        /// <summary>A promo, oversized or art-series style printing: never the first one offered for its picture.</summary>
        [JsonIgnore] public bool unusual;
        /// <summary>Rules text and stats (for a card's text face while its picture loads). Double-faced: the front's.</summary>
        public string oracle_text, power, toughness, loyalty;
        /// <summary>Cache version: 2 = has rules text (older cache files are fetched again).</summary>
        public int v;
        public float cmc;
        public List<string> color_identity = new List<string>();

        public string MainType()
        {
            string t = type_line ?? "";
            foreach (string k in new[] { "Creature", "Planeswalker", "Battle", "Instant", "Sorcery", "Artifact", "Enchantment", "Land" })
                if (t.Contains(k)) return k;
            return "Other";
        }
    }

    /// <summary>
    /// Card facts and search from Scryfall's public API, cached on disk. Whole decks are fetched in batches of 75
    /// (/cards/collection). Requests are spaced to respect Scryfall's rate limit.
    /// </summary>
    public sealed class CardData : MonoBehaviour
    {
        const string UserAgent = "MTGFabric/0.1 (free fan project)";
        const float Spacing = 0.1f;
        static CardData instance;
        readonly Dictionary<string, CardInfo> memory = new Dictionary<string, CardInfo>(StringComparer.OrdinalIgnoreCase);
        readonly CardDiskMissWindow diskMisses = new CardDiskMissWindow();
        string folder;
        float nextRequestAt;

        public static CardData Instance
        {
            get
            {
                if (instance == null)
                {
                    var go = new GameObject("Card Data");
                    DontDestroyOnLoad(go);
                    instance = go.AddComponent<CardData>();
                }
                return instance;
            }
        }

        void Awake()
        {
            folder = Path.Combine(Application.persistentDataPath, "CardData");
            Directory.CreateDirectory(folder);
        }

        public CardInfo Cached(string name)
        {
            if (string.IsNullOrEmpty(name)) return null;
            // "Front // Back" (how decks may name a double-faced card) is also known by its front face.
            string front = Front(name);
            var known = front != name ? CachedExact(name) ?? CachedExact(front) : CachedExact(name);
            return known != null && known.v >= 2 ? known : FromIndex(name) ?? known;
        }

        /// <summary>The front face of "Front // Back"; other names unchanged.</summary>
        public static string Front(string name)
        {
            int split = name.IndexOf(" // ", StringComparison.Ordinal);
            return split > 0 ? name.Substring(0, split) : name;
        }

        /// <summary>The card's facts from Forge's card index (offline, no Scryfall request), or null.</summary>
        CardInfo FromIndex(string name)
        {
            var card = CardIndexFile.Current?.Find(name);
            if (card == null) return null;
            string key = "index:" + card.Name;
            if (!memory.TryGetValue(key, out var info)) memory[key] = info = card.ToInfo();
            return info;
        }

        CardInfo CachedExact(string name)
        {
            if (memory.TryGetValue(name, out var info)) return info;
            if (diskMisses.Contains(name)) return null;
            string path = FilePath(name);
            if (!File.Exists(path)) { diskMisses.Add(name); return null; }
            try { return memory[name] = JsonConvert.DeserializeObject<CardInfo>(File.ReadAllText(path)); }
            catch (JsonException) { return null; } // a damaged cache file is fetched again
        }

        /// <summary>
        /// Makes sure all these cards are known (cache or Scryfall), then calls <paramref name="done"/>.
        /// <paramref name="progress"/> (looked up, to look up) is called only when some must be fetched.
        /// </summary>
        public void Ensure(IEnumerable<string> names, Action done, Action<int, int> progress = null) =>
            StartCoroutine(EnsureRoutine(names.Distinct(StringComparer.OrdinalIgnoreCase).ToList(), done, progress));

        IEnumerator EnsureRoutine(List<string> names, Action done, Action<int, int> progress)
        {
            var missing = names.Where(n => (Cached(n)?.v ?? 0) < 2).ToList();
            // Always answer on a later frame: callers redraw in the callback, and a callback that ran while they were
            // still drawing (everything known already, e.g. from the card index) drew a second copy under the first.
            if (missing.Count == 0) yield return null;
            for (int i = 0; i < missing.Count; i += 75)
            {
                progress?.Invoke(i, missing.Count);
                // Scryfall's collection lookup finds double-faced cards by their front face, not by "Front // Back".
                var ids = new JArray(missing.Skip(i).Take(75).Select(n => new JObject { ["name"] = Front(n) }));
                var body = new JObject { ["identifiers"] = ids }.ToString(Formatting.None);
                using (var req = new UnityWebRequest("https://api.scryfall.com/cards/collection", "POST"))
                {
                    req.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(body));
                    req.downloadHandler = new DownloadHandlerBuffer();
                    req.SetRequestHeader("Content-Type", "application/json");
                    yield return Send(req);
                    if (req.result == UnityWebRequest.Result.Success)
                        foreach (var card in JObject.Parse(req.downloadHandler.text)["data"] ?? new JArray()) Store(card);
                    else Debug.LogWarning("[MTG Fabric] Scryfall collection: " + req.error);
                }
            }
            done?.Invoke();
        }

        /// <summary>Scryfall search (their query syntax), first page; most-played Commander cards first.</summary>
        public void Search(string query, Action<List<CardInfo>> done)
        {
            if (searches.TryGetValue(query, out var known)) { done(known); return; } // same query this session
            StartCoroutine(SearchRoutine(query, done));
        }

        readonly Dictionary<string, List<CardInfo>> searches = new Dictionary<string, List<CardInfo>>();

        /// <summary>One official ruling (Scryfall's card rulings: Wizards of the Coast's, or Scryfall's own notes).</summary>
        public sealed class Ruling
        {
            public string date, source, text;
        }

        /// <summary>A card's rulings, newest first. Cached on disk for 30 days; offline, an older copy is used.
        /// <paramref name="done"/> gets null when there is neither a network answer nor a copy; its second value is
        /// the day the copy was fetched (so the window can say how fresh it is).</summary>
        public void Rulings(string cardName, Action<List<Ruling>, DateTime> done)
        {
            if (string.IsNullOrEmpty(cardName)) { done(null, default); return; }
            StartCoroutine(RulingsRoutine(Front(cardName), done));
        }

        IEnumerator RulingsRoutine(string name, Action<List<Ruling>, DateTime> done)
        {
            string dir = Path.Combine(Application.persistentDataPath, "Rulings");
            Directory.CreateDirectory(dir);
            string file = Path.Combine(dir, string.Concat(name.Select(ch => Path.GetInvalidFileNameChars().Contains(ch) ? '_' : ch)) + ".json");
            List<Ruling> Read() => JsonConvert.DeserializeObject<List<Ruling>>(File.ReadAllText(file));
            if (File.Exists(file) && DateTime.UtcNow - File.GetLastWriteTimeUtc(file) < TimeSpan.FromDays(30))
            {
                List<Ruling> cached = null;
                try { cached = Read(); } catch (Exception) { }
                if (cached != null) { done(cached, File.GetLastWriteTimeUtc(file)); yield break; }
            }
            List<Ruling> fresh = null;
            string uri = "https://api.scryfall.com/cards/named?format=json&exact=" + UnityWebRequest.EscapeURL(name);
            using (var req = UnityWebRequest.Get(uri))
            {
                yield return Send(req);
                uri = req.result == UnityWebRequest.Result.Success ? (string)JObject.Parse(req.downloadHandler.text)["rulings_uri"] : null;
            }
            if (uri != null)
                using (var req = UnityWebRequest.Get(uri))
                {
                    yield return Send(req);
                    if (req.result == UnityWebRequest.Result.Success)
                    {
                        fresh = new List<Ruling>();
                        foreach (var r in JObject.Parse(req.downloadHandler.text)["data"] ?? new JArray())
                            fresh.Add(new Ruling { date = (string)r["published_at"], source = (string)r["source"], text = (string)r["comment"] });
                        fresh = fresh.OrderByDescending(r => r.date).ToList();
                        try { File.WriteAllText(file, JsonConvert.SerializeObject(fresh)); } catch (Exception) { }
                    }
                }
            if (fresh != null) { done(fresh, DateTime.UtcNow); yield break; }
            // Offline or Scryfall unreachable: an older copy is better than nothing.
            List<Ruling> stale = null;
            if (File.Exists(file)) try { stale = Read(); } catch (Exception) { }
            done(stale, stale != null ? File.GetLastWriteTimeUtc(file) : default);
        }

        /// <summary>Every printing of a card (newest first), for choosing its art.</summary>
        public void Printings(string cardName, Action<List<CardInfo>> done)
        {
            if (string.IsNullOrEmpty(cardName)) { done(new List<CardInfo>()); return; }
            if (prints.TryGetValue(cardName, out var known)) { done(known); return; }
            if (pendingPrints.TryGetValue(cardName, out var pending)) { pending.Add(done); return; }
            pendingPrints.Add(cardName, new List<Action<List<CardInfo>>> { done });
            StartCoroutine(PrintingsRoutine(cardName));
        }

        readonly Dictionary<string,List<CardInfo>> prints = new Dictionary<string,List<CardInfo>>(StringComparer.OrdinalIgnoreCase);
        readonly Queue<string> printKeys = new Queue<string>();
        readonly Dictionary<string,List<Action<List<CardInfo>>>> pendingPrints =
            new Dictionary<string,List<Action<List<CardInfo>>>>(StringComparer.OrdinalIgnoreCase);

        internal static CardInfo ReadPrinting(JObject card)
        {
            string Text(string field) => card?[field]?.Type == JTokenType.String ? (string)card[field] : null;
            var name = Text("name"); var set = Text("set"); var number = Text("collector_number");
            if (string.IsNullOrEmpty(name) || string.IsNullOrEmpty(set) || string.IsNullOrEmpty(number)) return null;
            // A double-faced card keeps its picture's facts on its faces.
            var front = (card["card_faces"] as JArray)?.OfType<JObject>().FirstOrDefault();
            string Face(string field) => Text(field) ?? (front?[field]?.Type == JTokenType.String ? (string)front[field] : null);
            bool Is(string field) => card[field]?.Type == JTokenType.Boolean && (bool)card[field];
            return new CardInfo { printingId = PrintingThumbnail.Id(Text("id")), name = name, set = set,
                collector_number = number, type_line = Text("type_line"), mana_cost = Text("mana_cost"),
                illustration_id = Face("illustration_id"), artist = Face("artist"), set_name = Text("set_name"),
                released_at = Text("released_at"), unusual = Is("promo") || Is("oversized") || Is("textless") };
        }

        /// <summary>The printing Scryfall shows for a card when nobody names one ("set#number"), or null when it doesn't answer.</summary>
        public void DefaultPrinting(string cardName, Action<string> done)
        {
            if (defaults.TryGetValue(cardName, out string known)) { done(known); return; }
            StartCoroutine(DefaultPrintingRoutine(cardName, done));
        }

        readonly Dictionary<string, string> defaults = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        IEnumerator DefaultPrintingRoutine(string cardName, Action<string> done)
        {
            string printing = null;
            using (var req = UnityWebRequest.Get("https://api.scryfall.com/cards/named?exact=" + UnityWebRequest.EscapeURL(cardName)))
            {
                yield return Send(req);
                if (req.result == UnityWebRequest.Result.Success)
                    try
                    {
                        var card = ReadPrinting(JObject.Parse(req.downloadHandler.text));
                        if (card != null) defaults[cardName] = printing = CardImages.Printing(card.set, card.collector_number);
                    }
                    catch (JsonException) { }
            }
            done(printing);
        }

        const int MostPrintingPages = 6;

        /// <summary>The address of the next page, only if it is Scryfall's own.</summary>
        static string NextPage(string url) =>
            url != null && url.StartsWith("https://api.scryfall.com/", StringComparison.Ordinal) ? url : null;

        IEnumerator PrintingsRoutine(string cardName)
        {
            var results = new List<CardInfo>();
            string url = "https://api.scryfall.com/cards/search?unique=prints&order=released&dir=desc&q="
                         + UnityWebRequest.EscapeURL("!\"" + cardName + "\" game:paper");
            int busy = 0;
            // A page holds 175 printings; a basic land has several pages.
            for (int page = 0; page < MostPrintingPages && url != null;)
            using (var req = UnityWebRequest.Get(url))
            {
                yield return Send(req);
                // Scryfall busy ("429 Too Many Requests"): wait and ask again, rather than "no other printings".
                if (req.responseCode == 429 && busy < 3) { yield return new WaitForSecondsRealtime(1f + busy++); continue; }
                if (req.result == UnityWebRequest.Result.Success)
                {
                    JObject parsed = null;
                    try { parsed = JObject.Parse(req.downloadHandler.text); } catch (JsonException) { }
                    if (!(parsed?["data"] is JArray rows)) break;
                    foreach (var card in rows.OfType<JObject>())
                        if (ReadPrinting(card) is CardInfo printing) results.Add(printing);
                    if (results.Count == 0 && rows.Count > 0) break; // malformed answer: do not memoize it
                    page++;
                    url = page < MostPrintingPages && parsed["has_more"]?.Type == JTokenType.Boolean && (bool)parsed["has_more"]
                        ? NextPage((string)parsed["next_page"]) : null;
                    if (url != null) continue;
                    if (printKeys.Count >= 64) prints.Remove(printKeys.Dequeue());
                    prints[cardName] = results;
                    printKeys.Enqueue(cardName);
                }
                else Debug.LogWarning("[MTG Fabric] Scryfall printings: " + req.error);
                break;
            }
            var callbacks = pendingPrints[cardName];
            pendingPrints.Remove(cardName);
            foreach (var cb in callbacks)
                try { cb?.Invoke(results); } catch (Exception e) { Debug.LogException(e); }
        }

        IEnumerator SearchRoutine(string query, Action<List<CardInfo>> done)
        {
            var results = new List<CardInfo>();
            string url = "https://api.scryfall.com/cards/search?order=edhrec&unique=cards&q=" + UnityWebRequest.EscapeURL(query);
            for (int attempt = 0; attempt < 4; attempt++)
            using (var req = UnityWebRequest.Get(url))
            {
                yield return Send(req);
                if (req.responseCode == 429) { yield return new WaitForSecondsRealtime(1f + attempt); continue; } // Scryfall busy: again
                if (req.result == UnityWebRequest.Result.Success)
                {
                    foreach (var card in JObject.Parse(req.downloadHandler.text)["data"] ?? new JArray()) results.Add(Store(card));
                    searches[query] = results;
                }
                else if (req.responseCode == 404) searches[query] = results; // no results is an answer too
                else Debug.LogWarning("[MTG Fabric] Scryfall search: " + req.error);
                break;
            }
            done(results);
        }

        IEnumerator Send(UnityWebRequest req)
        {
            yield return ScryfallGate.Turn(); // shared with the picture downloads (CardImages)
            req.SetRequestHeader("User-Agent", UserAgent);
            req.SetRequestHeader("Accept", "application/json");
            yield return req.SendWebRequest();
        }

        CardInfo Store(JToken card)
        {
            var info = new CardInfo
            {
                name = (string)card["name"],
                type_line = (string)card["type_line"],
                mana_cost = (string)card["mana_cost"] ?? (string)card["card_faces"]?[0]?["mana_cost"],
                oracle_text = (string)card["oracle_text"] ?? (string)card["card_faces"]?[0]?["oracle_text"],
                power = (string)card["power"] ?? (string)card["card_faces"]?[0]?["power"],
                toughness = (string)card["toughness"] ?? (string)card["card_faces"]?[0]?["toughness"],
                loyalty = (string)card["loyalty"] ?? (string)card["card_faces"]?[0]?["loyalty"],
                v = 2,
                set = (string)card["set"],
                collector_number = (string)card["collector_number"],
                rarity = (string)card["rarity"],
                cmc = (float?)card["cmc"] ?? 0,
                color_identity = card["color_identity"]?.ToObject<List<string>>() ?? new List<string>(),
            };
            string json = JsonConvert.SerializeObject(info);
            memory[info.name] = info;
            File.WriteAllText(FilePath(info.name), json);
            // Double-faced cards: Scryfall's name is "Front // Back", decks name only the front face
            // ("Esika, Queen of Myrkwood"). Keep it under the front name too, or lookups by deck name miss it.
            int split = info.name.IndexOf(" // ", StringComparison.Ordinal);
            if (split > 0)
            {
                string front = info.name.Substring(0, split);
                memory[front] = info;
                File.WriteAllText(FilePath(front), json);
            }
            return info;
        }

        string FilePath(string name)
        {
            foreach (char c in Path.GetInvalidFileNameChars()) name = name.Replace(c, '_');
            return Path.Combine(folder, name + ".json");
        }
    }
}
