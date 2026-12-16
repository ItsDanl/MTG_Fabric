using System.Collections.Generic;
using TMPro;
using UnityEngine;

namespace MTGFabric.UI
{
    /// <summary>
    /// Sound effects by event ("hover", "hit"...). Each event plays a random clip from its set: your own files first
    /// (the <see cref="UserFolder"/>: drop .mp3 / .ogg / .wav files into the event's folder), else the built-in clips
    /// (original Table bank, then Resources/Audio/&lt;event&gt;). Settings › Sounds lists and previews events.
    /// </summary>
    public static class Sfx
    {
        // Independent sources keep a new click from changing a ringing cue's pitch.
        const int VoiceCount = SfxVoicePolicy.VoiceCount;
        static readonly AudioSource[] voices = new AudioSource[VoiceCount];
        static readonly string[] playing = new string[VoiceCount];
        static readonly string[] activeCues = new string[VoiceCount];
        static readonly float[] level = new float[VoiceCount];
        static readonly System.Random variation = new System.Random();
        static readonly Dictionary<string, int> lastTake = new Dictionary<string, int>();
        static readonly Dictionary<string, AudioClip[]> builtIn = new Dictionary<string, AudioClip[]>();
        static readonly Dictionary<string, AudioClip[]> custom = new Dictionary<string, AudioClip[]>();
        static readonly Dictionary<string, float> lastPlayed = new Dictionary<string, float>();
        static float volume = 0.35f;
        public static float Volume
        {
            get => volume;
            set
            {
                volume = Mathf.Clamp01(value);
                for (int i = 0; i < voices.Length; i++)
                    if (voices[i]) voices[i].volume = level[i] * volume;
            }
        }

        /// <summary>Every event the game plays, in the order Settings shows them: id, name, when it plays, loudness.</summary>
        public static readonly (string id, string name, string when, float gain)[] Events =
        {
            ("hover", "Hover", "Pointer over a card", 0.17f),
            ("click", "Click", "Buttons", 0.44f),
            ("select", "Select", "Choosing a card, attacker or blocker", 0.47f),
            ("target", "Target", "Selecting a target", 0.53f),
            ("open", "Open", "A choice or popup appears", 0.47f),
            ("draw", "Draw", "Drawing and dealing cards", 0.56f),
            ("play", "Play", "A card lands on the table; a vote", 0.69f),
            ("spell", "Cast", "A spell goes on the stack; the chosen encounter", 0.82f),
            ("trigger", "Trigger", "A triggered ability joins the stack", 0.56f),
            ("ability", "Activate", "An activated ability joins the stack", 0.64f),
            ("copy", "Copy", "A copy joins the stack", 0.54f),
            ("resolve", "Resolve", "A spell or ability resolves", 0.44f),
            ("counter", "Counter", "A spell or ability is countered", 0.79f),
            ("summon", "Summon", "A creature enters the battlefield", 0.77f),
            ("destroy", "Destroy", "A permanent is destroyed", 0.72f),
            ("turn", "Turn", "A new turn begins", 0.56f),
            ("tap", "Tap", "Tapping a permanent", 0.52f),
            ("untap", "Untap", "A permanent untaps", 0.36f),
            ("swing", "Swing", "A creature lunges in combat", 0.74f),
            ("hit", "Hit", "A swing connects", 0.97f),
            ("damage", "Damage", "Life or a creature takes damage", 0.72f),
            ("confirm", "Confirm", "A purchase or a done choice", 0.7f),
            ("error", "Error", "Something can't be done", 0.8f),
            ("win", "Victory", "Winning a game", 1f),
            ("lose", "Defeat", "Losing a game", 1f),
            ("coinflip", "Coin flip", "A coin is flicked into the air", 0.8f),
            ("coinland", "Coin lands", "A flipped coin lands", 0.9f),
            ("dice", "Dice roll", "Dice are rolled", 1f),
        };

        /// <summary>Where your own sounds go: "Sounds" next to the game (in the editor: next to the Unity project).</summary>
        public static string UserFolder => System.IO.Path.GetFullPath(System.IO.Path.Combine(Application.dataPath, "..", "Sounds"));

        static readonly string[] Extensions = { ".mp3", ".ogg", ".wav" };

        static float Gain(string name)
        {
            foreach (var e in Events) if (e.id == name) return e.gain;
            return 1f;
        }

