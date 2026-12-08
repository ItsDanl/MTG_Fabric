using MTGFabric.UI;
using NUnit.Framework;

namespace MTGFabric.Tests
{
    public class CounterGlyphTests
    {
        [Test]
        public void CommonForgeCountersHaveSymbols()
        {
            // Forge's counter names (CounterEnumType.getName()), as the bridge sends them.
            foreach (string name in new[] { "+1/+1", "-1/-1", "Loyalty", "Charge", "Time", "Lore", "Shield", "Stun", "Rad", "Doom", "Goad" })
                Assert.IsNotNull(Icons.CounterGlyph(name), name);
            Assert.AreEqual(Icons.CounterGlyph("loyalty"), Icons.CounterGlyph("Loyalty"), "names match whatever their case");
        }

        [Test]
        public void UnknownCountersKeepForgesLabel()
        {
            Assert.IsNull(Icons.CounterGlyph("+1/+0"));
            Assert.IsNull(Icons.CounterGlyph("Quest"));
            Assert.IsNull(Icons.CounterGlyph(null));
        }
    }
}
