using System;
using System.Reflection;
using Object = UnityEngine.Object;
using MTGFabric.UI;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UI;

namespace MTGFabric.Tests
{
    public class CommanderUiMaterialTests
    {
        [Test]
        public void FinishStaysBehindContentAndReusesOneNonInteractiveLayer()
        {
            var texture = new Texture2D(128, 128) { wrapMode = TextureWrapMode.Repeat };
            var swatch = Sprite.Create(texture, new Rect(0, 0, 128, 128), Vector2.one * 0.5f);
            var tint = new Color(0.08f, 0.1f, 0.14f, 0.75f);
            var plate = Ui.Panel(null, "Plate", tint);
            plate.rectTransform.sizeDelta = new Vector2(240, 88);
            var name = Ui.Rect(plate.transform, "Existing Name");
            try
            {
                var finish = CommanderUiMaterial.Apply(plate, swatch, 8);
                Assert.NotNull(finish);
                Assert.AreSame(swatch, finish.sprite);
                Assert.AreEqual(Image.Type.Tiled, finish.type);
                Assert.AreEqual(tint, plate.color);
                Assert.IsTrue(plate.raycastTarget);
                Assert.IsFalse(finish.raycastTarget);
                Assert.IsTrue(finish.GetComponent<LayoutElement>().ignoreLayout);
                Assert.AreEqual(0, finish.transform.GetSiblingIndex());
                Assert.AreEqual(1, name.GetSiblingIndex());
                Assert.That(finish.color.a, Is.EqualTo(0.03f).Within(0.001f));
                Assert.AreEqual(Vector2.one * 8, finish.rectTransform.offsetMin);
                Assert.AreEqual(Vector2.one * -8, finish.rectTransform.offsetMax);
                CommanderUiMaterial.Clear(plate);
                Assert.IsFalse(finish.enabled);
                Assert.AreSame(finish, CommanderUiMaterial.Apply(plate, swatch, 8));
                Assert.IsTrue(finish.enabled);
                Assert.AreEqual(2, plate.transform.childCount);
            }
            finally
            {
                Object.DestroyImmediate(plate.gameObject);
                Object.DestroyImmediate(swatch);
                Object.DestroyImmediate(texture);
            }
        }

        [TestCase(true)]
        [TestCase(false)]
        public void ClampAndSpriteSheetInputsAreSkipped(bool subRect)
        {
            var texture = new Texture2D(128, 128) { wrapMode = subRect ? TextureWrapMode.Repeat : TextureWrapMode.Clamp };
            var swatch = Sprite.Create(texture, new Rect(0, 0, subRect ? 64 : 128, 128), Vector2.one * 0.5f);
            var tint = new Color(0.08f, 0.11f, 0.13f, 1);
            var plate = Ui.Panel(null, "Plate", tint);
            try
            {
                Assert.IsNull(CommanderUiMaterial.Apply(plate, swatch));
                Assert.AreEqual(0, plate.transform.childCount);
                Assert.AreEqual(tint, plate.color);
            }
            finally
            {
                Object.DestroyImmediate(plate.gameObject);
                Object.DestroyImmediate(swatch);
                Object.DestroyImmediate(texture);
            }
        }
    }

    public class CommanderEnamelSwatchTests
    {
        [Test]
        public void FallbackIsAQuietDeterministicTileRatherThanADirectionalGradient()
        {
            var method = typeof(CommanderUiMaterial).GetMethod("BrushedPixels", BindingFlags.Static | BindingFlags.NonPublic);
            Assert.NotNull(method);
            var grain = (Color32[])method.Invoke(null, null);
            CollectionAssert.AreEqual(grain, (Color32[])method.Invoke(null, null));
            Assert.AreEqual(64 * 64, grain.Length);
            int min = 255, max = 0, sum = 0, dx = 0, dy = 0, seam = 0;
            for (int y = 0; y < 64; y++)
                for (int x = 0; x < 64; x++)
                {
                    var pixel = grain[64 * y + x];
                    Assert.AreEqual(pixel.r, pixel.g);
                    Assert.AreEqual(pixel.g, pixel.b);
                    min = Math.Min(min, pixel.a);
                    max = Math.Max(max, pixel.a);
                    sum += pixel.a;
                    int h = Math.Abs(pixel.a - grain[64 * y + ((x + 1) & 63)].a);
                    dx += h;
                    dy += Math.Abs(pixel.a - grain[64 * ((y + 1) & 63) + x].a);
                    if (x == 63) seam += h;
                }
            Assert.That(max - min, Is.GreaterThan(128));
            Assert.That(sum / (double)grain.Length, Is.InRange(50, 80));
            Assert.That(dx, Is.LessThan(dy)); // fine horizontal brushing
            Assert.That(seam / 64.0, Is.InRange(dx / 4096.0 * 0.75, dx / 4096.0 * 1.25));

            var overlayAlpha = (float)typeof(CommanderUiMaterial).GetField("Opacity", BindingFlags.Static | BindingFlags.NonPublic)
                .GetRawConstantValue();
            // Dark Theme.Panel lift is bounded to six 8-bit levels even at the brightest fleck.
            Assert.Less((210 - 20) * overlayAlpha * max / 255.0, 6.0);
        }
    }
}
