using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using MTGFabric.UI;
using NUnit.Framework;
using Deck = MTGFabric.UI.StandardQuickPlaySelection.Deck;

namespace MTGFabric.Tests
{
    public class StandardQuickPlayDeckFilesTests
    {
        static readonly string Volume = Path.GetPathRoot(Environment.CurrentDirectory);
        static readonly string Home = Path.Combine(Volume, "inert-standard-home");
        static readonly string Folder = Path.Combine(Home, "Decks");
        static readonly MethodInfo CollectMethod = typeof(StandardQuickPlayDeckFiles).GetMethod("Collect",
            BindingFlags.NonPublic | BindingFlags.Static);

        static IReadOnlyList<Deck> Collect(string folder, Func<string, bool> drive,
            Func<string, FileAttributes> info, Func<string, IEnumerable<string>> enumerate) =>
            (IReadOnlyList<Deck>)CollectMethod.Invoke(null, new object[] { folder, drive, info, enumerate });

        [Test]
        public void ReadOnlyMetadataListsOnlyTopLevelRegularTextDecks()
        {
            string player = Path.Combine(Folder, "Sample player.TXT");
            string opponent = Path.Combine(Folder, "Sample AI.txt");
            string link = Path.Combine(Folder, "Link.txt");
            string cloud = Path.Combine(Folder, "Cloud.txt");
            string notFile = Path.Combine(Folder, "Folder.txt");
            string gone = Path.Combine(Folder, "Removed deck.txt");
            string unrelated = Path.Combine(Home, "Not owned.txt");
            string nested = Path.Combine(Folder, "subfolder", "Nested.txt");
            string binary = Path.Combine(Folder, "Wrong.dck");
            var inspected = new List<string>();

            var rows = Collect(Folder, root => root == Volume, path =>
            {
                inspected.Add(path);
                if (path == Volume || path == Home || path == Folder || path == notFile) return FileAttributes.Directory;
                if (path == link) return FileAttributes.ReparsePoint;
                if (path == cloud) return FileAttributes.Offline;
                if (path == gone) throw new FileNotFoundException();
                return FileAttributes.Archive;
            }, path =>
            {
                Assert.AreEqual(Folder, path);
                return new[] { player, opponent, link, cloud, notFile, gone, unrelated, nested, binary };
            });

            CollectionAssert.AreEqual(new[] { player, opponent }, rows.Select(deck => deck.Path));
            CollectionAssert.AreEqual(new[] { "Sample player", "Sample AI" }, rows.Select(deck => deck.Name));
            CollectionAssert.AreEqual(new[] { Volume, Home, Folder }, inspected.Take(3));
            Assert.IsFalse(inspected.Contains(unrelated) || inspected.Contains(nested) || inspected.Contains(binary));
        }

        [TestCase(FileAttributes.ReparsePoint)]
        [TestCase(FileAttributes.Offline)]
        public void RefusesUnsafeAncestorBeforeInspectingOrEnumeratingItsChildren(FileAttributes unsafeFlag)
        {
            var inspected = new List<string>();
            var rows = Collect(Folder, _ => true, path =>
            {
                inspected.Add(path);
                return FileAttributes.Directory | (path == Home ? unsafeFlag : 0);
            }, _ => throw new AssertionException("Must not enumerate an unsafe directory."));
            Assert.IsEmpty(rows);
            CollectionAssert.AreEqual(new[] { Volume, Home }, inspected);
        }

        [Test]
        public void RejectsNetworkSyntaxOrNonLocalDriveWithoutInspectingAnyFileMetadata()
        {
            Func<string, FileAttributes> refuseAttributes = _ => throw new AssertionException("Must not stat a path on a nonlocal drive.");
            Func<string, IEnumerable<string>> refuseEnumeration = _ => throw new AssertionException("Must not enumerate a nonlocal drive.");
            Assert.IsEmpty(Collect(@"\\inert.invalid\Decks", _ => throw new AssertionException("Must reject UNC syntax first."),
                refuseAttributes, refuseEnumeration));
            Assert.IsEmpty(Collect(Folder, _ => false, refuseAttributes, refuseEnumeration));
        }

        [Test]
        public void ADeckDirectoryThatDoesNotExistStaysEmptyWithoutBeingCreated()
        {
            Assert.IsEmpty(Collect(Folder, _ => true, path => path == Folder
                ? throw new DirectoryNotFoundException() : FileAttributes.Directory,
                _ => throw new AssertionException("Must not enumerate a missing directory.")));
        }
    }
}
