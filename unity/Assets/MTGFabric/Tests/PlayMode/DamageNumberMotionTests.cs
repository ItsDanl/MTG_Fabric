using System.Linq;
using System.Reflection;
using MTGFabric.Game;
using MTGFabric.UI;
using NUnit.Framework;
using TMPro;
using UnityEngine;

namespace MTGFabric.Tests
{
    public class DamageNumberMotionTests
    {
        const BindingFlags Instance = BindingFlags.NonPublic | BindingFlags.Instance;
        static readonly FieldInfo Motion = typeof(Preferences).GetField("reducedMotion", BindingFlags.NonPublic | BindingFlags.Static);
        static readonly FieldInfo Age = typeof(FloatingNumber).GetField("age", Instance);
        static readonly FieldInfo LeaveAge = typeof(FloatingNumber).GetField("leaveAge", Instance);
        static readonly MethodInfo Update = typeof(FloatingNumber).GetMethod("Update", Instance);
        object savedMotion;
        RectTransform layer;

        [SetUp]
        public void SetUp()
        {
            savedMotion = Motion.GetValue(null);
            layer = (RectTransform)new GameObject("Test damage labels", typeof(RectTransform), typeof(Canvas)).transform;
        }

        [TearDown]
        public void TearDown()
        {
            Motion.SetValue(null, savedMotion);
            Object.DestroyImmediate(layer.gameObject);
        }

        static void Reduced(bool value) => Motion.SetValue(null, value);
        static void Step(FloatingNumber number) => Update.Invoke(number, null);
        static TMP_Text Label(FloatingNumber number) => number.GetComponent<TMP_Text>();

        [Test]
        public void FirstFrameKeepsFourConfirmedLifeChangesAtTheirOwnSeatAnchors()
        {
            Reduced(true);
            var at = new[] { new Vector3(160, 800), new Vector3(640, 800), new Vector3(1100, 800), new Vector3(160, 200) };
            var amount = new[] { -4, -9, 2, 12 };
            var results = at.Select((p, i) => FloatingNumber.Spawn(layer, p, amount[i], 92)).ToArray();
            for (int i = 0; i < results.Length; i++)
            {
                var n = results[i];
                Step(n);
                Assert.AreEqual(at[i], n.transform.position);
                Assert.AreEqual(Vector3.one, n.transform.localScale);
                string expected = (amount[i] > 0 ? "+" : "") + amount[i];
                foreach (var part in n.GetComponentsInChildren<TMP_Text>())
                {
                    Assert.AreEqual(expected, part.text);
                    Assert.IsFalse(part.raycastTarget);
                }
            }
        }

        [Test]
        public void MidRiseToggleKeepsTheCurrentVisiblePositionAndCoalescesThere()
        {
            Reduced(false);
            var anchor = new Vector3(165, 300);
            var number = FloatingNumber.Spawn(layer, anchor, -3, 92, 40);
            Age.SetValue(number, 0.1f);
            Step(number);
            var current = number.transform.position;
            Assert.Greater(current.y, anchor.y, "normal rise should already be visible");

            Reduced(true);
            Step(number);
            Assert.AreEqual(current, number.transform.position);
            Assert.AreEqual(Vector3.one, number.transform.localScale);

            Reduced(false);
            number.Retext("-8");
            Step(number);
            Assert.AreEqual(current, number.transform.position);
            Assert.AreEqual(Vector3.one, number.transform.localScale);
            foreach (var part in number.GetComponentsInChildren<TMP_Text>()) Assert.AreEqual("-8", part.text);
        }

        [Test]
        public void StaticResultsHaveTheSameFadeAndStillExpireOnCardDeparture()
        {
            var source = Ui.Rect(layer, "Visible card");
            source.position = new Vector3(200, 270);
            var anchor = source.position + new Vector3(0, 15);
            Reduced(true);
            var stationary = FloatingNumber.Spawn(layer, anchor, -7);
            stationary.Follow(source);
            Reduced(false);
            var normal = FloatingNumber.Spawn(layer, anchor, -7);
            Age.SetValue(stationary, 0.82f);
            Age.SetValue(normal, 0.82f);
            Step(stationary);
            Step(normal);
            Assert.That(Label(stationary).alpha, Is.InRange(0.01f, 0.99f));
            Assert.AreEqual(Label(normal).alpha, Label(stationary).alpha, "the normal reading window and fade remain");
            Assert.AreEqual(anchor, stationary.transform.position);

            source.position += new Vector3(200, 0);
            Step(stationary);
            Assert.That((float)LeaveAge.GetValue(stationary), Is.GreaterThanOrEqualTo(0), "same short fade when the card leaves");
            Assert.AreEqual(anchor, stationary.transform.position, "do not chase a card that has left its visible anchor");
            Assert.AreEqual(Vector3.one, stationary.transform.localScale, "departing result fades without a second motion");
        }
    }
}
