using System.Collections;
using MTGFabric.UI;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace MTGFabric.Tests
{
    // No OS clipboard or live decks. Exercises the same button, field and status used by both dialogs.
    public class DeckPasteControlPlayModeTests
    {
        [UnityTest]
        public IEnumerator ButtonStagesSyntheticTextAndKeepsTypedDraft()
        {
            var go = new GameObject("Isolated paste fixture", typeof(RectTransform), typeof(Canvas));
            try
            {
                var box = (RectTransform)go.transform;
                int reads = 0;
                string mock = "1 Test Card";
                var field = DeckPasteControl.Build(box, "Deck list", out var note, () => { reads++; return mock; });
                var button = box.GetComponentInChildren<Button>();
                Assert.AreEqual(0, reads);
                Assert.IsTrue(button.interactable);
                Assert.IsFalse(field.richText);
                Assert.AreEqual("Paste from Clipboard", button.GetComponentInChildren<TextMeshProUGUI>().text);
                field.text = "1 Original";
                Assert.AreEqual("Append from Clipboard", button.GetComponentInChildren<TextMeshProUGUI>().text);
                button.onClick.Invoke();
                Assert.AreEqual(1, reads);
                Assert.AreEqual("1 Original\n1 Test Card", field.text);
                StringAssert.StartsWith("Appended.", note.text);
                mock = "";
                button.onClick.Invoke();
                Assert.AreEqual(2, reads);
                Assert.AreEqual("1 Original\n1 Test Card", field.text);
                StringAssert.StartsWith("Clipboard empty.", note.text);
                field.text = "";
                Assert.AreEqual("", note.text);
            }
            finally { Object.Destroy(go); }
            yield return null;
        }
    }
}