        public static void Play(string name, float pitchJitter = 0.04f)
        {
            if (Volume <= 0) return;
            // The same sound many times in one moment (hovering along the hand, a board of hits) plays once.
            float now = Anim.Now;
            float gap = SfxVoicePolicy.MinGap(name);
            if (lastPlayed.TryGetValue(name, out float last) && now >= last && now - last < gap) return;
            if (!voices[0])
            {
                var go = new GameObject("Sfx");
                Object.DontDestroyOnLoad(go);
                for (int i = 0; i < voices.Length; i++)
                {
                    voices[i] = go.AddComponent<AudioSource>();
                    voices[i].playOnAwake = false;
                    voices[i].spatialBlend = 0;
                }
                if (Object.FindAnyObjectByType<AudioListener>() == null) go.AddComponent<AudioListener>();
                Reload();
            }
            for (int i = 0; i < voices.Length; i++)
                activeCues[i] = voices[i].isPlaying ? playing[i] : null;
            int slot = SfxVoicePolicy.Select(name, activeCues, out int others);
            if (slot < 0) return;
            var takes = Clips(name);
            if (takes.Length == 0) return;
            int take = variation.Next(takes.Length);
            if (takes.Length > 1 && lastTake.TryGetValue(name, out int previous) && previous == take)
                take = (take + 1 + variation.Next(takes.Length - 1)) % takes.Length;
            lastTake[name] = take;
            lastPlayed[name] = now;
            playing[slot] = name;
            level[slot] = Gain(name) / Mathf.Sqrt(1 + others * SfxVoicePolicy.Crowding(name));
            var source = voices[slot];
            if (activeCues[slot] != null) source.Stop(); // only a more important cue may replace it
            source.volume = Volume * level[slot];
            source.pitch = 1f + ((float)variation.NextDouble() * 2 - 1) * pitchJitter;
            source.clip = takes[take];
            source.Play();
        }

        /// <summary>The clips an event plays now: yours if you added any, else the built-in ones.</summary>
        public static AudioClip[] Clips(string name)
        {
            if (custom.TryGetValue(name, out var mine) && mine.Length > 0) return mine;
            return Stock(name);
        }

        /// <summary>How many of your own files an event has (Settings shows "Yours" or "Built-in").</summary>
        public static int CustomCount(string name) => custom.TryGetValue(name, out var c) ? c.Length : 0;
        public static int BuiltInCount(string name) => Stock(name).Length;

        static AudioClip[] Stock(string name)
        {
            if (builtIn.TryGetValue(name, out var cached)) return cached;
            var clips = new List<AudioClip>();
            for (int i = 0; ; i++)
            {
                var clip = Resources.Load<AudioClip>("Audio/Table/" + name + "-" + i);
                if (!clip) break;
                clips.Add(clip);
            }
            return builtIn[name] = clips.Count != 0 ? clips.ToArray() : Resources.LoadAll<AudioClip>("Audio/" + name);
        }

        /// <summary>Called when your sounds finished (re)loading.</summary>
        public static event System.Action Reloaded;

        /// <summary>
        /// Makes the folder (one subfolder per event, and a README), then loads every sound file in it, in the
        /// background. A file directly in the folder named after an event ("hit.mp3", "hit 2.mp3") counts too.
        /// </summary>
        public static void Reload()
        {
            string root = UserFolder;
            try
            {
                System.IO.Directory.CreateDirectory(root);
                foreach (var e in Events) System.IO.Directory.CreateDirectory(System.IO.Path.Combine(root, e.id));
                string readme = System.IO.Path.Combine(root, "README.txt");
                if (!System.IO.File.Exists(readme))
                    System.IO.File.WriteAllText(readme,
                        "MTG Fabric sounds\r\n\r\nDrop .mp3, .ogg or .wav files into a folder to replace that sound.\r\n" +
                        "Several files in one folder: the game picks one at random each time.\r\n" +
                        "Then press Reload in Settings > Sounds (or restart the game). Empty folder = the built-in sound.\r\n\r\n" +
                        string.Join("\r\n", System.Linq.Enumerable.Select(Events, e => e.id.PadRight(8) + e.when)));
            }
            catch (System.Exception ex) { Debug.LogWarning("[MTG Fabric] Sounds folder: " + ex.Message); return; }
            Loader.Run(root);
        }

