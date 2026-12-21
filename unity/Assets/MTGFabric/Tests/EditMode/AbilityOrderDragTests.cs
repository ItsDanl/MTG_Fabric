using System.Collections.Generic;
using System.Reflection;
using MTGFabric.Protocol;
using MTGFabric.UI;
using NUnit.Framework;

namespace MTGFabric.Tests
{
    public sealed class AbilityOrderDragTests
    {
        // Use the production helpers without exposing them outside the runtime assembly.
        static T Invoke<T>(string name, params object[] args)
        {
            var drag = typeof(RequestDialog).Assembly.GetType("MTGFabric.UI.AbilityOrderDrag", true);
            return (T)drag.GetMethod(name, BindingFlags.Static | BindingFlags.NonPublic).Invoke(null, args);
        }

        [TestCase(31, 0, 31, 11, 21)]
        [TestCase(11, 3, 21, 31, 11)]
        [TestCase(31, 1, 11, 31, 21)]
        [TestCase(11, 2, 21, 11, 31)]
        public void MovesTheExactOptionToTheRequestedGap(int id, int gap, int first, int second, int third)
        {
            // Option IDs are not display positions, and the UI never reverses Forge's order.
            var order = new List<int> { 11, 21, 31 };
            Assert.IsTrue(Invoke<bool>("TryMove", order, id, gap));
            Assert.That(order, Is.EqualTo(new[] { first, second, third }));
        }

        [TestCase(21, 1)]
        [TestCase(21, 2)]
        [TestCase(99, 1)]
        [TestCase(21, -1)]
        [TestCase(21, 4)]
        public void InvalidAndNoOpDropsPreserveTheDraft(int id, int gap)
        {
            var order = new List<int> { 11, 21, 31 };
            Assert.IsFalse(Invoke<bool>("TryMove", order, id, gap));
            Assert.That(order, Is.EqualTo(new[] { 11, 21, 31 }));
        }

        [Test]
        public void DuplicateDisplayTextAndSourceCardDoNotMergeDistinctOptions()
        {
            var request = new RequestMessage { kind = "order", options = { Ability(4), Ability(17) } };
            Assert.IsTrue(Invoke<bool>("IsAbilityOrder", request));
            var order = new List<int> { request.options[0].index, request.options[1].index };
            Assert.IsTrue(Invoke<bool>("TryMove", order, 17, 0));
            Assert.That(order, Is.EqualTo(new[] { 17, 4 }));
        }

        [TestCase("choose", "ability", 17)]
        [TestCase("chooseAbility", "ability", 17)]
        [TestCase("arrange", "ability", 17)]
        [TestCase("order", "card", 17)]
        [TestCase("order", "ability", -1)]
        [TestCase("order", "ability", 4)]
        public void NoneOfTheOtherRequestsOrAmbiguousIdsEnableAbilityDrag(string kind, string itemKind, int id)
        {
            var other = Ability(id);
            other.kind = itemKind;
            Assert.IsFalse(Invoke<bool>("IsAbilityOrder", new RequestMessage { kind = kind, options = { Ability(4), other } }));
        }

        [Test]
        public void OneOptionOrMalformedRowsHaveNoDragTarget()
        {
            Assert.IsFalse(Invoke<bool>("IsAbilityOrder", new RequestMessage { kind = "order", options = { Ability(4) } }));
            Assert.IsFalse(Invoke<bool>("IsAbilityOrder", new RequestMessage { kind = "order", options = { Ability(4), null } }));
            var duplicates = new List<int> { 4, 4, 17 };
            Assert.IsFalse(Invoke<bool>("TryMove", duplicates, 4, 3));
            Assert.That(duplicates, Is.EqualTo(new[] { 4, 4, 17 }));
        }

        [TestCase(90f, 0)]
        [TestCase(68f, 0)]
        [TestCase(67.9f, 1)]
        [TestCase(7f, 1)]
        [TestCase(-22f, 2)]
        [TestCase(-91f, 3)]
        public void RealRowMidpointsDefineTheGapEvenWithUnequalHeights(float pointer, int gap)
        {
            Assert.AreEqual(gap, Invoke<int>("Gap", new[] { 68f, 7f, -90f }, pointer));
        }

        [Test]
        public void InvalidOrUnlaidGeometryDoesNotOfferAFalseGap()
        {
            Assert.AreEqual(-1, Invoke<int>("Gap", new float[0], 0f));
            Assert.AreEqual(-1, Invoke<int>("Gap", new[] { 1f, 1f }, 0f));
            Assert.AreEqual(-1, Invoke<int>("Gap", new[] { 1f, 2f }, 10f));
            Assert.AreEqual(-1, Invoke<int>("Gap", new[] { 1f, float.NaN }, 10f));
            Assert.AreEqual(-1, Invoke<int>("Gap", new[] { 1f, -1f }, float.PositiveInfinity));
        }

        [TestCase(180f)]
        [TestCase(450f)]
        public void AutoScrollScalesAtEitherEdgeAndStopsInCenterOrOutside(float height)
        {
            float low = -height / 2, high = height / 2;
            float Speed(float y) => Invoke<float>("EdgeSpeed", y, low, high);
            Assert.Greater(Speed(high), Speed(high - 6f));
            Assert.Greater(Speed(high - 6f), 0);
            Assert.Less(Speed(low), Speed(low + 6f));
            Assert.Less(Speed(low + 6f), 0);
            Assert.That(Speed(high), Is.EqualTo(-Speed(low)).Within(.01f));
            Assert.AreEqual(0, Speed(0));
            Assert.AreEqual(0, Speed(high + 1f));
            Assert.AreEqual(0, Speed(low - 1f));

            // As scrolling toward end brings lower rows upward, an unchanged pointer can target another gap.
            Assert.AreEqual(1, Invoke<int>("Gap", new[] { 120f, -48f, -160f }, 0f));
            Assert.AreEqual(2, Invoke<int>("Gap", new[] { 198f, 30f, -82f }, 0f));
        }

        [Test]
        public void MissingViewportOrPointerDoesNotScroll()
        {
            Assert.AreEqual(0, Invoke<float>("EdgeSpeed", 0f, 0f, 0f));
            Assert.AreEqual(0, Invoke<float>("EdgeSpeed", float.NaN, -10f, 10f));
        }

        static RequestOption Ability(int index) =>
            new RequestOption { index = index, kind = "ability", cardId = 52, label = "Gain 1 life." };
    }
}