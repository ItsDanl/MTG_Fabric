using MTGFabric.Game;
using MTGFabric.UI;
using NUnit.Framework;
using UnityEngine;

namespace MTGFabric.Tests
{
    /// <summary>Reduced motion (M1.3a): saved, and decorative effects step aside while information stays.</summary>
    public class ReducedMotionTests
    {
        bool saved;
        GameObject root;

        [SetUp] public void Remember() { saved = Preferences.ReducedMotion; root = new GameObject("Layer", typeof(RectTransform)); }
        [TearDown] public void Restore() { Preferences.ReducedMotion = saved; Object.DestroyImmediate(root); }

        [Test]
        public void SettingIsSavedAndReadByTheAnimationClock()
        {
            Preferences.ReducedMotion = true;
            Assert.AreEqual(1, PlayerPrefs.GetInt("reducedMotion"));
            Assert.IsTrue(Anim.Reduced);
            Preferences.ReducedMotion = false;
            Assert.IsFalse(Anim.Reduced);
        }

        [Test]
        public void DecorativeEffectsAreSkipped()
        {
            var layer = (RectTransform)root.transform;
            Preferences.ReducedMotion = true;
            Sparks.Burst(layer, Vector3.zero, Color.red, 12, 40, 10);
            ScreenShake.Play(layer, 8);
            Assert.AreEqual(0, layer.childCount, "no sparks");
            Assert.IsNull(root.GetComponent<ScreenShake>(), "no shake");

            Preferences.ReducedMotion = false;
            Sparks.Burst(layer, Vector3.zero, Color.red, 3, 40, 10);
            Assert.AreEqual(3, layer.childCount, "standard mode keeps them");
        }
    }
}
