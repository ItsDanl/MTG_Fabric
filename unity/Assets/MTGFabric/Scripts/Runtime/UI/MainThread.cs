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
        }
    }
}
