using System.Collections;
using MTGFabric.App;
using MTGFabric.Game;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace MTGFabric.Tests
{
    public class DeckLibrarySearchPlayModeTests
    {
        [UnityTest, Timeout(30000)]
        public IEnumerator FiltersCachedDeckTilesAndRestoresWithoutChangingSelection()
        {
            float timeout = Time.realtimeSinceStartup + 10;
            while ((FabricApp.Instance == null || !FabricApp.Instance.IsReady) && Time.realtimeSinceStartup < timeout)
                yield return null;
            Assert.IsTrue(FabricApp.Instance != null && FabricApp.Instance.IsReady);

            bool hadDev = PlayerPrefs.HasKey("devMode"), dev = Preferences.DevMode;
            string selected = PlayerPrefs.GetString("MyDeck", "");
            try
            {
                Preferences.DevMode = true; // bundled fixture decks, never write deck files
                FabricApp.Instance.ShowMenu();
                GameObject.Find("Nav Decks").GetComponent<Button>().onClick.Invoke();
                yield return null;
                var field = GameObject.Find("Deck library search").GetComponent<TMP_InputField>();
                var clear = GameObject.Find("Clear deck search").GetComponent<Button>();
                string previous = field.text;
                try
                {
                    field.text = "";
                    var count = GameObject.Find("Deck count").GetComponent<TextMeshProUGUI>();
                    string originalCount = count.text;
                    var green = GameObject.Find("Tile green-omnath");
                    var colourless = GameObject.Find("Tile eldrazi-kozilek");
                    Assert.IsNotNull(green);
                    Assert.IsNotNull(colourless);
                    field.text = "Llanowar Elves";
                    Assert.IsTrue(green.activeSelf);
                    Assert.IsFalse(colourless.activeSelf);
                    Assert.IsTrue(clear.interactable);
                    field.text = "not-a-deck-" + System.Guid.NewGuid().ToString("N");
                    Assert.IsFalse(green.activeSelf);
                    Assert.IsNotNull(GameObject.Find("Empty deck library"));
                    StringAssert.StartsWith("0 of ", count.text);
                    clear.onClick.Invoke();
                    Assert.IsTrue(green.activeSelf && colourless.activeSelf, "existing tiles are reused");
                    Assert.IsFalse(clear.interactable);
                    Assert.AreEqual(originalCount, count.text);
                    Assert.IsNull(GameObject.Find("Empty deck library"));
                    field.text = "Omnath Locus";
                    GameObject.Find("Nav Play").GetComponent<Button>().onClick.Invoke();
                    GameObject.Find("Nav Decks").GetComponent<Button>().onClick.Invoke();
                    Assert.AreEqual("Omnath Locus", field.text);
                    Assert.IsNotNull(GameObject.Find("Tile green-omnath"));
                    Assert.IsNull(GameObject.Find("Tile eldrazi-kozilek"));
                    Assert.AreEqual(selected, PlayerPrefs.GetString("MyDeck", ""));
                }
                finally { field.text = previous; }
            }
            finally
            {
                if (hadDev) Preferences.DevMode = dev;
                else PlayerPrefs.DeleteKey("devMode");
                FabricApp.Instance.ShowMenu();
            }
        }
    }
}
