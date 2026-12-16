using System.Reflection;
using MTGFabric.UI;
using NUnit.Framework;

namespace MTGFabric.Tests
{
    public sealed class CommanderPriorityFinishTests
    {
        [TestCase(true, true, false, true, true, "End Turn", true, true)]
        [TestCase(true, true, false, true, true, "  END tUrN ", true, true)]
        [TestCase(true, true, true, true, true, "End Turn", false, true)]
        [TestCase(true, true, true, true, false, "End Turn", false, false)]
        [TestCase(true, true, false, true, false, "End Turn", true, false)]
        [TestCase(true, true, false, true, true, "Mulligan", true, false)]
        [TestCase(true, true, false, true, true, "Cancel", true, false)]
        [TestCase(true, true, false, true, true, "Undo", true, false)]
        [TestCase(true, true, false, true, true, "Pass this turn", true, false)]
        [TestCase(true, true, false, true, true, null, true, false)]
        [TestCase(true, true, false, false, true, "End Turn", false, false)]
        [TestCase(true, false, false, true, true, "End Turn", false, false)]
        [TestCase(true, false, true, true, true, "End Turn", false, false)]
        [TestCase(false, true, false, true, true, "End Turn", false, false)]
        [TestCase(false, true, true, true, true, "End Turn", false, false)]
        public void OnlyAnEnabledFocusPriorityPairUsesTheNewFinish(bool focus, bool priority,
            bool gold, bool ok, bool cancel, string command, bool expectGrain, bool expectLargerType)
        {
            var style = typeof(TableScreen).GetMethod("PriorityFinish", BindingFlags.Static | BindingFlags.NonPublic);
            Assert.That(style, Is.Not.Null);
            var result = style.Invoke(null, new object[] { focus, priority, gold, ok, cancel, command });
            Assert.That(result, Is.EqualTo((expectGrain, expectLargerType)));
        }
    }
}
