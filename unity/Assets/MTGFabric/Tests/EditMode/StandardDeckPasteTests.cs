using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using MTGFabric.UI;
using NUnit.Framework;

namespace MTGFabric.Tests
{
    public class StandardDeckPasteTests
    {
        static StandardDeckPaste Preview(string source)
        {
            bool ok = StandardDeckPaste.TryPreview(source, out var draft, out string error);
            Assert.IsTrue(ok, error);
            Assert.IsNull(error);
            return draft;
        }

        [TestCase("1 Unrecognized card name", 1, 0)] // incomplete and unchecked is not a legality verdict
        [TestCase("Sideboard:\n2 Island", 0, 2)]
        [TestCase("// intro\r\nDeck :\n2x Forest (SET) 42 *F*\nSIDEBOARD:\n3\tFire // Ice\nDeck\n4 Island", 6, 3)]
        [TestCase("240 Mountain\rSideboard\r15 Island\rDeck:\r1 Plains", 241, 15)]
        [TestCase("256 Swamp", 256, 0)]
        public void PreviewCountsAllSectionsWithoutAssumingACommander(string text, int main, int side)
        {
            var draft = Preview(text);
            Assert.AreEqual(main, draft.Main);
            Assert.AreEqual(side, draft.Sideboard);
        }

        [TestCase(null)]
        [TestCase("")]
        [TestCase("Deck\n// comment\nSideboard")]
        [TestCase("Commander:\n1 Forest")]
        [TestCase("Deck\n1 Island\nMaybeboard\n1 Swamp")]
        [TestCase("http://example.invalid/deck")]
        [TestCase("1 https://example.invalid/")]
        [TestCase("1 Island\nnot an entry\n1 Plains")]
        [TestCase("0 Island")]
        [TestCase("-1 Island")]
        [TestCase("+1 Island")]
        [TestCase("0x Island")]
        [TestCase("1.5 Island")]
        [TestCase("1xIsland")]
        [TestCase("1X Island")]
        [TestCase("1\t   ")]
        [TestCase("1 Bad\u2028line")]
        [TestCase("1 Bad\0line")]
        [TestCase("256 Forest\nSideboard\n1 Island")]
        [TestCase("120 Forest\nSideboard\n8 Swamp\nDeck\n129 Plains")]
        [TestCase("2147483647 Island")]
        [TestCase("9999999999999999999999 Island")]
        public void MalformedOrUnsafeListsRejectTheWholePaste(string text)
        {
            Assert.IsFalse(StandardDeckPaste.TryPreview(text, out var draft, out string error));
            Assert.IsNull(draft);
            Assert.IsNotEmpty(error);
        }

        [Test]
        public void EntryAndPasteLimitsRejectRatherThanTruncate()
        {
            string line = "1 " + new string('x', 510);
            Assert.AreEqual(1, Preview(line).Main);
            Assert.IsFalse(StandardDeckPaste.TryPreview("Deck\n" + line + "x", out _, out string error));
            StringAssert.StartsWith("Line 2:", error);
            string full = "1 Island\n//".PadRight(StandardDeckPaste.MaxCharacters, 'x');
            Assert.AreEqual(1, Preview(full).Main);
            Assert.IsFalse(StandardDeckPaste.TryPreview(full + "x", out _, out _));
        }

        [Test]
        public void RejectsNamesThatCouldEscapeTheFolderOrMisrepresentAFile()
        {
            foreach (string bad in new[] { null, "", "  ", ".", "..", "../existing", @"..\existing", @"C:\Deck",
                @"\\unreachable.invalid\deck", "file:alternate", "a/b", "a\\b", "<b>deck", "bad|name", "a?b", "bad*",
                "tabs\t", "a\nb", "a\u2028b", "a\u202Eb", "name ", "name.", ".hidden", "already.TXT",
                "nul", "Con.extra", "PRN .aux", "Aux", "LPT1", "COM9", "com\u00B9", "CONOUT$", "CONIN$",
                new string('x', StandardDeckPaste.MaxName + 1) })
                Assert.IsNotNull(StandardDeckPaste.NameError(bad), "Unsafe name: " + bad);
            Assert.IsNull(StandardDeckPaste.NameError("Concept 2.0 - Red & Blue"));
            Assert.IsNull(StandardDeckPaste.NameError(new string('x', StandardDeckPaste.MaxName)));
        }

