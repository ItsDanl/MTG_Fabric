using System;
using System.Collections.Concurrent;
using UnityEngine;

namespace MTGFabric.UI
{
    /// <summary>Runs callbacks from background threads (e.g. a finished Forge tool) on Unity's main thread.</summary>
    public sealed class MainThread : MonoBehaviour
    {
        static readonly ConcurrentQueue<Action> queue = new ConcurrentQueue<Action>();
        static MainThread instance;

        public static void Post(Action action)
        {
            queue.Enqueue(action);
        }

        static readonly System.Collections.Generic.List<(float due, Action action)> later = new System.Collections.Generic.List<(float, Action)>();

        /// <summary>Runs an action on the main thread after a delay (real time), e.g. a search once typing pauses.</summary>
        public static void After(float seconds, Action action) => Post(() => later.Add((Time.unscaledTime + seconds, action)));

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Create()
        {
            if (instance != null) return;
            var go = new GameObject("Main Thread");
            DontDestroyOnLoad(go);
            instance = go.AddComponent<MainThread>();
        }

        void Update()
        {
            while (queue.TryDequeue(out var a))
            {
                try { a(); }
                catch (Exception e) { Debug.LogException(e); }
            }
            for (int i = later.Count - 1; i >= 0; i--)
            {
                if (later[i].due > Time.unscaledTime) continue;
                var due = later[i].action;
                later.RemoveAt(i);
                try { due(); }
                catch (Exception e) { Debug.LogException(e); }
            }
        }
    }
}
