using System;
using System.Collections.Generic;
using MTGFabric.Protocol;
using UnityEngine;

namespace MTGFabric.UI
{
    /// <summary>
    /// Keeps one widget per card id across the whole table, so a card is the same object wherever it goes.
    /// Each refresh: <see cref="Begin"/> remembers where every card is drawn; <see cref="Get"/> hands out (and moves)
    /// widgets; <see cref="End"/> lays out, slides moved cards from their old position, flies cards that left the
    /// table to where they went, and brings new cards in from where they came from.
    /// </summary>
    public sealed class CardPool
    {
        readonly Dictionary<int, CardWidget> live = new Dictionary<int, CardWidget>();
        readonly Dictionary<int, Vector3> before = new Dictionary<int, Vector3>();
        readonly HashSet<int> used = new HashSet<int>();
        readonly RectTransform fxLayer;
        readonly Action<CardState> onHover, onClick;

        public CardPool(RectTransform fxLayer, Action<CardState> onHover, Action<CardState> onClick)
        {
            this.fxLayer = fxLayer;
            this.onHover = onHover;
            this.onClick = onClick;
        }

        public CardWidget Find(int id) => live.TryGetValue(id, out var w) ? w : null;

        public void Begin()
        {
            before.Clear();
            used.Clear();
            foreach (var kv in live)
                if (kv.Value != null) before[kv.Key] = kv.Value.Motion.position;
        }

        /// <summary>The widget for this card, placed at the end of <paramref name="parent"/>.</summary>
        public CardWidget Get(int id, Transform parent)
        {
            used.Add(id);
            if (!live.TryGetValue(id, out var w) || w == null)
                live[id] = w = CardWidget.CreateEmpty(parent, id, onHover, onClick);
            if (w.transform.parent != parent) w.transform.SetParent(parent, false);
            w.transform.SetAsLastSibling();
            w.gameObject.SetActive(true);
            return w;
        }

        /// <param name="exitTarget">Where a card that left the table went (e.g. its owner's graveyard button), or null.</param>
        /// <param name="entrySource">Where a newly shown card comes from (e.g. its owner's library), or null.</param>
        public void End(Func<int, RectTransform> exitTarget, Func<int, RectTransform> entrySource, Action<int> moved = null)
        {
            Canvas.ForceUpdateCanvases(); // lay out first, then compare positions
            var gone = new List<int>();
            foreach (var kv in live)
            {
                var w = kv.Value;
                if (w == null) { gone.Add(kv.Key); continue; }
                if (!used.Contains(kv.Key))
                {
                    Fly(w, exitTarget(kv.Key));
                    gone.Add(kv.Key);
                    continue;
                }
                if (before.TryGetValue(kv.Key, out var old))
                {
                    if ((w.transform.position - old).sqrMagnitude > 1f)
                    {
                        w.SlideFrom(old);
                        moved?.Invoke(kv.Key);
                    }
                }
                else
                {
                    var from = entrySource(kv.Key);
                    if (from != null) w.SlideFrom(from.TransformPoint(from.rect.center));
                }
            }
            foreach (int id in gone) live.Remove(id);
        }

        /// <summary>Detaches the card's visuals and lets them fly to the target and fade out.</summary>
        void Fly(CardWidget w, RectTransform target)
        {
            var visual = w.Motion;
            if (target != null && visual.childCount > 0)
            {
                visual.SetParent(fxLayer, true);
                var ghost = visual.gameObject.AddComponent<FlyingCard>();
                ghost.Target = target.TransformPoint(target.rect.center);
            }
            UnityEngine.Object.Destroy(w.gameObject);
        }

        public void Clear()
        {
            foreach (var w in live.Values) if (w != null) UnityEngine.Object.Destroy(w.gameObject);
            live.Clear();
        }
    }

    /// <summary>Visual-only copy of a card on its way off the table: moves to the target, shrinks and fades.</summary>
    public sealed class FlyingCard : MonoBehaviour
    {
        public Vector3 Target;
        CanvasGroup group;
        float age;
        const float Duration = 0.6f;

        void Start()
        {
            group = Ui.GetOrAdd<CanvasGroup>(gameObject); // a dimmed hand card already has one
            group.blocksRaycasts = false;
        }

        void Update()
        {
            age += Time.unscaledDeltaTime;
            float t = Mathf.Clamp01(age / Duration);
            transform.position = Vector3.Lerp(transform.position, Target, 1f - Mathf.Exp(-8f * Time.unscaledDeltaTime));
            transform.localScale = Vector3.one * Mathf.Lerp(1f, 0.4f, t);
            if (group != null) group.alpha = 1f - t * t;
            if (t >= 1f) Destroy(gameObject);
        }
    }
}