        /// <summary>Loads the files with UnityWebRequest (mp3 / ogg / wav) on a hidden object.</summary>
        sealed class Loader : MonoBehaviour
        {
            static Loader instance;

            public static void Run(string root)
            {
                if (instance == null)
                {
                    var go = new GameObject("Sfx Loader");
                    Object.DontDestroyOnLoad(go);
                    instance = go.AddComponent<Loader>();
                }
                instance.StopAllCoroutines();
                instance.StartCoroutine(instance.Load(root));
            }

            System.Collections.IEnumerator Load(string root)
            {
                var found = new Dictionary<string, List<AudioClip>>();
                foreach (var e in Events)
                {
                    var files = new List<string>();
                    string dir = System.IO.Path.Combine(root, e.id);
                    if (System.IO.Directory.Exists(dir)) files.AddRange(System.IO.Directory.GetFiles(dir));
                    foreach (string f in System.IO.Directory.GetFiles(root))
                    {
                        string stem = System.IO.Path.GetFileNameWithoutExtension(f).ToLowerInvariant();
                        if (stem == e.id || stem.StartsWith(e.id + " ") || stem.StartsWith(e.id + "_") || stem.StartsWith(e.id + "-")) files.Add(f);
                    }
                    var clips = new List<AudioClip>();
                    foreach (string f in files)
                    {
                        string ext = System.IO.Path.GetExtension(f).ToLowerInvariant();
                        if (System.Array.IndexOf(Extensions, ext) < 0) continue;
                        var type = ext == ".mp3" ? AudioType.MPEG : ext == ".ogg" ? AudioType.OGGVORBIS : AudioType.WAV;
                        using (var req = UnityEngine.Networking.UnityWebRequestMultimedia.GetAudioClip(new System.Uri(f).AbsoluteUri, type))
                        {
                            ((UnityEngine.Networking.DownloadHandlerAudioClip)req.downloadHandler).streamAudio = false;
                            yield return req.SendWebRequest();
                            if (req.result != UnityEngine.Networking.UnityWebRequest.Result.Success)
                            {
                                Debug.LogWarning("[MTG Fabric] Sound " + f + ": " + req.error);
                                continue;
                            }
                            var clip = UnityEngine.Networking.DownloadHandlerAudioClip.GetContent(req);
                            if (clip != null) { clip.name = System.IO.Path.GetFileName(f); clips.Add(clip); }
                        }
                    }
                    found[e.id] = clips;
                }
                custom.Clear();
                foreach (var kv in found) custom[kv.Key] = kv.Value.ToArray();
                Reloaded?.Invoke();
            }
        }

        /// <summary>Opens your sounds folder in Explorer (Finder on a Mac).</summary>
        public static void OpenFolder()
        {
            System.IO.Directory.CreateDirectory(UserFolder);
            Application.OpenURL(new System.Uri(UserFolder).AbsoluteUri);
        }
    }

    /// <summary>A soft breathing glow (keyword effects).</summary>
    public sealed class Pulse : MonoBehaviour
    {
        UnityEngine.UI.Image image;
        float baseAlpha, phase;

        void Start()
        {
            image = GetComponent<UnityEngine.UI.Image>();
            baseAlpha = image.color.a;
            phase = Random.value * 6f;
        }

        void Update()
        {
            var c = image.color;
            c.a = Anim.Reduced ? baseAlpha * 0.8f : baseAlpha * (0.65f + 0.35f * Mathf.Sin(Anim.Now * 2.2f + phase));
            image.color = c;
        }
    }

    /// <summary>Fades a UI element out and removes it (turn banner).</summary>
    /// <summary>Fades the object out where it is (keeping its size) and removes it.</summary>
    public sealed class FadeAway : MonoBehaviour
    {
        public float Duration = 0.25f;
        float age;
        CanvasGroup group;

        void Start() => group = Ui.GetOrAdd<CanvasGroup>(gameObject);

        void Update()
        {
            age += Anim.Dt;
            if (group != null) group.alpha = 1f - Mathf.Clamp01(age / Duration);
            if (age >= Duration) Destroy(gameObject);
        }
    }

    public sealed class FadeOut : MonoBehaviour
    {
        public float Duration = 1f;
        float age;
        CanvasGroup group;

