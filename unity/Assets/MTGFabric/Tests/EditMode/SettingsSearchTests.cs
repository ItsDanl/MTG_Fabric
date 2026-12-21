using System.Collections.Generic;
using MTGFabric.UI;
using NUnit.Framework;

namespace MTGFabric.Tests
{
    public class SettingsSearchTests
    {
        SettingsSearch<string> search;
        readonly HashSet<string> visible = new();

        [SetUp]
        public void Populate()
        {
            search = new SettingsSearch<string>();
            search.Section("passing", "Passing");
            search.Add("auto", "Pass automatically");
            search.Note("stop", "When you yield, stop if");
            search.Add("wipe", "A board wipe is cast");
            search.Add("targets", "Something targets you");
            search.Section("audio", "Sounds");
            search.Add("draw", "Draw: drawing and dealing cards");
        }

        void Check(string query, params string[] expected)
        {
            visible.Clear();
            var found = search.Apply(query, (id, show) => { if (show) visible.Add(id); });
            Assert.AreEqual(expected.Length > 0, found);
            CollectionAssert.AreEquivalent(expected, visible);
        }

        [Test]
        public void CosmeticWordsFindTheDeckEditorDirections()
        {
            search.Section("personal", SettingsPage.PersonalizationTitle);
            search.Add("directions", SettingsPage.PersonalizationNote + " " + SettingsPage.PersonalizationAliases);
            Check("appearance", "personal", "directions");
            Check("personalize", "personal", "directions");
            Check("owl", "personal", "directions");
            Check("moonveil", "personal", "directions");
            Check("sleeve", "personal", "directions");
            Check("draw", "audio", "draw");
            Check("cosmetics audio");
        }

        [Test]
        public void CategoryIncludesItsOptionsAndOnlyRelevantCaptions()
        {
            Check("passing", "passing", "auto", "stop", "wipe", "targets");
            Check("auto", "passing", "auto");
            Check("yiELD", "passing", "stop", "wipe", "targets");
        }

        [Test]
        public void WordsCanSpanCategoryDescriptionAndOptionInAnyOrder()
        {
            Check("  wipE   PASS\tstop ", "passing", "stop", "wipe");
            Check("dealing sounD", "audio", "draw");
            Check("passing draw");
            Check("yield sounds");
        }

        [Test]
        public void LiteralNoMatchThenClearingRestoresAllOptions()
        {
            Check(".*");
            Check("  ", "passing", "auto", "stop", "wipe", "targets", "audio", "draw");
            Check("", "passing", "auto", "stop", "wipe", "targets", "audio", "draw");
        }

        [Test]
        public void RedrawReplacesRowsWithoutKeepingOldCaptionsOrOptions()
        {
            Check("wipe", "passing", "stop", "wipe");
            search.Clear();
            search.Section("display", "Display");
            search.Add("frames", "Show frames per second fps");
            Check("wipe");
            Check("fps", "display", "frames");
        }
    }
}
