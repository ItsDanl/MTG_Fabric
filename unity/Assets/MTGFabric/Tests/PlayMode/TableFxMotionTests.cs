using System.Collections;
using System.Reflection;
using MTGFabric.Game;
using MTGFabric.Protocol;
using MTGFabric.UI;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.TestTools;

namespace MTGFabric.Tests
{
    public class TableFxMotionTests
    {
        // Override only the cached flag for these frames. Do not write to the player's preferences.
        static readonly FieldInfo Motion = typeof(Preferences).GetField("reducedMotion", BindingFlags.NonPublic | BindingFlags.Static);
        object savedMotion;
        float savedVolume;
        RectTransform layer;

        [SetUp]
        public void SetUp()
        {
            savedMotion = Motion.GetValue(null);
            savedVolume = Sfx.Volume;
            Sfx.Volume = 0;
            layer = (RectTransform)new GameObject("Test effects", typeof(RectTransform), typeof(Canvas)).transform;
        }

        [TearDown]
        public void TearDown()
        {
            Motion.SetValue(null, savedMotion);
            Sfx.Volume = savedVolume;
            Object.DestroyImmediate(layer.gameObject);
        }

        static void Reduced(bool value) => Motion.SetValue(null, value);

        static void CheckOverlay(Transform overlay)
        {
            var group = overlay.GetComponent<CanvasGroup>();
            Assert.IsFalse(group.blocksRaycasts);
            Assert.IsFalse(group.interactable);
            Assert.AreEqual(1, group.alpha);
        }

        static TMP_Text Text(Transform parent) => parent.Find("Text").GetComponent<TMP_Text>();

        [Test]
        public void ReducedCoinShowsTheConfirmedFaceAndPlayerOnTheFirstFrame()
        {
            Reduced(true);
            TableFx.Coin(layer, true, "You");
            var flip = layer.Find("Coin Flip");
            CheckOverlay(flip);
            Assert.AreEqual(Icons.Game(Icons.Crown), Text(flip.Find("Coin")).text);
            StringAssert.StartsWith("You flipped ", Text(flip).text);
            StringAssert.Contains("heads", Text(flip).text);
            Assert.AreEqual(1, Text(flip).alpha);
        }

        [UnityTest]
        public IEnumerator CoinInTheAirSettlesItsShadowAndDoesNotRestart()
        {
            Reduced(false);
            TableFx.Coin(layer, false, null);
            var flip = layer.Find("Coin Flip");
            var coin = (RectTransform)flip.Find("Coin");
            yield return null;
            yield return null;
            Assert.Greater(coin.anchoredPosition.y, 0);
            Assert.AreEqual(0, Text(flip).alpha);

            Reduced(true);
            yield return null;
            yield return null;
            Assert.AreEqual(Vector2.zero, coin.anchoredPosition);
            Assert.AreEqual(Vector3.one, coin.localScale);
            Assert.AreEqual(Vector3.one, flip.Find("Shadow").localScale);
            Assert.AreEqual(Icons.Game(Icons.Shield), Text(coin).text);
            Assert.AreEqual("Tails", Text(flip).text);
            Assert.AreEqual(1, Text(flip).alpha);
            Reduced(false);
            yield return null;
            Assert.AreEqual(Vector2.zero, coin.anchoredPosition);
        }

        [Test]
        public void ReducedDiceShowTheActualFacesAndCountAllResultsEvenBeyondEightDice()
        {
            Reduced(true);
            TableFx.Dice(layer, 6, new[] { 6, 2, 1, 1, 1, 1, 1, 1, 5 });
            var roll = layer.Find("Dice Roll");
            CheckOverlay(roll);
            Assert.AreEqual("6", Text(roll.Find("Die 1")).text);
            Assert.AreEqual("2", Text(roll.Find("Die 2")).text);
            Assert.AreEqual(Quaternion.identity, roll.Find("Die 1").localRotation);
            Assert.IsNull(roll.Find("Die 9"));
            StringAssert.Contains(">19</color>", Text(roll).text);
            StringAssert.Contains("9 dice", Text(roll).text);
            Assert.AreEqual(1, Text(roll).alpha);
        }

        [UnityTest]
        public IEnumerator ChangingMotionDuringASingleRollSettlesItWithoutInventingATotal()
        {
            Reduced(false);
            TableFx.Dice(layer, 20, new[] { 17 });
            var roll = layer.Find("Dice Roll");
            var die = (RectTransform)roll.Find("Die 1");
            Assert.Less(die.anchoredPosition.y, 0);
            Reduced(true);
            yield return null;
            yield return null;
            Assert.AreEqual(Vector2.zero, die.anchoredPosition);
            Assert.AreEqual(Quaternion.identity, die.localRotation);
            Assert.AreEqual("17", Text(die).text);
            Assert.IsEmpty(Text(roll).text);
        }

        [UnityTest]
        public IEnumerator MillSettlesAtTheGraveyardAndCannotTravelBackAfterAToggle()
        {
            var from = Ui.Rect(layer, "Library");
            var to = Ui.Rect(layer, "Graveyard");
            to.anchoredPosition = new Vector2(400, 100);
            // Face-down fixtures test identity without invoking the artwork fetcher.
            var card = new CardState { id = 71, faceDown = true };
            Reduced(false);
            MillFlight.Spawn(layer, card, from, to, 0);
            var mill = layer.Find("Mill 71");
            Assert.AreEqual(from.position, mill.position);
            Assert.IsTrue(mill.Find("Back").gameObject.activeSelf);

            Reduced(true);
            MillFlight.Spawn(layer, new CardState { id = 72, faceDown = true }, from, to, 0);
            var instant = layer.Find("Mill 72");
            CheckOverlay(instant);
            Assert.AreEqual(to.position, instant.position);
            Assert.IsFalse(instant.Find("Back").gameObject.activeSelf);
            yield return null;
            yield return null;
            Assert.AreEqual(to.position, mill.position);
            Assert.AreEqual(Quaternion.identity, mill.localRotation);
            Assert.IsFalse(mill.Find("Back").gameObject.activeSelf);
            Assert.AreSame(card, mill.GetComponentInChildren<CardWidget>().Card);

            Reduced(false);
            yield return null;
            Assert.AreEqual(to.position, mill.position);
            Assert.IsFalse(mill.Find("Back").gameObject.activeSelf);
        }
    }
}
