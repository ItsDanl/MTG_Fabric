using System.IO;
using System.Linq;
using System.Reflection;
using MTGFabric.Game;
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
        public void MenuSearchShowsTheLocalGroupWithInjectedCosmeticChoices() => CheckGroup(null);

        [Test]
        [Explicit("Requires independently verified disposable QA isolation before Unity starts; GameSession reads profile settings.")]
        public void MatchSearchShowsTheLocalGroupInADisposableProfile()
        {
            if (!MatchesQaOptIn())
            {
                Assert.Ignore("Requires opt-in and a tokenized personalization QA project/product identity.");
                return;
            }
            CheckGroup(new GameSession(null));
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
                int writes = 0;
                var hero = new CommanderHeroIconChoice("plain", _ => { ++writes; return CommanderHeroIconChoice.WriteResult.Saved; });
                var mat = new CommanderBackdropChoice("stone", _ => ++writes);
                var sleeve = new CommanderSleeveChoice("compass", _ => { ++writes; return CommanderSleeveChoice.WriteResult.Saved; });
                // Build just the shared subsection with injected cosmetics; do not run Settings diagnostics.
                var draw = typeof(SettingsPage).GetMethod("DrawPersonalization", BindingFlags.Instance | BindingFlags.NonPublic);
                draw.Invoke(settings, new object[] { hero, mat, sleeve });

                var input = root.Find("Settings search bar/Search settings").GetComponent<TMP_InputField>();
                var content = root.Find("Settings").GetComponent<ScrollRect>().content;
                var labels = new[] { "Hero badge icon", "Commander tabletop", "Your library sleeve" };
                void Check(string query, params string[] expected)
                {
                    input.text = query;
                    CollectionAssert.AreEqual(expected, content.Cast<Transform>()
                        .Where(row => row.gameObject.activeSelf && labels.Contains(row.name)).Select(row => row.name).ToArray());
                    var captions = content.GetComponentsInChildren<TMP_Text>()
                        .Where(t => t.name == "Heading" || t.text == SettingsPage.PersonalizationNote).Select(t => t.text).ToArray();
                    CollectionAssert.AreEqual(expected.Length == 0 ? new string[0]
                        : new[] { SettingsPage.PersonalizationTitle, SettingsPage.PersonalizationNote }, captions);
                }

                Check("", labels);
                Check("appearance", labels);
                Check("local commander cosmetics", labels);
                Check("cosmetics deck override", "Commander tabletop");
                Check("appearance owl", "Hero badge icon");
                Check("local sleeve", "Your library sleeve");
                Check("cosmetics firewall");
                Check("", labels);
                Assert.AreEqual(0, writes);
                Assert.AreEqual("plain", hero.Selected);
                Assert.AreEqual("stone", mat.Selected);
                Assert.AreEqual("compass", sleeve.Selected);
            }
            finally
            {
                root.gameObject.SetActive(false);
                Object.Destroy(root.gameObject);
            }
        }
    }
}
