using System.Reflection;
using MTGFabric.UI;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace MTGFabric.Tests
{
    public sealed class CommanderAwayTypographyTests
    {
        [Test]
        public void WideNameEllipsizesWithoutTakingSpaceFromRejoinStatusOrExactTimer()
        {
            var root = Ui.Rect(null, "Away banner typography fixture");
            try
            {
                root.gameObject.AddComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
                var build = typeof(AwayBanner).GetMethod("CommanderInfo", BindingFlags.Static | BindingFlags.NonPublic);
                var timer = (TextMeshProUGUI)build.Invoke(null, new object[] { root, new string('W', 24) });
                var info = (RectTransform)timer.transform.parent;
                info.sizeDelta = new Vector2(380, 36);
                Assert.AreEqual(380, info.GetComponent<LayoutElement>().preferredWidth);
                var name = info.Find("Away player").GetComponent<TextMeshProUGUI>();
                var status = info.Find("Rejoin status").GetComponent<TextMeshProUGUI>();
                Canvas.ForceUpdateCanvases();
                name.ForceMeshUpdate();
                status.ForceMeshUpdate();
                Assert.IsTrue(name.isTextTruncated);
                Assert.IsFalse(name.richText);
                Assert.AreEqual("Waiting to rejoin", status.text);
                Assert.That(status.textBounds.size.x, Is.LessThanOrEqualTo(status.rectTransform.rect.width));
                Assert.IsFalse(name.raycastTarget || status.raycastTarget || timer.raycastTarget);
                foreach (string time in new[] { "2:13", "101:59", "35791394:07" })
                {
                    timer.text = time;
                    timer.ForceMeshUpdate();
                    Assert.AreEqual(time.Length, timer.textInfo.characterCount);
                    Assert.IsFalse(timer.isTextTruncated);
                    Assert.That(timer.textBounds.size.x, Is.LessThanOrEqualTo(timer.rectTransform.rect.width));
                }
            }
            finally
            {
                root.gameObject.SetActive(false);
                Object.Destroy(root.gameObject);
            }
        }
    }
}
