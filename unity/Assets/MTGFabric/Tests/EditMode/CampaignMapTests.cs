using System.Collections.Generic;
using System.Linq;
using MTGFabric.Campaign;
using NUnit.Framework;

namespace MTGFabric.Tests
{
    public class CampaignMapTests
    {
        [Test]
        public void EveryNodeIsReachableAndLeadsToTheBoss()
        {
            for (int seed = 1; seed <= 200; seed++)
            {
                var map = MapGenerator.Generate(seed);
                var boss = map.nodes.Single(n => n.kind == MapNode.Kinds.Boss);
                // Reachable from the first row.
                var seen = new HashSet<int>(map.nodes.Where(n => n.row == 0).Select(n => n.id));
                var queue = new Queue<int>(seen);
                while (queue.Count > 0)
                    foreach (int next in map.Node(queue.Dequeue()).next)
                        if (seen.Add(next)) queue.Enqueue(next);
                Assert.AreEqual(map.nodes.Count, seen.Count, "seed " + seed + ": an unreachable node");
                // Every node but the boss goes somewhere, one row up.
                foreach (var n in map.nodes.Where(n => n != boss))
                {
                    Assert.IsNotEmpty(n.next, "seed " + seed + ": dead end at " + n.id);
                    Assert.IsTrue(n.next.All(id => map.Node(id).row == n.row + 1), "seed " + seed + ": a link skips a row");
                }
                Assert.IsTrue(map.nodes.Where(n => n.row == MapGenerator.Rows - 1).All(n => n.kind == MapNode.Kinds.Campfire));
            }
        }

        [Test]
        public void SameSeedSameMap()
        {
            string a = RunStore.ToJson(new RunState { map = MapGenerator.Generate(42) });
            string b = RunStore.ToJson(new RunState { map = MapGenerator.Generate(42) });
            Assert.AreEqual(a, b);
        }

        [Test]
        public void DeckFileReadsTheMainSection()
        {
            var cards = DeckFile.ParseMain(new[]
            {
                "[metadata]", "Name=Test", "[Main]", "2 Llanowar Elves|DOM|1", "18 Forest|GK1|2", "[Sideboard]", "1 Naturalize|M19",
            });
            Assert.AreEqual(20, cards.Count);
            Assert.AreEqual(2, cards.Count(c => c == "Llanowar Elves"));
            Assert.IsFalse(cards.Contains("Naturalize"));
        }
    }
}