        void Start() => group = Ui.GetOrAdd<CanvasGroup>(gameObject);

        void Update()
        {
            age += Anim.Dt;
            float t = age / Duration;
            if (group != null) group.alpha = t < 0.6f ? 1 : 1 - (t - 0.6f) / 0.4f;
            transform.localScale = Vector3.one * (1 + 0.04f * t);
            if (t >= 1) Destroy(gameObject);
        }
    }

    /// <summary>A number that floats up and fades (life lost or gained).</summary>
    public sealed class FloatingNumber : MonoBehaviour
    {
        float age;
        TextMeshProUGUI text;
        Vector3 start;
        float risePixels = 46f;
        bool stationary;
        System.Collections.Generic.List<TextMeshProUGUI> rims;

        public static FloatingNumber Spawn(RectTransform layer, Vector3 worldPosition, int delta, float size = 34, float risePixels = 46f) =>
            Spawn(layer, worldPosition, (delta > 0 ? "+" : "") + delta, delta < 0, size, risePixels);

        /// <summary>Any short change, e.g. "+2/+2" on a creature: red-edged when <paramref name="bad"/>, else green.</summary>
        public static FloatingNumber Spawn(RectTransform layer, Vector3 worldPosition, string label, bool bad, float size = 34, float risePixels = 46f)
        {
            int delta = bad ? -1 : 1;
            // A bright face with a thick coloured edge (red for damage, green for gain): reads on any card or felt.
            var t = Ui.Text(layer, label, size, delta < 0 ? new Color(1f, 0.93f, 0.88f) : new Color(0.92f, 1f, 0.92f), TextAlignmentOptions.Center, "Life change");
            t.fontStyle = FontStyles.Bold;
            // Room for the whole number at any size (a box shorter than the line hid big numbers completely).
            t.rectTransform.sizeDelta = new Vector2(size * 4f, size * 1.6f);
            t.textWrappingMode = TextWrappingModes.NoWrap;
            t.overflowMode = TextOverflowModes.Overflow;
            t.transform.position = worldPosition;
            t.raycastTarget = false;
            // A dark edge so it reads on any card or felt.
            t.outlineWidth = 0.3f;
            t.outlineColor = delta < 0 ? new Color32(150, 16, 12, 255) : new Color32(20, 110, 40, 255);
            // Over every card, orb and flight: a number is never hidden behind what it is about.
            var c = t.gameObject.AddComponent<Canvas>();
            c.overrideSorting = true;
            c.sortingOrder = 45;
            // A nested canvas starts with no extra shader channels; TextMesh Pro needs these or it draws nothing.
            c.additionalShaderChannels = AdditionalCanvasShaderChannels.TexCoord1 | AdditionalCanvasShaderChannels.Normal | AdditionalCanvasShaderChannels.Tangent;
            // A thick coloured rim: copies of the number in the rim colour, offset all around, behind it (the
            // font's own outline is thin at runtime).
            var rims = new System.Collections.Generic.List<TextMeshProUGUI>();
            Color rim = delta < 0 ? new Color(0.62f, 0.05f, 0.04f, 1f) : new Color(0.08f, 0.45f, 0.16f, 1f);
            float r = Mathf.Max(3f, size * 0.06f);
            for (int i = 0; i < 8; i++)
            {
                float ang = i * Mathf.PI / 4f;
                var c2 = Ui.Text(t.transform, t.text, size, rim, TextAlignmentOptions.Center, "Rim");
                c2.fontStyle = FontStyles.Bold;
                c2.textWrappingMode = TextWrappingModes.NoWrap;
                c2.overflowMode = TextOverflowModes.Overflow;
                c2.raycastTarget = false;
                c2.rectTransform.sizeDelta = t.rectTransform.sizeDelta;
                c2.rectTransform.anchoredPosition = new Vector2(Mathf.Cos(ang), Mathf.Sin(ang)) * r;
                rims.Add(c2);
            }
            // (children draw over their parent: the number itself is the last child, the parent draws rim too)
            var face = Ui.Text(t.transform, t.text, size, t.color, TextAlignmentOptions.Center, "Face");
            face.fontStyle = FontStyles.Bold;
            face.textWrappingMode = TextWrappingModes.NoWrap;
            face.overflowMode = TextOverflowModes.Overflow;
            face.raycastTarget = false;
            face.rectTransform.sizeDelta = t.rectTransform.sizeDelta;
            face.rectTransform.anchoredPosition = Vector2.zero;
            rims.Add(face);
            t.color = rim;
            var f = t.gameObject.AddComponent<FloatingNumber>();
            f.rims = rims;
            f.text = t;
            f.start = worldPosition;
            f.risePixels = risePixels;
            f.Update();
            return f;
        }

