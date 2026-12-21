using System.Reflection;
using MTGFabric.UI;
using NUnit.Framework;

namespace MTGFabric.Tests
{
    public sealed class OpeningHandActionsTests
    {
        const BindingFlags InternalStatic = BindingFlags.NonPublic | BindingFlags.Static;
        static readonly System.Type Style = typeof(TableScreen).Assembly.GetType("MTGFabric.UI.OpeningHandActions", true);

        [TestCase("Keep", true, "Mulligan", true, true)]
        [TestCase("Keep", true, "Mulligan", false, true)]
        [TestCase("Keep", true, "", false, true)]
        [TestCase("Keep", false, "Mulligan", true, false)]
        [TestCase("Keep", false, "Mulligan", false, false)]
        [TestCase("Keep", true, "Cancel", true, false)]
        [TestCase("OK", true, "", false, false)]
        [TestCase("OK", false, "", false, false)]
        [TestCase("Play", true, "Draw", true, false)]
        [TestCase("Yes", true, "No", true, false)]
        [TestCase(null, false, null, false, false)]
        public void LiveStyleOnlyMatchesEnabledKeepAndExpectedOptionalRedraw(
            string ok, bool okEnabled, string cancel, bool cancelEnabled, bool style)
        {
            var matches = Style.GetMethod("IsLivePair", InternalStatic);
            Assert.That(matches.Invoke(null, new object[] { ok, okEnabled, cancel, cancelEnabled }), Is.EqualTo(style));
        }

        [TestCase(false, false, "Mulligan", "Draw a new hand")]
        [TestCase(true, false, "Keep hand", "Play this hand")]
        [TestCase(false, true, "Undo mulligan", "Redraw queued")]
        [TestCase(true, true, "Undo keep", "Keep queued")]
        public void DecisionLabelsDescribeWhatActivationWillDo(
            bool keep, bool queued, string title, string caption)
        {
            Assert.That(Style.GetMethod("DisplayTitle", InternalStatic).Invoke(null, new object[] { keep, queued }), Is.EqualTo(title));
            Assert.That(Style.GetMethod("Caption", InternalStatic).Invoke(null, new object[] { keep, queued }), Is.EqualTo(caption));
        }

        [TestCase(1280, 720)]
        [TestCase(1920, 1080)]
        public void FixedButtonsKeepClearOfEachOtherAndOpeningHandAtReferenceAspects(float width, float height)
        {
            float Read(string name) => (float)Style.GetField(name, InternalStatic).GetRawConstantValue();
            float scale = height / 1080;
            float cardWidth = Read("Width") * scale, cardHeight = Read("Height") * scale;
            float gap = Read("Gap") * scale;
            Assert.That(2 * cardWidth + gap, Is.LessThan(.92f * width));
            Assert.That(cardHeight, Is.GreaterThanOrEqualTo(44f));
            Assert.That(gap, Is.GreaterThanOrEqualTo(10f));
            float bottom = .19f * height - cardHeight / 2;
            float top = .19f * height + cardHeight / 2;
            Assert.That(bottom, Is.GreaterThan(Read("QueuedHintTop") * height), "Above the top of the queued helper text area");
            Assert.That(top, Is.LessThan(.32f * height), "Below opening hand");
        }
    }
}
