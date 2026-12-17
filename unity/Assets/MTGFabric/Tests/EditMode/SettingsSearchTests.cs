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
        public void CosmeticWordsFindTheGroupButOnlyMatchingOptionsKeepItsNote()
        {
            search.Section("personal", SettingsPage.PersonalizationTitle);
            search.Note("private", SettingsPage.PersonalizationNote + " " + SettingsPage.PersonalizationAliases);
            Check("local commander cosmetics"); // A caption without matching rows is never surfaced.
            search.Add("hero", CommanderHeroIconRow.Search);
            search.Add("tabletop", CommanderBackdropRow.Search);
            search.Add("sleeve", CommanderSleeveRow.Search);
            Check("appearance", "personal", "private", "hero", "tabletop", "sleeve");
            Check("local commander cosmetics", "personal", "private", "hero", "tabletop", "sleeve");
            Check("cosmetics deck override", "personal", "private", "tabletop");
            Check("appearance owl", "personal", "private", "hero");
            Check("local sleeve", "personal", "private", "sleeve");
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
