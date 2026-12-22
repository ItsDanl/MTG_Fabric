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

        /// <summary>The centres, in the order given. Null when the row is too full to line up.</summary>
        public static float[] Solve(IReadOnlyList<Place> row, float left, float right)
        {
            int n = row.Count;
            if (n == 0) return new float[0];
            var order = Enumerable.Range(0, n).OrderBy(i => row[i].Want).ToArray();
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
            for (int i = 0; i < rectChildren.Count && i < shift.Count; i++) rectChildren[i].anchoredPosition += shift[i];
        }
    }
}
