using MTGFabric.Game;
using MTGFabric.Protocol;
using NUnit.Framework;

namespace MTGFabric.Tests
{
    /// <summary>Stack wording and rules-text highlight, with stack texts captured from real games (2026-11-26).</summary>
    public class StackTextTests
    {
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
