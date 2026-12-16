using System;
using System.Collections.Generic;
using System.Linq;
using MTGFabric.Engine;
using MTGFabric.Game;
using MTGFabric.Protocol;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

namespace MTGFabric.Tests
{
    /// <summary>Model side of the Living Stack workload; no rendering, game process or socket.</summary>
    public class LivingStackStressTests
    {
        // Sparse, deliberately unsorted IDs: neither the text nor the display index identifies a trigger.
        const int Count = 100;
        static readonly int[] Ids = Enumerable.Range(0, Count).Select(i => 1001 + 11 * (37 * i % Count)).ToArray();
        static int Bottom => Ids[Count - 1];

        static ServerMessage Parse(object payload)
        {
            string line = JsonConvert.SerializeObject(payload);
            var message = ProtocolParser.Parse(line);
            if (message is StateMessage state) state.Line = line; // as in ForgeConnection
            return message;
        }

        static StateMessage Snapshot(int priorityPlayerId, int skip = 0)
        {
            var stack = Ids.Select((id, i) => new
            {
                id, kind = "trigger", text = "Repeated trigger",
                targetStackIds = i < 2 ? new[] { Bottom } : Array.Empty<int>()
            }).Skip(skip);
            return (StateMessage)Parse(new { type = "state", priorityPlayerId, stack });
        }

        [Test]
        public void HundredTriggersRemainIndividuallyAddressableByTheProtocol()
        {
            var state = Snapshot(0);
            var selection = (SelectionMessage)Parse(new
            {
                type = "selection", selectableStackIds = Ids.Reverse(), chosenStackIds = new[] { Bottom }
            });
            CollectionAssert.AreEqual(Ids, state.stack.Select(item => item.id));
            CollectionAssert.AreEqual(Ids.Reverse(), selection.selectableStackIds);
            Assert.AreEqual(Bottom, selection.chosenStackIds.Single());
            CollectionAssert.AreEqual(new[] { Bottom }, state.stack[0].targetStackIds);

            // The selectable list need not be in pile order. A click must encode the ID, not the row.
            foreach (var item in state.stack)
            {
                Assert.AreEqual("TRIGGERED", StackText.TypeLabel(item));
                var action = JObject.Parse(ProtocolParser.SelectStackItem(item.id));
                Assert.AreEqual("action", (string)action["type"]);
                Assert.AreEqual("selectStackItem", (string)action["action"]);
                Assert.AreEqual(item.id, (int)action["stackId"]);
            }
        }

        [Test]
        public void HundredTriggersKeepTheirTargetsAndOutcomesAcrossPacedSnapshots()
        {
            using (var pipe = new ForgeConnection())
            {
                var game = new GameSession(pipe);
                var effects = new List<int>();
                game.Fx += fx => effects.Add(fx.stackId);
                void Verdict(int stackId, string outcome) =>
                    pipe.Incoming.Enqueue(Parse(new { type = "fx", fx = "stack", stackId, outcome }));

                // A priority change is a separate state, even with exactly the same pile.
                pipe.Incoming.Enqueue(Snapshot(0));
                pipe.Incoming.Enqueue(Snapshot(1));
                game.Pump();
                Assert.AreEqual(0, game.State.priorityPlayerId);
                for (int i = 0; i < Count; i++)
                    Assert.AreSame(game.State.stack[i], game.StackItem(Ids[i]), "Lookup at position " + i);
                game.Pump();
                Assert.AreEqual(1, game.State.priorityPlayerId);
                Assert.AreEqual(Count, game.History.Count);

                // A countered top trigger leaves. The next still targets the same deep object.
                Verdict(Ids[0], "countered");
                pipe.Incoming.Enqueue(Snapshot(1, skip: 1));
                pipe.Incoming.Enqueue(Parse(new { type = "selection", selectableStackIds = new[] { Ids[50], Bottom } }));
                game.Pump(); // one paced effect
                Assert.AreEqual(Count, game.State.stack.Count);
                game.Pump(); // next state and its selection
                CollectionAssert.AreEqual(Ids.Skip(1), game.State.stack.Select(item => item.id));
                CollectionAssert.AreEqual(new[] { Ids[50], Bottom }, game.Selection.selectableStackIds);
                Assert.AreSame(game.State.stack.Last(), game.StackItem(game.State.stack[0].targetStackIds.Single()));
                Assert.IsNull(game.Outcome(Ids[1]));

                foreach (int id in Ids.Skip(1)) Verdict(id, id == Ids[50] ? "fizzled" : "resolved");
                pipe.Incoming.Enqueue(Snapshot(0, skip: Count));
                // Replayed verdicts after removal must not fire again or become new history lines.
                Verdict(Ids[0], "countered");
                Verdict(Bottom, "resolved");
                for (int i = 0; i < Count + 2 && game.HasUnread; i++) game.Pump();
                Assert.IsFalse(game.HasUnread);
                Assert.IsEmpty(game.State.stack);
                CollectionAssert.AreEqual(Ids, effects);
                foreach (int id in Ids)
                    Assert.AreEqual(id == Ids[0] ? "countered" : id == Ids[50] ? "fizzled" : "resolved",
                        game.Outcome(id), "Stack ID " + id);
                Assert.AreEqual(Count + 2, game.History.Count);
                CollectionAssert.AreEqual(new[] { "COUNTERED", "NO VALID TARGET" }, game.History.Skip(Count).Select(e => e.Kind));
            }
        }
    }
}
