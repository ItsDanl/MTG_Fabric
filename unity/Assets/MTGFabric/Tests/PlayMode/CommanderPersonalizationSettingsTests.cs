using System.IO;
using System.Linq;
using System.Reflection;
using MTGFabric.Game;
using MTGFabric.Cards;
using MTGFabric.UI;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace MTGFabric.Tests
{
    public sealed class CommanderPersonalizationSettingsTests
    {
        [Test]
        public void MenuSearchShowsWhereToEquipWithoutEquipping() => CheckGroup(null);

        [Test]
        [Explicit("Requires independently verified disposable QA isolation before Unity starts; GameSession reads profile settings.")]
        public void MatchSearchShowsWhereToEquipInADisposableProfile()
        {
            if (!MatchesQaOptIn())
            {
                Assert.Ignore("Requires opt-in and a tokenized personalization QA project/product identity.");
                return;
            }
            CheckGroup(new GameSession(null));
        }

        [TestCase(1280,720)][TestCase(1920,1080)]
        [Explicit("Managed compilation is not proof of UI layout: run only in an approved disposable graphics-capable QA identity.")]
        public void DeckEditorShowsEverySleeveMatAndBadge(int width,int height)
        {
            if (!MatchesQaOptIn()) { Assert.Ignore("Requires disposable personalization QA identity."); return; }
            var host = Ui.Rect(null,"Deck workbench test");
            try
            {
                // Match the game's design resolution at both 16:9 scales without touching a real deck.
                host.gameObject.AddComponent<Canvas>().renderMode=RenderMode.WorldSpace;
                host.sizeDelta = new Vector2(1920,1080);
                host.localScale = new Vector3(width/1920f,height/1080f,1);
                var editor=new DeckEditor(host,()=>null,()=>{});
                typeof(DeckEditor).GetField("deck",BindingFlags.Instance|BindingFlags.NonPublic)
                    .SetValue(editor,new DeckModel { Name="QA fixture" });
                var root=(RectTransform)host.Find("Deck Editor");
                root.gameObject.SetActive(true);
                typeof(DeckEditor).GetMethod("TogglePersonalPage",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(editor,null);
                var page=(RectTransform)root.Find("Deck looks");
                Assert.IsNotNull(page,"The sleeve and mat page opens");
                Canvas.ForceUpdateCanvases();
                Transform Named(string name)=>page.GetComponentsInChildren<Transform>(true).FirstOrDefault(t=>t.name==name);
                foreach (var name in new[]{"Sleeve Compass","Sleeve Tideweave","Sleeve Emberglass","Sleeve Moonveil","Mat Stone","Badge None","Badge Owl"})
                    Assert.IsNotNull(Named(name),name);
                Assert.IsFalse(Named("This deck").GetComponent<Button>().interactable,"An unsaved deck has no looks of its own yet.");
                Named("Looks back").GetComponent<Button>().onClick.Invoke();
                Assert.IsFalse(page.gameObject.activeInHierarchy);
            }
            finally { host.gameObject.SetActive(false); Object.Destroy(host.gameObject); }
        }

        static bool MatchesQaOptIn()
        {
            // Defense in depth only, not proof of isolation. An authorized launcher must
            // verify the disposable project and preferences namespace before starting Unity.
            string token = System.Environment.GetEnvironmentVariable("MTGFABRIC_PERSONALIZATION_QA");
            if (!System.Guid.TryParseExact(token, "N", out var parsed) || parsed.ToString("N") != token ||
                !Application.isEditor || !Application.isBatchMode || Application.platform != RuntimePlatform.WindowsEditor)
                return false;

            const string company = "MTG Fabric";
            string product = "MTG Fabric Personalization QA " + token;
            if (Application.companyName != company || Application.productName != product) return false;
            string user = System.Environment.GetFolderPath(System.Environment.SpecialFolder.UserProfile);
            string local = System.Environment.GetFolderPath(System.Environment.SpecialFolder.LocalApplicationData);
            if (string.IsNullOrEmpty(user) || string.IsNullOrEmpty(local)) return false;
            string assets = Path.Combine(local, "Temp", "MTGFabric-PersonalizationQA-" + token, "unity", "Assets");
            string profile = Path.Combine(user, "AppData", "LocalLow", company, product);
            bool Matches(string actual, string expected) => string.Equals(
                actual.Replace('/', Path.DirectorySeparatorChar), expected, System.StringComparison.OrdinalIgnoreCase);
            return Matches(Application.dataPath, assets) && Matches(Application.persistentDataPath, profile);
        }

        static void CheckGroup(GameSession live)
        {
            var root = Ui.Rect(null, "Local personalization settings fixture");
            try
            {
                var settings = new SettingsPage(root) { Live = live };
                var draw = typeof(SettingsPage).GetMethod("DrawPersonalizationLocation", BindingFlags.Instance | BindingFlags.NonPublic);
                draw.Invoke(settings, null);
                var input = root.Find("Settings search bar/Search settings").GetComponent<TMP_InputField>();
                var content = root.Find("Settings").GetComponent<ScrollRect>().content;
                var destination = content.Find("Personalization location");
                Assert.IsNotNull(destination);
                Assert.That(destination.GetComponent<TMP_Text>().text, Does.Contain("Personalize"));
                Assert.That(content.GetComponentsInChildren<Button>(true), Is.Empty, "Settings cannot equip a cosmetic.");
                foreach (var query in new[] { "appearance", "personalize", "emberglass", "owl", "card back" })
                {
                    input.text=query; Assert.IsTrue(destination.gameObject.activeSelf, query);
                }
                input.text="network firewall";
                Assert.IsFalse(destination.gameObject.activeSelf);
            }
            finally
            {
                root.gameObject.SetActive(false);
                Object.Destroy(root.gameObject);
            }
        }
    }
}
