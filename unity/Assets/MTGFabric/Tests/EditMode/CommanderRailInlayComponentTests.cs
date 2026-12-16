using System.Reflection;
using MTGFabric.UI;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UI;

namespace MTGFabric.Tests
{
    public sealed class CommanderRailInlayComponentTests
    {
        [Test]
        public void OnlyBundledStoneGetsAnInertCutInsideTheReserve()
        {
            var type = typeof(TableScreen).Assembly.GetType("MTGFabric.UI.CommanderRailInlay", true);
            var place = type.GetMethod("Place", BindingFlags.Static | BindingFlags.NonPublic);
            var stone = typeof(CommanderTableSurface).GetProperty("Stone", BindingFlags.Static | BindingFlags.NonPublic);
            var mat = Ui.Panel(null, "Mat", Color.white, false);
            var other = Sprite.Create(Texture2D.whiteTexture, new Rect(0, 0, 1, 1), Vector2.one * .5f);
            try
            {
                var rt = mat.rectTransform;
                rt.sizeDelta = new Vector2(1920, 1080);
                Image Place() => (Image)place.Invoke(null, new object[] { mat, 312f, .555f, 140.44f, 139.12f });
                Assert.That(Place(), Is.Null);
                mat.sprite = other;
                Assert.That(Place(), Is.Null);
                Assert.That(rt.childCount, Is.Zero);
                mat.sprite = (Sprite)stone.GetValue(null);
                if (mat.sprite == null) Assert.Ignore("Stock stone not included in this build.");
                var cut = Place();
                Assert.That(cut.raycastTarget, Is.False);
                Assert.That(cut.GetComponent<LayoutElement>().ignoreLayout, Is.True);
                Assert.That(cut.transform.parent, Is.SameAs(rt));
                Assert.That(cut.rectTransform.offsetMin.x, Is.EqualTo(-312).Within(.01f));
                Assert.That(cut.rectTransform.offsetMin.y, Is.EqualTo(139.12f).Within(.01f));
                Assert.That(cut.rectTransform.offsetMax.x, Is.EqualTo(-132.44f).Within(.01f));
                Assert.That(cut.rectTransform.offsetMax.y, Is.EqualTo(8).Within(.01f));
                Assert.That(cut.rectTransform.anchorMax.y, Is.EqualTo(.555f));
                Assert.That(rt.sizeDelta, Is.EqualTo(new Vector2(1920, 1080)));
                Assert.That(mat.sprite, Is.SameAs(stone.GetValue(null)));
            }
            finally
            {
                Object.DestroyImmediate(mat.gameObject);
                Object.DestroyImmediate(other);
            }
        }
    }
}
