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
}
