using MTGFabric.Game;
using MTGFabric.Protocol;
using NUnit.Framework;

namespace MTGFabric.Tests
{
    /// <summary>Stack wording and rules-text highlight, with stack texts captured from real games (2026-11-26).</summary>
    public class StackTextTests
    {
        [Test]
        public void CastLabel_PlainSpell() =>
            Assert.AreEqual("Cast Mulldrifter", StackText.CastLabel("Mulldrifter - Creature 2 / 2", "Mulldrifter"));

        [Test]
        public void CastLabel_KeepsWhatAnotherCardChanges() =>
            Assert.AreEqual("Cast The Ur-Dragon without paying its mana cost (Dracogenesis)",
                StackText.CastLabel("The Ur-Dragon - Creature 10 / 10 by Dracogenesis (333) (without paying its mana cost)", "The Ur-Dragon"));

        [Test]
        public void CastLabel_OtherLabelsAreNotRewritten()
        {
            Assert.IsNull(StackText.CastLabel("Evoke {2}{U}", "Mulldrifter"));
            Assert.IsNull(StackText.CastLabel("", "Mulldrifter"));
        }

        [Test]
        public void WardReferencesTheResponsibleSpellAcrossResponses()
        {
            var spell = new StackItemState { id = 8, source = new CardState { name = "Lightning Bolt" } };
            var ward = new StackItemState { id = 9, kind = "trigger", causeId = 8, triggerMode = "BecomesTarget" };
            var response = new StackItemState { id = 10, copy = true };
            Assert.AreEqual("Targeted by Lightning Bolt", StackText.Link(ward, new[] { response, ward, spell }));
            Assert.IsNull(StackText.Link(ward, new[] { ward }));
            Assert.AreEqual("COPY", StackText.TypeLabel(response));
            Assert.AreEqual("Pass this turn", StackText.ActionLabel("End turn", false));
            Assert.AreEqual("End turn", StackText.ActionLabel("End Turn", true));
            StringAssert.Contains("Walking Atlas", StackText.Instruction("Select a land", "Walking Atlas", "You"));
        }

        [Test]
        public void RepeatedSnapshotsAndOutcomesDoNotReplay()
        {
            using (var pipe = new MTGFabric.Engine.ForgeConnection())
            {
                var game = new GameSession(pipe);
                int outcomes = 0;
                game.Fx += _ => outcomes++;
                foreach (var source in new[] { new CardState { name = "Source" }, null })
                    pipe.Incoming.Enqueue(new StateMessage { stack = { new StackItemState { id = 23, kind = "trigger", source = source } } });
                for (int i = 0; i < 2; i++)
                    pipe.Incoming.Enqueue(new FxMessage { fx = "stack", stackId = 23, outcome = "countered" });
                // One game state per Pump (each is drawn before the next): drain the whole queue.
                for (int i = 0; i < 10 && game.HasUnread; i++) game.Pump();
                Assert.IsFalse(game.HasUnread);
                Assert.AreEqual(1, outcomes);
                Assert.AreEqual(2, game.History.Count);
                Assert.AreEqual("Source", game.StackItem(23).source.name);
                Assert.AreEqual("countered", game.Outcome(23));
            }
        }

        const string SolemnOracle =
            "When Solemn Simulacrum enters, you may search your library for a basic land card, put that card onto the battlefield tapped, then shuffle.\n" +
            "When Solemn Simulacrum dies, you may draw a card.";

        [Test]
        public void KindComesFromTheBridge_OrFallsBackToTheYieldKey()
        {
            Assert.AreEqual(StackText.Kind.Triggered, StackText.KindOf(new StackItemState { kind = "trigger" }));
            Assert.AreEqual(StackText.Kind.Activated, StackText.KindOf(new StackItemState { kind = "ability" }));
            Assert.AreEqual(StackText.Kind.Spell, StackText.KindOf(new StackItemState { kind = "spell", yieldKey = "x" }));
            Assert.AreEqual(StackText.Kind.Activated, StackText.KindOf(new StackItemState { yieldKey = "Sol Ring (1): {T}: Add {C}{C}." }));
            Assert.AreEqual(StackText.Kind.Spell, StackText.KindOf(new StackItemState()));
        }

        [Test]
        public void CleanDropsIdsDebugBlocksAndTargeting()
        {
            Assert.AreEqual("When Solemn Simulacrum enters, you may search your library for a basic land card, put that card onto the battlefield tapped, then shuffle.",
                StackText.Clean("When Solemn Simulacrum enters, you may search your library for a basic land card, put that card onto the battlefield tapped, then shuffle. [Zone Changer: Solemn Simulacrum (551)]"));
            Assert.AreEqual("Lightning Greaves - Attach Lightning Greaves to Oblivion Sower.",
                StackText.Clean("Lightning Greaves (129) - Attach Lightning Greaves (129) to Oblivion Sower (137)."));
            const string sower = "When you cast this spell, target opponent exiles the top four cards of their library. (Targeting: [[AI 3 (eldrazi-kozilek)]]) [Card: Oblivion Sower (137), Activator: AI 2 (eldrazi-kozilek), SpellAbility: Oblivion Sower - Creature 5 / 8]";
            Assert.AreEqual("When you cast this spell, target opponent exiles the top four cards of their library.", StackText.Clean(sower));
            Assert.AreEqual("AI 3", StackText.TargetsNote(sower));
        }

        [Test]
        public void AbilityTextComesFromTheYieldKey()
        {
            var item = new StackItemState { yieldKey = "Solemn Simulacrum (551): When Solemn Simulacrum enters, you may search your library for a basic land card, put that card onto the battlefield tapped, then shuffle." };
            Assert.IsTrue(StackText.AbilityText(item).StartsWith("When Solemn Simulacrum enters"));
            Assert.IsNull(StackText.AbilityText(new StackItemState()));
        }

        [Test]
        public void MatchesTheRightLine()
        {
            var lines = StackText.Lines(SolemnOracle);
            Assert.AreEqual(2, lines.Count);
            Assert.AreEqual(0, StackText.MatchLine(lines, "When Solemn Simulacrum enters, you may search your library for a basic land card, put that card onto the battlefield tapped, then shuffle.", "Solemn Simulacrum"));
            Assert.AreEqual(1, StackText.MatchLine(lines, "When CARDNAME dies, you may draw a card.", "Solemn Simulacrum"));
            // Reminder text and small differences still match by shared words.
            var greaves = StackText.Lines("Equipped creature has haste and shroud.\nEquip {0}");
            Assert.AreEqual(1, StackText.MatchLine(greaves, "Equip {0} ({0}: Attach to target creature you control. Equip only as a sorcery.)", "Lightning Greaves"));
            Assert.AreEqual(-1, StackText.MatchLine(lines, "Flying", "Solemn Simulacrum"));
        }

        [Test]
        public void HighlightMarksOneLineAndDimsTheRest()
        {
            var lines = StackText.Lines(SolemnOracle);
            string h = StackText.Highlight(lines, 1);
            StringAssert.Contains("<mark=", h);
            StringAssert.Contains("<alpha=#70>When Solemn Simulacrum enters", h);
            Assert.AreEqual(SolemnOracle, StackText.Highlight(lines, -1));
            StringAssert.Contains("<noparse><</noparse>", StackText.Highlight(new[] { "a <b> c" }, -1));
        }
    }
}
