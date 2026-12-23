using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace MTGFabric.UI
{
    /// <summary>
    /// Where the creatures of one row stand during combat: blockers in front of the attacker they block, everyone else
    /// making just enough room. Pure numbers (one axis), so it can be tested without a table.
    /// </summary>
    public static class BattleLine
    {
        public struct Place
        {
            public float Want, Half; // wanted centre, half of the room it takes
            public bool Holds;       // a blocker: the others move, not it
        }

        /// <summary>
        /// Left to right: everyone by where they want to be, but no more bystanders between two blockers than fit
        /// there. The rest step around the outside, so the blockers can stand where they belong.
        /// </summary>
        static int[] Order(IReadOnlyList<Place> row, float left, float right)
        {
            var holders = Enumerable.Range(0, row.Count).Where(i => row[i].Holds).OrderBy(i => row[i].Want).ToList();
            var gaps = new List<int>[holders.Count + 1]; // bystanders before the first blocker, between them, after the last
            for (int g = 0; g < gaps.Length; g++) gaps[g] = new List<int>();
            foreach (int i in Enumerable.Range(0, row.Count).Where(i => !row[i].Holds).OrderBy(i => row[i].Want))
                gaps[holders.Count(h => row[h].Want <= row[i].Want)].Add(i);
            float Free(int g) =>
                (g == holders.Count ? right : row[holders[g]].Want - row[holders[g]].Half)
                - (g == 0 ? left : row[holders[g - 1]].Want + row[holders[g - 1]].Half)
                - gaps[g].Sum(i => 2 * row[i].Half);
            int last = holders.Count;
            for (int g = 1; g < last; g++)
                while (gaps[g].Count > 0 && Free(g) < 0)
                {
                    int first = gaps[g][0], end = gaps[g][gaps[g].Count - 1];
                    bool toLeft = Free(0) - 2 * row[first].Half >= 0 &&
                        (Free(last) - 2 * row[end].Half < 0 || row[first].Want - row[holders[0]].Want <= row[holders[last - 1]].Want - row[end].Want);
                    if (toLeft) { gaps[g].RemoveAt(0); gaps[0].Add(first); }
                    else { gaps[g].RemoveAt(gaps[g].Count - 1); gaps[last].Insert(0, end); }
                }
            var order = new List<int>(gaps[0]);
            for (int g = 1; g <= last; g++) { order.Add(holders[g - 1]); order.AddRange(gaps[g]); }
            return order.ToArray();
        }

        /// <summary>The centres, in the order given. Null when the row is too full to line up.</summary>
        public static float[] Solve(IReadOnlyList<Place> row, float left, float right)
        {
            int n = row.Count;
            if (n == 0) return new float[0];
            var order = Order(row, left, right);
            // Measured from its place in a packed row, each card only has to be no further left than the one before it:
            // the closest such line is the pooled average of whoever collides.
            var offset = new float[n];
            for (int k = 0; k < n; k++)
                offset[k] = k == 0 ? row[order[0]].Half : offset[k - 1] + row[order[k - 1]].Half + row[order[k]].Half;
            float room = right - left - offset[n - 1] - row[order[n - 1]].Half;
            if (room < 0) return null;
            var sum = new List<float>(); var weight = new List<float>(); var size = new List<int>();
            for (int k = 0; k < n; k++)
            {
                float w = row[order[k]].Holds ? 100 : 1;
                sum.Add((row[order[k]].Want - offset[k]) * w); weight.Add(w); size.Add(1);
                for (int b = sum.Count - 1; b > 0 && sum[b - 1] / weight[b - 1] > sum[b] / weight[b]; b--)
                {
                    sum[b - 1] += sum[b]; weight[b - 1] += weight[b]; size[b - 1] += size[b];
                    sum.RemoveAt(b); weight.RemoveAt(b); size.RemoveAt(b);
                }
            }
            var result = new float[n];
            for (int b = 0, k = 0; b < sum.Count; b++)
                for (int j = 0; j < size[b]; j++, k++)
                    result[order[k]] = Mathf.Clamp(sum[b] / weight[b], left, left + room) + offset[k];
            return result;
        }
    }

    /// <summary>The row's grid, with each slot moved by its place in the battle line. The slot itself moves, so the
    /// pointer, the arrows and the card's own slide all follow.</summary>
    public sealed class BattleGrid : GridLayoutGroup
    {
        readonly List<Vector2> shift = new List<Vector2>();
        /// <summary>One row whose cards stand as close as each allows (an upright card is narrower than its square slot); empty = plain grid.</summary>
        public readonly List<float> Widths = new List<float>();
        /// <summary>How far each of those cards lies over the one before it (a crowded row, held like a hand).</summary>
        public float Overlap;

        public void Clear()
        {
            if (shift.Count == 0) return;
            shift.Clear();
            SetDirty();
        }

        public void Shift(IEnumerable<Vector2> by)
        {
            shift.Clear();
            shift.AddRange(by);
            LayoutRebuilder.ForceRebuildLayoutImmediate(rectTransform);
        }

        public override void SetLayoutVertical()
        {
            base.SetLayoutVertical(); // places every slot afresh
            Pack();
            for (int i = 0; i < rectChildren.Count && i < shift.Count; i++) rectChildren[i].anchoredPosition += shift[i];
        }

        void Pack()
        {
            if (Widths.Count == 0 || rectChildren.Count < Widths.Count) return;
            float gap = spacing.x - Overlap, total = gap * (Widths.Count - 1);
            foreach (float w in Widths) total += w;
            float x = (rectTransform.rect.width - total) * ((int)childAlignment % 3) * 0.5f;
            bool fromRight = startCorner == Corner.UpperRight || startCorner == Corner.LowerRight;
            for (int k = 0; k < Widths.Count; k++)
            {
                int i = fromRight ? Widths.Count - 1 - k : k;
                SetChildAlongAxis(rectChildren[i], 0, x + (Widths[i] - cellSize.x) / 2, cellSize.x);
                x += Widths[i] + gap;
            }
        }
    }
}
