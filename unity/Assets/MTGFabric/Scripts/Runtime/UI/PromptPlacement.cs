using System.Collections.Generic;
using UnityEngine;

namespace MTGFabric.UI
{
    /// <summary>
    /// Where the table's instruction panel goes (every prompt: targets, payments, choices, notes). Pure geometry in
    /// the table's units. Hard zones (phase strip, hand, stack rail, buttons) are never covered; soft zones (the
    /// legal targets) are avoided whenever any slot allows it. The panel only moves, never the board.
    /// </summary>
    public static class PromptPlacement
    {
        public const float Gap = 8, Step = 16;

        public static bool Clear(Rect r, IReadOnlyList<Rect> zones)
        {
            foreach (var z in zones) if (z.width > 0 && z.height > 0 && r.Overlaps(Grow(z, Gap - 0.01f))) return false;
            return true;
        }

        /// <summary>
        /// The cheapest slot that fits inside the view and clears every zone, cost being the distance from
        /// <paramref name="home"/> (the panel's top centre), with moving up (over the opponents) costing
        /// <see cref="UpCost"/> times as much as moving sideways or down (your side of the table). Without such a
        /// slot: the cheapest one clear of the hard zones that hides the least of the soft ones. Among clear slots, one
        /// that also covers nothing in <paramref name="avoid"/> (other cards, portraits) is taken unless it is more
        /// than <see cref="AvoidBudget"/> further away. <paramref name="keep"/>,
        /// the slot used for the same prompt a moment ago, wins while it stays clear, so the panel doesn't wander as
        /// the board redraws.
        /// </summary>
        public static Rect Place(Rect view, Vector2 size, Vector2 home, IReadOnlyList<Rect> hard,
            IReadOnlyList<Rect> soft, Rect? keep = null, IReadOnlyList<Rect> avoid = null) =>
            Place(view, size, home, hard, soft, keep, avoid, out _);

        /// <summary>As above; <paramref name="clear"/> says whether the slot hides no target at all.</summary>
        public static Rect Place(Rect view, Vector2 size, Vector2 home, IReadOnlyList<Rect> hard,
            IReadOnlyList<Rect> soft, Rect? keep, IReadOnlyList<Rect> avoid, out bool clear)
        {
            clear = true;
            Rect inside = Rect.MinMaxRect(view.xMin + Gap, view.yMin + Gap, view.xMax - Gap, view.yMax - Gap);
            if (keep is Rect kept && kept.size == size && Contains(inside, kept) && Clear(kept, hard) && Clear(kept, soft)
                && (avoid == null || Clear(kept, avoid)))
                return kept;

            float x0 = inside.xMin + size.x / 2, x1 = inside.xMax - size.x / 2;
            float y0 = inside.yMin + size.y, y1 = inside.yMax;
            if (x0 > x1 || y0 > y1) { clear = false; return SlotAt(home, size); }
            home = new Vector2(Mathf.Clamp(home.x, x0, x1), Mathf.Clamp(home.y, y0, y1));
            Candidates.Clear();
            for (float y = home.y; y <= y1; y += Step) Columns(y);
            for (float y = home.y - Step; y >= y0; y -= Step) Columns(y);
            Candidates.Sort((a, b) => a.cost.CompareTo(b.cost));

            Rect best = SlotAt(home, size);
            float bestHidden = float.MaxValue, clearCost = -1;
            Rect clearSlot = default;
            foreach (var (top, cost) in Candidates)
            {
                if (clearCost >= 0 && cost > clearCost + AvoidBudget) break;
                var slot = SlotAt(top, size);
                if (!Clear(slot, hard)) continue;
                float hidden = Hidden(slot, soft);
                if (hidden == 0)
                {
                    if (avoid == null || Clear(slot, avoid)) return slot; // the cheapest slot over nothing at all
                    if (clearCost < 0) { clearSlot = slot; clearCost = cost; } // the cheapest over no target
                    continue;
                }
                if (clearCost < 0 && hidden < bestHidden) { best = slot; bestHidden = hidden; }
            }
            clear = clearCost >= 0;
            return clear ? clearSlot : best;

            void Columns(float y)
            {
                float up = Mathf.Max(0, y - home.y) * UpCost, down = Mathf.Max(0, home.y - y);
                for (float x = home.x; x <= x1; x += Step) Candidates.Add((new Vector2(x, y), x - home.x + up + down));
                for (float x = home.x - Step; x >= x0; x -= Step) Candidates.Add((new Vector2(x, y), home.x - x + up + down));
            }
        }

        /// <summary>
        /// The fallback when no slot shows every target: a compact line in <paramref name="space"/>, space the table
        /// keeps free of cards and portraits (the seam beside the phase strip), left-aligned and centred on it. False
        /// if it doesn't fit there or something shown there would be covered.
        /// </summary>
        public static bool Reserve(Rect space, Vector2 size, IReadOnlyList<Rect> hard, IReadOnlyList<Rect> soft, out Rect slot)
        {
            slot = new Rect(space.xMin, space.center.y - size.y / 2, Mathf.Min(size.x, space.width), size.y);
            if (space.width <= 0 || size.y > space.height) return false;
            foreach (var zones in new[] { hard, soft })
                foreach (var z in zones) if (z.width > 0 && z.height > 0 && slot.Overlaps(z)) return false;
            return true;
        }

        /// <summary>Moving the panel up over the opponents' boards costs this much more than sideways or down.</summary>
        public const float UpCost = 3;
        /// <summary>How much further (in cost) a slot over no card at all may be than one over only non-targets.</summary>
        public const float AvoidBudget = 480;
        static readonly List<(Vector2 top, float cost)> Candidates = new List<(Vector2, float)>();

        /// <summary>The panel with its top centre at <paramref name="top"/>.</summary>
        public static Rect SlotAt(Vector2 top, Vector2 size) => new Rect(top.x - size.x / 2, top.y - size.y, size.x, size.y);

        public static Rect Grow(Rect r, float by) => Rect.MinMaxRect(r.xMin - by, r.yMin - by, r.xMax + by, r.yMax + by);

        static bool Contains(Rect outer, Rect inner) =>
            inner.xMin >= outer.xMin && inner.xMax <= outer.xMax && inner.yMin >= outer.yMin && inner.yMax <= outer.yMax;

        static float Hidden(Rect slot, IReadOnlyList<Rect> zones)
        {
            float area = 0;
            foreach (var z in zones)
            {
                var g = Grow(z, Gap);
                float w = Mathf.Min(slot.xMax, g.xMax) - Mathf.Max(slot.xMin, g.xMin);
                float h = Mathf.Min(slot.yMax, g.yMax) - Mathf.Max(slot.yMin, g.yMin);
                if (w > 0 && h > 0) area += w * h;
            }
            return area;
        }
    }
}