        /// <summary>How long it shows, in seconds (shorter for a volley of blows or a number on a dying card).</summary>
        public float Life = 1.1f;

        public FloatingNumber Lasting(float seconds) { Life = Mathf.Max(0.3f, seconds); return this; }

        /// <summary>The number changes in place (a run of gains or losses counting up: +1, +2, +3...) and pops
        /// again from where it is now, instead of a new number piling over the old one.</summary>
        public void Retext(string label)
        {
            if (this == null) return;
            text.text = label;
            if (rims != null) foreach (var rr in rims) if (rr != null) rr.text = label;
            if (!stationary) start = transform.position - Vector3.up * risePixels * 0.25f * transform.lossyScale.y;
            age = 0;
        }

        /// <summary>Goes at once (quick shrink and fade): a newer number takes its place.</summary>
        public void Dismiss() { if (this != null) Destroy(gameObject); } // a hard cut: two numbers never overlap

        Transform follow;
        Vector3 followStart, lastFollow;
        float leaveAge = -1;

        /// <summary>The number belongs to this card's picture: once it moves off (to a graveyard...) or is gone, the
        /// number goes quickly, so it never floats over empty felt or a neighbour.</summary>
        public void Follow(Transform card)
        {
            follow = card;
            if (card != null) { followStart = card.position; lastFollow = card.position; }
        }

        void Update()
        {
            age += Anim.Dt;
            // Keep the number at its current visible anchor. Toggling back cannot replay a partly shown rise.
            stationary |= Anim.Reduced;
            if (stationary) transform.localScale = Vector3.one;
            else
            {
                // Punches in big (the hit), settles, rises gently and fades out: 1.1 s in all.
                float pop = Anim.OutBack(Mathf.Clamp01(age / 0.16f), 2.2f);
                transform.localScale = Vector3.one * Mathf.Lerp(1.8f, 1f, pop);
                float rise = Anim.OutCubic(Mathf.Clamp01(age / Life));
                transform.position = start + Vector3.up * risePixels * rise * transform.lossyScale.y;
            }
            text.alpha = age < Life * 0.64f ? 1f : 1f - (age - Life * 0.64f) / (Life * 0.36f);
            if (leaveAge < 0 && age > 0.05f && (follow == null && followStart != Vector3.zero || follow != null && (follow.position - followStart).magnitude > 30f * Mathf.Max(0.01f, transform.lossyScale.x)))
                leaveAge = 0;
            if (!stationary && follow != null && leaveAge >= 0)
            {
                // Goes along with its card for the moment it takes to fade (never left behind on the felt).
                start += follow.position - lastFollow;
                transform.position += follow.position - lastFollow;
            }
            if (follow != null) lastFollow = follow.position;
            if (leaveAge >= 0)
            {
                leaveAge += Anim.Dt;
                text.alpha = Mathf.Min(text.alpha, 1f - leaveAge / 0.09f);
                if (!stationary) transform.localScale *= 1f - 0.3f * leaveAge / 0.09f;
                if (leaveAge >= 0.09f) { Destroy(gameObject); return; }
            }
            if (rims != null) foreach (var rr in rims) if (rr != null) rr.alpha = text.alpha;
            if (age > Life) Destroy(gameObject);
        }
    }

    /// <summary>Keeps this rect over another one (same parent), grown by <see cref="Padding"/> on each side.</summary>
    public sealed class FollowRect : MonoBehaviour
    {
        public RectTransform Target;
        public Vector2 Padding, Offset;

        void LateUpdate()
        {
            if (Target == null) return;
            var rt = (RectTransform)transform;
            rt.anchorMin = Target.anchorMin;
            rt.anchorMax = Target.anchorMax;
            rt.pivot = Target.pivot;
            rt.anchoredPosition = Target.anchoredPosition + Offset;
            rt.sizeDelta = Target.sizeDelta + Padding * 2;
        }
    }

}
