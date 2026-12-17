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
        [TestCase(false)]
        [TestCase(true)]
        public void MenuAndMatchUseTheSameSearchableLocalCosmeticsGroupWithoutWritingPreferences(bool inMatch)
        {
            var root = Ui.Rect(null, "Local personalization settings fixture");
            try
            {
                var settings = new SettingsPage(root) { Live = inMatch ? new GameSession(null) : null };
                int writes = 0;
                var hero = new CommanderHeroIconChoice("plain", _ => { ++writes; return CommanderHeroIconChoice.WriteResult.Saved; });
                var mat = new CommanderBackdropChoice("stone", _ => ++writes);
                var sleeve = new CommanderSleeveChoice("compass", _ => { ++writes; return CommanderSleeveChoice.WriteResult.Saved; });
                // Build the actual shared subsection without the unrelated network diagnostics or live preferences.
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
