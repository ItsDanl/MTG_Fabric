using System;
using System.Collections;
using System.IO;
using System.Linq;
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
        public IEnumerator PasteIsExplicitAndOnlyReplacesTheSeatBeingEdited()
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
                int listings = 0, launches = 0;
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
                }, pasteDirectory: folder);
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

                Click("Choose Standard deck");
                Click("Select the AI Standard deck");
                Click("Choose Standard deck");
                var play = Active<Button>("Start Standard vs AI");
                Click("Paste Standard list");
                yield return null;
                var nameField = Active<TMP_InputField>("Standard deck name");
                var input = Active<TMP_InputField>("Standard deck text");
                var save = Active<Button>("Save Standard deck");
                Assert.IsFalse(input.richText || input.textComponent.richText);
                Assert.IsFalse(play.gameObject.activeInHierarchy);
                Assert.IsFalse(Active<Button>("Select your Standard deck").IsInteractable());
                Assert.IsFalse(save.IsInteractable());
                nameField.text = "Existing";
                input.text = "256 Mountain\nSideboard\n1 Swamp";
                yield return null; // TMP paste notifications are coalesced on the main thread
                Assert.IsFalse(save.IsInteractable());
                StringAssert.Contains("256", Status());
                const string source = "1 Island\nSideboard\n2 Swamp";
                input.text = source;
                yield return null;
                StringAssert.Contains("1 main / 2 sideboard", Status());
                Click("Save Standard deck");
                StringAssert.Contains("already", Status());
                Assert.AreEqual(source, input.text);
                Assert.AreEqual("60 Forest", File.ReadAllText(existing));
                Click("Cancel Standard paste");
                Assert.AreEqual("Your deck: Existing", Label("Select your Standard deck"));
                Assert.AreEqual("AI deck: Existing", Label("Select the AI Standard deck"));
                Assert.IsTrue(play.IsInteractable());
                Assert.AreEqual(1, Directory.GetFiles(folder).Length);

                Click("Paste Standard list");
                Assert.AreEqual(source, input.text);
                Assert.AreEqual("Existing", nameField.text);
                nameField.text = "New AI";
                yield return null;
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
                Assert.IsEmpty(input.text);
                Assert.IsEmpty(nameField.text);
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
    }
}
