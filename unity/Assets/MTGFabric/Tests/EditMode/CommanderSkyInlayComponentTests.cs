using System.Reflection;
using MTGFabric.UI;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UI;
using Sky = MTGFabric.UI.CommanderSkyInlay.Mark;

namespace MTGFabric.Tests
{
    public sealed class CommanderSkyInlayComponentTests
    {
        [Test]
        public void SharedSeatUsesOneInertImageAndLeavesCardsAboveIt()
        {
            var place = typeof(CommanderSkyInlay).GetMethod("Place", BindingFlags.NonPublic | BindingFlags.Static);
            var board = Ui.Panel(null, "Board", Color.clear);
            var mat = Ui.Panel(board.transform, "Stock", Color.white, false);
            var cards = Ui.Panel(board.transform, "Cards", Color.white);
            try
            {
                var size = new Vector2(800, 360);
                mat.rectTransform.sizeDelta = size;
                Image stamp = null;
                void Show(Sky mark, bool shared = true) =>
                    stamp = (Image)place.Invoke(null, new object[] { stamp, shared ? mat : null, mark });
                Show(Sky.None);
                Assert.IsNull(stamp);
                Show(Sky.Sun);
                Assert.IsTrue(stamp.isActiveAndEnabled);
                Assert.IsFalse(stamp.raycastTarget);
                Assert.IsTrue(stamp.GetComponent<LayoutElement>().ignoreLayout);
                Assert.AreSame(mat.transform, stamp.transform.parent);
                Assert.Less(mat.transform.GetSiblingIndex(), cards.transform.GetSiblingIndex());
                Assert.AreEqual(Vector2.one * .5f, stamp.rectTransform.anchorMin);
                Assert.AreEqual(Vector2.one * .5f, stamp.rectTransform.anchorMax);
                Assert.AreEqual(Vector2.one * 128, stamp.rectTransform.sizeDelta);
                var image = stamp;
                var sun = stamp.sprite;
                Show(Sky.Crescent);
                Assert.AreNotSame(sun, stamp.sprite);
                Show(Sky.Crescent, false);
                Assert.IsFalse(stamp.enabled);
                mat.rectTransform.sizeDelta = new Vector2(128, 128);
                Show(Sky.Sun);
                Assert.IsFalse(stamp.enabled);
                mat.rectTransform.sizeDelta = size;
                Show(Sky.Sun);
                Assert.IsTrue(stamp.enabled);
                Assert.AreSame(image, stamp);
                Assert.AreSame(sun, stamp.sprite);
                Assert.AreEqual(1, mat.transform.childCount);
                Show(Sky.None);
                Assert.IsFalse(stamp.enabled);
                Assert.AreEqual(size, mat.rectTransform.sizeDelta);
            }
            finally { Object.DestroyImmediate(board.gameObject); }
        }
    }
}
