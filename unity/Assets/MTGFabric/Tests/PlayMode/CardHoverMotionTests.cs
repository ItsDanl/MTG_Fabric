using System.Reflection;
using MTGFabric.Game;
using MTGFabric.UI;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace MTGFabric.Tests
{
    public class CardHoverMotionTests
    {
        const BindingFlags Instance = BindingFlags.NonPublic | BindingFlags.Instance;
        static readonly FieldInfo Motion = typeof(Preferences).GetField("reducedMotion", BindingFlags.NonPublic | BindingFlags.Static);
        object savedMotion;
        RectTransform hand;

        [SetUp]
        public void SetUp()
        {
            savedMotion = Motion.GetValue(null);
            hand = (RectTransform)new GameObject("Test hand", typeof(RectTransform), typeof(Canvas)).transform;
            hand.sizeDelta = new Vector2(600, 160);
        }

        [TearDown]
        public void TearDown()
        {
            Motion.SetValue(null, savedMotion);
            Object.DestroyImmediate(hand.gameObject);
        }

        // Step the real Update with a sandboxed preference flag; do not read or write PlayerPrefs.
        static void Reduced(bool value) => Motion.SetValue(null, value);
        static void Call(MonoBehaviour target, string method) => target.GetType().GetMethod(method, Instance).Invoke(target, null);
        CardWidget Card(int id, float centre)
        {
            var card = CardWidget.CreateEmpty(hand, id, _ => { }, _ => { });
            var cell = (RectTransform)card.transform;
            cell.sizeDelta = new Vector2(140, 140);
            cell.anchoredPosition = new Vector2(centre, 0);
            Ui.Rect(card.Motion, "Pose");
            return card;
        }

        [Test]
        public void ReducedHandKeepsItsHoverPoseSortingAndHitCellAndSnapsBack()
        {
            Reduced(true);
            var card = Card(1, -80);
            var cell = (RectTransform)card.transform;
            var pose = (RectTransform)card.Motion.Find("Pose");
            HandCard.Attach(card, hand, 0, 2, () => Assert.Fail("hover played a card"), _ => Assert.Fail("hover reordered a card"), true);
            var handCard = card.GetComponent<HandCard>();
            Call(handCard, "Update");
            var basePosition = pose.anchoredPosition;
            var baseRotation = pose.localRotation;
            Assert.Greater(basePosition.y, 0, "playability still raises the resting card");
            Assert.Greater(Quaternion.Angle(baseRotation, Quaternion.identity), 0, "the fan is still visible");
            handCard.OnPointerEnter(null);
            Call(handCard, "Update");
            Assert.AreEqual(new Vector2(0, HandCard.HoverLift), pose.anchoredPosition);
            Assert.AreEqual(Vector3.one * HandCard.HoverScale, pose.localScale);
            Assert.AreEqual(Quaternion.identity, pose.localRotation);
            Assert.AreEqual(new Vector2(-80, 0), cell.anchoredPosition);
            Assert.AreEqual(new Vector2(140, 140), cell.sizeDelta);
            Assert.IsTrue(card.GetComponent<Image>().raycastTarget);
            Assert.IsTrue(card.GetComponent<Canvas>().overrideSorting);

            handCard.OnPointerExit(null);
            Call(handCard, "Update");
            Assert.That(Vector2.Distance(basePosition, pose.anchoredPosition), Is.LessThan(0.01f));
            Assert.AreEqual(Vector3.one, pose.localScale);
            Assert.AreEqual(baseRotation, pose.localRotation);
            Assert.IsFalse(card.GetComponent<Canvas>().overrideSorting);
        }

        [Test]
        public void MotionSwitchSettlesAnAlreadyStartedHandPoseImmediately()
        {
            Reduced(false);
            var card = Card(1, 0);
            var pose = (RectTransform)card.Motion.Find("Pose");
            HandCard.Attach(card, hand, 0, 1, () => { }, _ => { });
            var handCard = card.GetComponent<HandCard>();
            handCard.OnPointerEnter(null);
            Call(handCard, "Update");
            Assert.That(pose.anchoredPosition.y, Is.GreaterThanOrEqualTo(0).And.LessThan(HandCard.HoverLift));
            Assert.That(pose.localScale.y, Is.GreaterThanOrEqualTo(1).And.LessThan(HandCard.HoverScale));

            Reduced(true);
            Call(handCard, "Update");
            Assert.AreEqual(HandCard.HoverLift, pose.anchoredPosition.y);
            Assert.AreEqual(HandCard.HoverScale, pose.localScale.y);

            Reduced(false);
            handCard.OnPointerExit(null);
            Call(handCard, "Update");
            Assert.That(pose.anchoredPosition.y, Is.GreaterThan(0).And.LessThanOrEqualTo(HandCard.HoverLift));
        }

        [Test]
        public void LoweredSelectionRemainsVisibleWhenMotionIsTurnedOffMidStep()
        {
            Reduced(false);
            var card = Card(2, 0);
            var lift = card.gameObject.AddComponent<HoverLift>();
            lift.Lowered = true;
            float target = -((RectTransform)card.transform).rect.height * 0.18f;
            Call(lift, "Update");
            Assert.That(card.Lift.y, Is.GreaterThan(target).And.LessThanOrEqualTo(0));

            Reduced(true);
            Call(lift, "Update");
            Assert.AreEqual(target, card.Lift.y);
            lift.Lowered = false;
            Call(lift, "Update");
            Assert.AreEqual(Vector2.zero, card.Lift);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void HandDragStillTracksThePointerAndReleasedInputReordersInBothModes(bool reduced)
        {
            Reduced(reduced);
            var card = Card(5, -80);
            var right = Card(6, 80);
            var p = (RectTransform)card.Motion.Find("Pose");
            var rp = (RectTransform)right.Motion.Find("Pose");
            int reorder = -1, plays = 0;
            HandCard.Attach(card, hand, 0, 2, () => plays++, i => reorder = i);
            HandCard.Attach(right, hand, 1, 2, () => Assert.Fail("wrong card"), _ => Assert.Fail("wrong card"));
            var drag = card.GetComponent<HandCard>();
            var other = right.GetComponent<HandCard>();
            var screen = RectTransformUtility.WorldToScreenPoint(null, hand.TransformPoint(new Vector2(160, 0)));
            var input = new PointerEventData(null) { position = screen };

            drag.OnPointerDown(input);
            Assert.IsTrue(HandCard.Held, "hover preview remains suppressed while held");
            drag.OnBeginDrag(input);
            Call(drag, "Update");
            Call(other, "Update");
            Assert.That(p.anchoredPosition.x, Is.EqualTo(240).Within(0.01f));
            if (reduced) Assert.That(rp.anchoredPosition.x, Is.EqualTo(-160).Within(0.01f));
            else Assert.That(rp.anchoredPosition.x, Is.GreaterThan(-160).And.LessThanOrEqualTo(0));

            drag.OnEndDrag(input);
            Assert.AreEqual(1, reorder);
            Assert.AreEqual(0, plays);
            Assert.IsFalse(HandCard.Held);
            if (reduced)
            {
                Call(drag, "Update");
                Call(other, "Update");
                Assert.AreEqual(0, p.anchoredPosition.x);
                Assert.AreEqual(0, rp.anchoredPosition.x);
            }
        }

        [Test]
        public void DragOffHandDispatchesOnePlayAndSnapsHomeWhenItIsRefused()
        {
            Reduced(true);
            var card = Card(5, 0);
            var pose = (RectTransform)card.Motion.Find("Pose");
            int plays = 0;
            HandCard.Attach(card, hand, 0, 1, () => plays++, _ => Assert.Fail("cast drag reordered"));
            var drag = card.GetComponent<HandCard>();
            var screen = RectTransformUtility.WorldToScreenPoint(null, hand.TransformPoint(new Vector2(20, 170)));
            var input = new PointerEventData(null) { position = screen };
            drag.OnPointerDown(input);
            drag.OnBeginDrag(input);
            drag.OnEndDrag(input);
            Call(drag, "Update");
            Assert.AreEqual(1, plays);
            Assert.IsFalse(HandCard.Held);
            Assert.IsTrue(drag.PlayHeld);
            Assert.That(pose.anchoredPosition.y, Is.EqualTo(170).Within(0.01f));

            drag.ReleasePlay();
            Call(drag, "Update");
            Assert.IsFalse(drag.PlayHeld);
            Assert.AreEqual(Vector2.zero, pose.anchoredPosition);
            Assert.AreEqual(1, plays);
        }
    }
}
