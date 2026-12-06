using System;
using System.Collections.Generic;
using System.Linq;

namespace MTGFabric.Campaign
{
    /// <summary>
    /// One act's branching map, Slay the Spire-style: rows of 2-4 nodes, each linked to 1-2 nodes in the next row,
    /// a campfire row before the boss, the boss alone at the top. The same seed gives the same map.
    /// </summary>
    public static class MapGenerator
    {
        public const int Rows = 12; // + the boss row

        public static RunMap Generate(int seed)
        {
            var rng = new Random(seed);
            var map = new RunMap { rows = Rows + 1 };
            var rows = new List<List<MapNode>>();
            int id = 1;
            for (int r = 0; r < Rows; r++)
            {
                int width = r == 0 ? 3 : rng.Next(2, 5);
                var row = new List<MapNode>();
                for (int c = 0; c < width; c++) row.Add(new MapNode { id = id++, row = r, col = c, kind = Kind(r, rng) });
                rows.Add(row);
            }
            rows.Add(new List<MapNode> { new MapNode { id = id++, row = Rows, col = 0, kind = MapNode.Kinds.Boss } });

            // Links: each node goes to the nearest node(s) above it (by relative position), and every node above
            // gets at least one way in. Paths never cross because links only go to neighbouring positions.
            for (int r = 0; r < Rows; r++)
            {
                var here = rows[r];
                var above = rows[r + 1];
                foreach (var n in here)
                {
                    int target = Nearest(n.col, here.Count, above.Count);
                    n.next.Add(above[target].id);
                    int side = target + (rng.Next(2) == 0 ? -1 : 1);
                    if (above.Count > 1 && side >= 0 && side < above.Count && rng.NextDouble() < 0.45 &&
                        !Crosses(here, above, n, side)) n.next.Add(above[side].id);
                }
                foreach (var a in above.Where(a => here.All(n => !n.next.Contains(a.id))))
                {
                    var from = here.OrderBy(n => Math.Abs(Pos(n.col, here.Count) - Pos(a.col, above.Count))).First();
                    from.next.Add(a.id);
                }
                foreach (var n in here) n.next = n.next.Distinct().OrderBy(x => x).ToList();
            }
            map.nodes = rows.SelectMany(r => r).ToList();
            return map;
        }

        static string Kind(int row, Random rng)
        {
            if (row == 0) return MapNode.Kinds.Battle;
            if (row == Rows - 1) return MapNode.Kinds.Campfire;          // rest before the boss
            if (row == Rows / 2) return MapNode.Kinds.Treasure;          // a guaranteed treasure halfway
            double x = rng.NextDouble();
            if (row >= 4 && x < 0.14) return MapNode.Kinds.Elite;
            x = rng.NextDouble();
            // No shop nodes: every won fight ends in the shop.
            if (x < 0.52) return MapNode.Kinds.Battle;
            if (x < 0.76) return MapNode.Kinds.Event;
            if (x < 0.90 && row >= 3) return MapNode.Kinds.Campfire;
            return MapNode.Kinds.Treasure;
        }

        static double Pos(int col, int count) => count <= 1 ? 0.5 : (double)col / (count - 1);

        static int Nearest(int col, int count, int aboveCount) =>
            (int)Math.Round(Pos(col, count) * (aboveCount - 1));

        /// <summary>Would a link from n to above[side] cross an existing link from a neighbour?</summary>
        static bool Crosses(List<MapNode> here, List<MapNode> above, MapNode n, int side)
        {
            foreach (var other in here.Where(o => o != n))
                foreach (int t in other.next)
                {
                    int tc = above.First(a => a.id == t).col;
                    if ((other.col < n.col && tc > side) || (other.col > n.col && tc < side)) return true;
                }
            return false;
        }
    }
}
