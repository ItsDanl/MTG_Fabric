using System.Reflection;
using MTGFabric.Game;
using MTGFabric.UI;
using NUnit.Framework;
using UnityEngine;

namespace MTGFabric.Tests
{
    public sealed class CommanderTurnBannerPlayModeTests
    {
        [TestCase(true)]
        [TestCase(false)]
        public void LivePreferenceClearsOnlyTheCommanderSweep(bool commanderSeats)
        {
            // Synchronous test: override only the cached value, never the player's saved setting.
            var cache = typeof(Preferences).GetField("reducedMotion", BindingFlags.NonPublic | BindingFlags.Static);
            var apply = typeof(TurnBannerMotion).GetMethod("Apply", BindingFlags.NonPublic | BindingFlags.Instance);
            var saved = cache.GetValue(null);
            var scrim = Ui.Panel(null, "Turn test", Color.black, false);
            try
            {
                cache.SetValue(null, false);
                var band = Ui.Rect(scrim.transform, "Band");
                var text = Ui.Text(band, "SEAT 3'S TURN", 60);
                var group = scrim.gameObject.AddComponent<CanvasGroup>();
                var motion = scrim.gameObject.AddComponent<TurnBannerMotion>();
                motion.Sweep = Ui.Panel(band, "Sweep", Color.clear, false);
                motion.Glow = Ui.Panel(band, "Glow", new Color(1, 0, 0, 0.55f), false);
                motion.Init(scrim, band, text, group, 0.1f, commanderSeats);
                Assert.That(group.alpha, Is.Zero);

                void Sample(float age) => apply.Invoke(motion, new object[] { age });
                Sample(0.09f);
                Assert.That(motion.Sweep.color.a, Is.GreaterThan(0f));
                cache.SetValue(null, true);
                Sample(0.10f);
                if (!commanderSeats)
                {
                    Assert.That(motion.Sweep.color.a, Is.GreaterThan(0f));
                    Assert.That(text.rectTransform.anchoredPosition.x, Is.LessThan(0f));
                    return;
                }

                foreach (float age in new[] { 0.1f, 0.4f, 0.72f })
                {
                    Sample(age);
                    Assert.That(motion.Sweep.color.a, Is.Zero);
                    Assert.That(motion.Glow.color.a, Is.EqualTo(0.55f).Within(0.001f));
                    Assert.That(band.localScale, Is.EqualTo(Vector3.one));
                    Assert.That(text.transform.localScale, Is.EqualTo(Vector3.one));
                    Assert.That(text.rectTransform.anchoredPosition, Is.EqualTo(Vector2.zero));
                    Assert.That(text.characterSpacing, Is.EqualTo(6f));
                    Assert.That(text.text, Is.EqualTo("SEAT 3'S TURN"));
                    Assert.That(text.alpha, Is.EqualTo(1f));
                    Assert.That(group.alpha, Is.GreaterThan(0f));
                }
            }
            finally
            {
                cache.SetValue(null, saved);
                scrim.gameObject.SetActive(false);
                Object.Destroy(scrim.gameObject);
            }
        }
    }
}