        [Test]
        public void ClipboardNameReplacementIsBoundedAndAllOrNothing()
        {
            const string old = "Blue AI";
            Assert.IsTrue(StandardDeckPaste.TryPasteName(old, 4, 0, "New", out string name, out int caret));
            Assert.AreEqual("New AI", name);
            Assert.AreEqual(3, caret);
            Assert.IsTrue(StandardDeckPaste.TryPasteName(old, 0, old.Length, "Full Name", out name, out caret));
            Assert.AreEqual("Full Name", name);
            Assert.AreEqual(name.Length, caret);
            foreach (string bad in new[] { null, "", "bad\0name", "bad\nname", @"..\deck", "CON.txt",
                new string('x', StandardDeckPaste.MaxName + 1),
                new string('x', StandardDeckPaste.MaxCharacters + 1) })
            {
                Assert.IsFalse(StandardDeckPaste.TryPasteName(old, old.Length, 0, bad, out name, out caret));
                Assert.AreEqual(old, name);
                Assert.AreEqual(0, caret);
            }
            Assert.IsFalse(StandardDeckPaste.TryPasteName(new string('x', StandardDeckPaste.MaxName),
                StandardDeckPaste.MaxName, StandardDeckPaste.MaxName, "x", out _, out _));
        }

        [Test]
        public void IncompleteUnicodeNeverTurnsIntoAReplacementCharacterOnDisk()
        {
            string broken = new string((char)0xd800, 1);
            Assert.IsNotNull(StandardDeckPaste.NameError("Deck" + broken));
            Assert.IsFalse(StandardDeckPaste.TryPreview("1 Island" + broken, out _, out _));
            Assert.IsNull(StandardDeckPaste.NameError("Deck " + char.ConvertFromUtf32(0x1f33f)));
        }

        [Test]
        public void SavesPlainUtf8WithNoInferenceAndNoPrintingOrCommentLoss()
        {
            string source = "// notes\r\n2x Forest (SET) 42 *F*\r\n\r\nSideboard:\r1 Fire // Ice\r\n";
            var draft = Preview(source);
            string folder = NewFolder();
            string path = Path.Combine(folder, "Sample.txt");
            try
            {
                Assert.IsEmpty(Directory.EnumerateFileSystemEntries(folder));
                bool ok = draft.TrySave(folder, "Sample", out var saved, out string error);
                Assert.IsTrue(ok, error);
                Assert.AreEqual(path, saved.Path);
                Assert.AreEqual("Sample", saved.Name);
                byte[] expected = Encoding.UTF8.GetBytes(source.Replace("\r\n", "\n").Replace('\r', '\n'));
                CollectionAssert.AreEqual(expected, File.ReadAllBytes(path));
                Assert.AreEqual(path, StandardQuickPlayDeckFiles.Read(folder).Single().Path);
                Assert.IsFalse(draft.TrySave(folder, "sample", out _, out error));
                StringAssert.Contains("already", error);
                Assert.IsFalse(Preview("2 Plains").TrySave(folder, "Sample", out _, out _));
                CollectionAssert.AreEqual(expected, File.ReadAllBytes(path));
                CollectionAssert.AreEqual(new[] { path }, Directory.EnumerateFileSystemEntries(folder));
            }
            finally { Clean(folder, path); }
        }

        [Test]
        public void RefusesUnownedPathsWithoutCreatingDirectoriesOrFiles()
        {
            string folder = NewFolder();
            string parent = Path.GetDirectoryName(folder);
            try
            {
                var draft = Preview("1 Island");
                foreach (string target in new[] { null, "Decks", parent, Path.Combine(parent, "missing", "Decks"),
                    Path.Combine(folder, "..", "Decks"), @"\\unreachable.invalid\Decks" })
                    Assert.IsFalse(draft.TrySave(target, "Sample", out _, out _), target);
                Assert.IsFalse(draft.TrySave(folder, "../Sample", out _, out _));
                Assert.IsEmpty(Directory.EnumerateFileSystemEntries(folder));
                CollectionAssert.AreEqual(new[] { folder }, Directory.EnumerateFileSystemEntries(parent));
            }
            finally { Clean(folder, null); }
        }

        [Test]
        public void ConcurrentSavesNeverReplaceTheWinningFileOrLeaveStagingFiles()
        {
            string folder = NewFolder();
            string path = Path.Combine(folder, "Shared.txt");
            try
            {
                int winners = 0;
                string winner = null;
                Parallel.For(0, 8, i =>
                {
                    string text = (i + 1) + " Forest";
                    if (!StandardDeckPaste.TryPreview(text, out var draft, out _)
                        || !draft.TrySave(folder, "Shared", out _, out _)) return;
                    Interlocked.Increment(ref winners);
                    winner = text;
                });
                Assert.AreEqual(1, winners);
                Assert.AreEqual(winner, File.ReadAllText(path));
                CollectionAssert.AreEqual(new[] { path }, Directory.EnumerateFileSystemEntries(folder));
            }
            finally { Clean(folder, path); }
        }

        static string NewFolder() => Directory.CreateDirectory(Path.Combine(Path.GetTempPath(),
            "standard-paste-" + Guid.NewGuid().ToString("N"), "Decks")).FullName;

        static void Clean(string folder, string path)
        {
            if (path != null) File.Delete(path);
            Directory.Delete(folder);
            Directory.Delete(Path.GetDirectoryName(folder));
        }
    }
}
