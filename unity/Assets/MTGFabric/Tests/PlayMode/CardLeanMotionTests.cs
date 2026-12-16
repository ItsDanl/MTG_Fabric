using System.Reflection;
using MTGFabric.Game;
using MTGFabric.UI;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UI;

namespace MTGFabric.Tests
{
    public class CardLeanMotionTests
    {
        static readonly FieldInfo Motion = typeof(Preferences).GetField("reducedMotion", BindingFlags.NonPublic | BindingFlags.Static);
        static readonly MethodInfo Update = typeof(CardWidget).GetMethod("Update", BindingFlags.NonPublic | BindingFlags.Instance);
        object savedMotion;
        GameObject root;
        CardWidget card;

        [SetUp]
        public void SetUp()
        {
            // Override only the cached value while stepping the fixture; no PlayerPrefs access.
            savedMotion = Motion.GetValue(null);
            root = new GameObject("Test table", typeof(RectTransform), typeof(Canvas));
            card = CardWidget.CreateEmpty(root.transform, 1, _ => { }, _ => { });
            ((RectTransform)card.transform).anchoredPosition = new Vector2(26, -38);
        }

        [TearDown]
        public void TearDown()
        {
            Motion.SetValue(null, savedMotion);
            Object.DestroyImmediate(root);
        }

        static void Reduced(bool value) => Motion.SetValue(null, value);
        void Step() => Update.Invoke(card, null);

        [TestCase(24)]
        [TestCase(-24)]
        public void ReducedMotionSnapsToBothSidesAttackPoseWithoutMovingTheSlot(int y)
        {
            Reduced(true);
            card.Lift = new Vector2(0, 8); // another visual pose should still compose with the lean
            var cell = (RectTransform)card.transform;
            var position = cell.anchoredPosition;
            var size = cell.sizeDelta;
            card.Lean = new Vector2(0, y);
            Step();
            Assert.AreEqual(new Vector2(0, y + 8), card.Motion.anchoredPosition);
            Assert.AreEqual(position, cell.anchoredPosition);
            Assert.AreEqual(size, cell.sizeDelta);
            Assert.IsTrue(card.GetComponent<Image>().raycastTarget);
            Assert.That(Vector3.Distance(cell.position, card.FlightPosition), Is.LessThan(0.02f));

            card.Lean = Vector2.zero;
            Step();
            Assert.AreEqual(card.Lift, card.Motion.anchoredPosition, "return immediately when authoritative combat clears");
        }

        [Test]
        public void MidSpringToggleSettlesAndDoesNotReplayStaleVelocity()
        {
            Reduced(false);
            card.Lean = new Vector2(0, 24);
            Step();
            Assert.That(card.Motion.anchoredPosition.y, Is.GreaterThanOrEqualTo(0).And.LessThan(24));

            Reduced(true);
            Step();
            Assert.AreEqual(card.Lean, card.Motion.anchoredPosition);

            Reduced(false);
            Step();
            Assert.AreEqual(card.Lean, card.Motion.anchoredPosition, "spring must have no remaining velocity");
            card.Lean = Vector2.zero;
            Step();
            Assert.That(card.Motion.anchoredPosition.y, Is.GreaterThan(0).And.LessThanOrEqualTo(24),
                "normal motion resumes on new pose changes");
        }
    }
}
