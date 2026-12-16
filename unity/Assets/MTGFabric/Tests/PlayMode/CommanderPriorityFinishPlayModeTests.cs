using System.Reflection;
using MTGFabric.UI;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace MTGFabric.Tests
{
    public sealed class CommanderPriorityFinishPlayModeTests
    {
        [TestCase("End turn")]
        [TestCase("Pass this turn")]
        public void PriorityKeyReusesOneGrainAndResetsOnRelabel(string turn)
        {
            var paint = typeof(TableScreen).GetMethod("PaintPriorityPair", BindingFlags.NonPublic | BindingFlags.Static);
            var canvas = new GameObject("Priority keys", typeof(RectTransform), typeof(Canvas));
            canvas.GetComponent<Canvas>().renderMode = RenderMode.WorldSpace;
            try
            {
                int passes = 0, turns = 0;
                var ok = Ui.TableAction(Ui.Button(canvas.transform, "Pass", () => passes++, 25), false);
                var second = Ui.TableAction(Ui.Button(canvas.transform, turn, () => turns++, 16), false);
                var face = ok.GetComponent<Image>();
                var label = second.GetComponentInChildren<TextMeshProUGUI>();
                var colors = ok.colors;
                var secondaryColors = second.colors;
                face.rectTransform.sizeDelta = new Vector2(284, 68);
                var button = (RectTransform)second.transform;
                button.sizeDelta = new Vector2(284, 40);

                void Paint(bool brushed, bool larger) => paint.Invoke(null, new object[] { face, label, brushed, larger });
                Paint(true, true);
                Paint(true, true);
                var grain = face.transform.GetChild(0).GetComponent<Image>();
                Assert.That(grain.enabled, Is.True);
                Assert.That(grain.raycastTarget, Is.False);
                Assert.That(grain.GetComponent<LayoutElement>().ignoreLayout, Is.True);
                Assert.That(face.transform.childCount, Is.EqualTo(2));
                Assert.That(label.fontSize, Is.EqualTo(22));
                Assert.That(label.characterSpacing, Is.Zero);
                Assert.That(label.text, Is.EqualTo(turn));
                label.ForceMeshUpdate();
                Assert.That(label.isTextTruncated, Is.False);
                Assert.That(label.textInfo.lineCount, Is.EqualTo(1));

                Paint(false, true); // Main action returned to gold.
                Assert.That(grain.enabled, Is.False);
                Assert.That(label.fontSize, Is.EqualTo(22));
                Ui.SetLabel(second, new string('W', 60));
                Paint(true, true); // Refuse to enlarge a label that would not fit.
                Assert.That(label.fontSize, Is.EqualTo(16));
                Assert.That(grain.enabled, Is.True);
                Assert.That(face.transform.childCount, Is.EqualTo(2));

                Ui.SetLabel(second, "Clear blocks");
                Paint(false, false);
                Assert.That(grain.enabled, Is.False);
                Assert.That(label.fontSize, Is.EqualTo(16));
                Assert.That(label.characterSpacing, Is.EqualTo(1));
                Assert.That(label.rectTransform.offsetMin, Is.EqualTo(new Vector2(6, 2)));
                Assert.That(label.rectTransform.offsetMax, Is.EqualTo(new Vector2(-6, -2)));
                Assert.That(label.text, Is.EqualTo("Clear blocks"));
                Assert.That(ok.colors, Is.EqualTo(colors));
                Assert.That(second.colors, Is.EqualTo(secondaryColors));
                Assert.That(face.rectTransform.sizeDelta, Is.EqualTo(new Vector2(284, 68)));
                Assert.That(button.sizeDelta, Is.EqualTo(new Vector2(284, 40)));
                Assert.That(passes + turns, Is.Zero);
                ok.onClick.Invoke();
                second.onClick.Invoke();
                Assert.That((passes, turns), Is.EqualTo((1, 1)));
            }
            finally
            {
                canvas.SetActive(false);
                Object.Destroy(canvas);
            }
        }
    }
}
