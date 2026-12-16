using System;
using System.IO;
using System.Reflection;
using MTGFabric.Cards;
using NUnit.Framework;

namespace MTGFabric.Tests
{
    public sealed class DeckLibraryCopyTests
    {
        [Test]
        public void DemoCanBeCopiedButNeverReplacesAnOccupiedLocalSlot()
        {
            string folder = Path.Combine(Path.GetTempPath(), "MTGFabric Copy " + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            string occupied = Path.Combine(folder, "Built-in deck.txt");
            string copy = Path.Combine(folder, "Local copy.txt");
            try
            {
                const string original = "// my private edits\r\nDeck\r\n1 Island";
                const string demo = "// example deck\nDeck\n1 Forest";
                File.WriteAllText(occupied, original);
                var save = typeof(DeckLibrary).GetMethod("SaveIn", BindingFlags.Static | BindingFlags.NonPublic);
                object[] conflict = { folder, "Built-in deck", demo, true, null, false };
                Assert.IsNull(save.Invoke(null, conflict));
                StringAssert.Contains("already has that name", (string)conflict[4]);
                Assert.IsTrue((bool)conflict[5]);
                Assert.AreEqual(original, File.ReadAllText(occupied));

                object[] free = { folder, "Local copy", demo, true, null, false };
                Assert.AreEqual(copy, save.Invoke(null, free));
                Assert.IsNull(free[4]);
                Assert.IsFalse((bool)free[5]);
                Assert.AreEqual(demo, File.ReadAllText(copy));
            }
            finally
            {
                if (File.Exists(copy)) File.Delete(copy);
                if (File.Exists(occupied)) File.Delete(occupied);
                Directory.Delete(folder);
            }
        }
    }
}
