using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
using MTGFabric.UI;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace MTGFabric.Tests
{
    public class StandardDeckPastePlayModeTests
    {
        [UnityTest]
        public IEnumerator OnlyExplicitClipboardPastesCanSupplyAStandardListOrReplaceTheEditedSeat()
        {
            string folder = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(),
                "standard-paste-ui-" + Guid.NewGuid().ToString("N"), "Decks")).FullName;
            string existing = Path.Combine(folder, "Existing.txt");
            string saved = Path.Combine(folder, "New AI.txt");
            var owner = new GameObject("Synthetic paste page", typeof(RectTransform), typeof(Canvas));
            owner.GetComponent<Canvas>().renderMode = RenderMode.WorldSpace;
            try
            {
                File.WriteAllText(existing, "60 Forest");
                int listings = 0, launches = 0, reads = 0;
                string clipboard = null;
                var page = new StandardQuickPlayPage(owner.transform, () =>
                {
                    listings++;
                    return StandardQuickPlayDeckFiles.Read(folder);
                }, (human, ai) =>
                {
                    launches++;
                    Assert.AreEqual(existing, human);
                    Assert.AreEqual(saved, ai);
                    return false;
                }, pasteDirectory: folder, readClipboard: () => { reads++; return clipboard; });
                page.Show();

                T Active<T>(string name) where T : Component =>
                    page.Root.GetComponentsInChildren<T>().Single(t => t.name == name);
                void Click(string name)
                {
                    var button = Active<Button>(name);
                    Assert.IsTrue(button.IsInteractable(), name);
                    button.onClick.Invoke();
                }
                string Label(string name) => Active<Button>(name).GetComponentInChildren<TMP_Text>().text;
                string Status() => Active<TMP_Text>("Standard status").text;
                string Preview() => Active<TMP_Text>("Standard paste preview").text;
                const string pasteButton = "Paste Standard deck from clipboard";

                Click("Choose Standard deck");
                Click("Select the AI Standard deck");
                Click("Choose Standard deck");
                var play = Active<Button>("Start Standard vs AI");
                Click("Paste Standard list");
                yield return null;
                var nameField = Active<TMP_InputField>("Standard deck name");
                var paste = Active<Button>(pasteButton);
                var save = Active<Button>("Save Standard deck");
                Assert.AreEqual(1, page.Root.GetComponentsInChildren<TMP_InputField>().Length, "no editable list field");
                Assert.IsFalse(nameField.richText || nameField.textComponent.richText);
                Assert.IsFalse(play.gameObject.activeInHierarchy);
                Assert.IsFalse(Active<Button>("Select your Standard deck").IsInteractable());
                Assert.IsFalse(save.IsInteractable());
                Assert.AreEqual(0, reads, "opening the form never reads the clipboard");

                nameField.text = "Existing";
                clipboard = ("1 Island\n//").PadRight(StandardDeckPaste.MaxCharacters + 1, 'x');
                Click(pasteButton);
                Assert.AreEqual(1, reads);
                Assert.IsFalse(save.IsInteractable());
                StringAssert.Contains("32,768", Status());

                clipboard = "256 Mountain\nSideboard\n1 Swamp";
                Click(pasteButton);
                Assert.AreEqual(2, reads);
                Assert.IsFalse(save.IsInteractable());
                StringAssert.Contains("256", Status());

                const string source = "1 Island\nSideboard\n2 Swamp";
                clipboard = source;
                Click(pasteButton);
                Assert.IsTrue(save.IsInteractable());
                Assert.AreEqual("1 main / 2 sideboard", Preview());
                clipboard = "1 Is\0land"; // test the actual button callback, not TMP's filtered string
                Click(pasteButton);
                Assert.AreEqual(4, reads);
                StringAssert.Contains("control", Status());
                Assert.AreEqual("No list ready to save", Preview());
                Assert.IsFalse(save.IsInteractable());
                save.onClick.Invoke();
                Assert.AreEqual(1, Directory.GetFiles(folder).Length, "invalid replacements must not save an older list");

                clipboard = source;
                Click(pasteButton);
                Click("Save Standard deck");
                StringAssert.Contains("already", Status());
                Assert.AreEqual("1 main / 2 sideboard", Preview());
                Assert.AreEqual("60 Forest", File.ReadAllText(existing));
                Click("Cancel Standard paste");
                paste.onClick.Invoke(); // even a stale button event cannot read the clipboard
                Assert.AreEqual(5, reads);
                Assert.AreEqual("Your deck: Existing", Label("Select your Standard deck"));
                Assert.AreEqual("AI deck: Existing", Label("Select the AI Standard deck"));
                Assert.IsTrue(play.IsInteractable());
                Assert.AreEqual(1, Directory.GetFiles(folder).Length);

                Click("Paste Standard list");
                Assert.AreEqual("1 main / 2 sideboard", Preview());
                Assert.AreEqual("Existing", nameField.text);
                Assert.AreEqual(5, reads, "draft survives reopen without re-reading clipboard");
                CheckFilenamePaste(nameField);
                Assert.IsFalse(File.Exists(saved));
                Click("Save Standard deck");
                save.onClick.Invoke(); // stale callback must not repeat the write
                Assert.AreEqual(source, File.ReadAllText(saved));
                Assert.AreEqual(2, Directory.GetFiles(folder).Length);
                Assert.AreEqual("Your deck: Existing", Label("Select your Standard deck"));
                Assert.AreEqual("AI deck: New AI", Label("Select the AI Standard deck"));
                Assert.AreEqual(1, listings, "preview, cancel and save use the current listing");
                Assert.AreEqual(0, launches);
                Click("Start Standard vs AI");
                Assert.AreEqual(1, launches);
                Click("Paste Standard list");
                Assert.AreEqual("No list ready to save", Preview());
                Assert.IsEmpty(nameField.text);
                Assert.AreEqual(5, reads, "no implicitly refreshed clipboard content");
            }
            finally
            {
                owner.SetActive(false);
                UnityEngine.Object.Destroy(owner);
                File.Delete(existing);
                File.Delete(saved);
                Directory.Delete(folder);
                Directory.Delete(Path.GetDirectoryName(folder));
            }
        }

        static void CheckFilenamePaste(TMP_InputField nameField)
        {
            // This override is what Unity's Ctrl+V route calls after reading the clipboard.
            // Invoke the override with synthetic raw input instead of touching the OS clipboard.
            var handler = nameField.GetType().GetMethod("Append", BindingFlags.NonPublic | BindingFlags.Instance,
                null, new[] { typeof(string) }, null);
            Assert.AreSame(nameField.GetType(), handler.DeclaringType, "must not use the stock per-character loop");
            nameField.selectionStringAnchorPosition = nameField.text.Length;
            nameField.selectionStringFocusPosition = 0;
            int changes = 0;
            nameField.onValueChanged.AddListener(_ => changes++);
            handler.Invoke(nameField, new object[] { new string('x', StandardDeckPaste.MaxCharacters + 1) });
            handler.Invoke(nameField, new object[] { "Bad\0Name" });
            handler.Invoke(nameField, new object[] { @"..\Name" });
            Assert.AreEqual("Existing", nameField.text);
            Assert.AreEqual(0, changes);
            handler.Invoke(nameField, new object[] { "New AI" });
            Assert.AreEqual("New AI", nameField.text);
            Assert.AreEqual(1, changes, "bounded filename paste assigns the complete selection once");
        }
    }
}
