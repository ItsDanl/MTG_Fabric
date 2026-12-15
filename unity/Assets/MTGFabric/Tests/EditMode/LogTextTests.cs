using MTGFabric.Game;
using NUnit.Framework;

namespace MTGFabric.Tests
{
    /// <summary>Forge's game log in plain words (lines as Forge wrote them in real games, ids already removed).</summary>
    public class LogTextTests
    {
        [Test]
        public void Life_ShowsChange() =>
            Assert.AreEqual("Test opponent: 40 → 28 life (−12)", LogText.Rewrite("LIFE", "Life: Test opponent 40 > 28"));

        [Test]
        public void CombatDamage_IsHits() =>
            Assert.AreEqual("Savannah Lions hits You for 2", LogText.Rewrite("DAMAGE", "Savannah Lions deals 2 combat damage to You."));

        [Test]
        public void Attack_ReadsAsSentence() =>
            Assert.AreEqual("Test opponent attacks You with Serra Angel and Hill Giant",
                LogText.Rewrite("COMBAT", "Test opponent assigned Serra Angel and Hill Giant to attack You."));

        [Test]
        public void NoBlocks_Collapse() =>
            Assert.AreEqual("You: no blocks", LogText.Rewrite("COMBAT", "You didn't block Serra Angel.\nYou didn't block Hill Giant."));

        [Test]
        public void Trigger_KeepsWhatItDid() =>
            Assert.AreEqual("Intruder Alarm: Untap all creatures.",
                LogText.Rewrite("STACK_RESOLVE", "Whenever a creature enters, untap all creatures. [Zone Changer: Llanowar Elves]", "Intruder Alarm"));

        [Test]
        public void PermanentSpell_Enters() =>
            Assert.AreEqual("Grizzly Bears enters the battlefield", LogText.Rewrite("STACK_RESOLVE", "Grizzly Bears - Creature 2 / 2"));

        [Test]
        public void Spell_NoRepeatedName() =>
            Assert.AreEqual("Lightning Bolt deals 3 damage to Centaur Courser.",
                LogText.Rewrite("STACK_RESOLVE", "Lightning Bolt - Lightning Bolt deals 3 damage to Centaur Courser."));

        [Test]
        public void Dies_IsPlain() =>
            Assert.AreEqual("Centaur Courser went to the graveyard", LogText.Rewrite("ZONE_CHANGE", "Centaur Courser was put into Graveyard from Battlefield."));

        [Test]
        public void Unknown_PassesThrough() =>
            Assert.AreEqual("Test opponent played Mountain", LogText.Rewrite("LAND", "Test opponent played Mountain"));
    }
}
