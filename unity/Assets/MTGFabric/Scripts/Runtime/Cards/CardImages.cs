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
        readonly Queue<(string key, string name, string set)> queue = new Queue<(string, string, string)>();
        readonly HashSet<string> failed = new HashSet<string>();
        string folder;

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
            folder = Path.Combine(Application.persistentDataPath, "CardImages");
            Directory.CreateDirectory(folder);
            StartCoroutine(DownloadLoop());
        }

        /// <summary>Calls <paramref name="onReady"/> with the image (now if cached, later after download). Never called on failure.</summary>
        public void Get(string name, string setCode, Action<Texture2D> onReady)
        {
            if (string.IsNullOrEmpty(name)) return;
            string key = Key(name, setCode);
            if (memory.TryGetValue(key, out var tex)) { onReady(tex); return; }
            if (failed.Contains(key)) return;

            string path = FilePath(key);
            if (File.Exists(path))
            {
                tex = Load(File.ReadAllBytes(path));
                if (tex != null) { memory[key] = tex; onReady(tex); return; }
            }
            if (!waiting.TryGetValue(key, out var list))
            {
                waiting[key] = list = new List<Action<Texture2D>>();
                queue.Enqueue((key, name, setCode));
            }
            list.Add(onReady);
        }

        IEnumerator DownloadLoop()
        {
            var wait = new WaitForSecondsRealtime(SecondsBetweenRequests);
            while (true)
            {
                if (queue.Count == 0) { yield return null; continue; }
                var (key, name, set) = queue.Dequeue();
                byte[] bytes = null;
                // Forge's set code can differ from Scryfall's (e.g. very new sets); fall back to any printing.
                // Forge calls tokens "Plant Token" with the parent set code; Scryfall files them as "Plant" in set "t" + code.
                string lookup = name, lookupSet = set;
                if (name.EndsWith(" Token"))
                {
                    lookup = name.Substring(0, name.Length - " Token".Length);
                    if (!string.IsNullOrEmpty(set)) lookupSet = "t" + set;
                }
                foreach (string url in new[] { string.IsNullOrEmpty(lookupSet) ? null : Url(lookup, lookupSet), Url(lookup, null) })
                {
                    if (url == null) continue;
                    using (var req = UnityWebRequest.Get(url))
                    {
                        req.SetRequestHeader("User-Agent", UserAgent);
                        req.SetRequestHeader("Accept", "image/*");
                        yield return req.SendWebRequest();
                        yield return wait;
                        if (req.result == UnityWebRequest.Result.Success) { bytes = req.downloadHandler.data; break; }
                        if (req.responseCode != 404)
                        {
                            Debug.LogWarning($"[MTG Fabric] Card image {name}: {req.responseCode} {req.error}");
                            break;
                        }
                    }
                }
                Texture2D tex = bytes == null ? null : Load(bytes);
                if (tex == null) { failed.Add(key); waiting.Remove(key); continue; }
                File.WriteAllBytes(FilePath(key), bytes);
                memory[key] = tex;
                if (waiting.TryGetValue(key, out var callbacks))
                {
                    waiting.Remove(key);
                    foreach (var cb in callbacks) cb(tex);
                }
            }
        }

        static string Url(string name, string set)
        {
            string url = "https://api.scryfall.com/cards/named?format=image&version=normal&exact=" + UnityWebRequest.EscapeURL(name);
            if (!string.IsNullOrEmpty(set)) url += "&set=" + UnityWebRequest.EscapeURL(set.ToLowerInvariant());
            return url;
        }

        static Texture2D Load(byte[] bytes)
        {
            var tex = new Texture2D(2, 2, TextureFormat.RGB24, true);
            if (tex.LoadImage(bytes)) return tex;
            Destroy(tex);
            return null;
        }

        static string Key(string name, string set) => (set ?? "any").ToLowerInvariant() + "_" + name;

        string FilePath(string key)
        {
            foreach (char c in Path.GetInvalidFileNameChars()) key = key.Replace(c, '_');
            return Path.Combine(folder, key + ".jpg");
        }
    }
}
