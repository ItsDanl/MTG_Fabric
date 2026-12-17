using System.Reflection;
using MTGFabric.Protocol;
using MTGFabric.UI;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace MTGFabric.Tests
{
    public sealed class CommanderLobbyPortraitFallbackTests
    {
        [Test]
        public void RetainedPublicCommanderStaysLiteralUntilTheSameLiveSeatHasArt()
        {
            var root = Ui.Rect(null, "Commander lobby fallback fixture");
            Texture2D pixels = null;
            try
            {
                root.gameObject.AddComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
                const BindingFlags StaticHidden = BindingFlags.Static | BindingFlags.NonPublic;
                var build = typeof(LobbyScreen).GetMethod("SeatPortraitFallback", StaticHidden);
                var paint = typeof(LobbyScreen).GetMethod("ApplySeatPortrait", StaticHidden);
                var face = Ui.Rect(root, "Live face");
                face.sizeDelta = new Vector2(136, 136);
                var seat = new LobbySeat { seat = 3, connected = false, deckName = "Deck", commander = "Atraxa, Praetors' Voice", bracket = 4 };
                var label = (TextMeshProUGUI)build.Invoke(null, new object[] { face, seat, false });
                var art = Ui.Rect(face, "Art").gameObject.AddComponent<RawImage>();
                art.enabled = false;
                paint.Invoke(null, new object[] { art, label, null });
                Assert.IsTrue(label.enabled);
                Assert.IsFalse(art.enabled);
                Assert.IsFalse(label.raycastTarget || label.richText || label.parseCtrlCharacters);
                Assert.AreEqual(new Vector2(114, 44), label.rectTransform.sizeDelta);
                Canvas.ForceUpdateCanvases();
                label.ForceMeshUpdate();
                Assert.AreEqual(seat.commander, label.text);
                Assert.AreEqual(seat.commander.Length, label.textInfo.characterCount);
                Assert.IsFalse(label.isTextTruncated);
                Assert.That(label.textBounds.size.x, Is.LessThanOrEqualTo(114));
                Assert.That(label.textBounds.size.y, Is.LessThanOrEqualTo(44));

                var oldFace = Ui.Rect(root, "Discarded face");
                var oldSeat = new LobbySeat { seat = 3, commander = "<b>Old</b>" };
                var oldLabel = (TextMeshProUGUI)build.Invoke(null, new object[] { oldFace, oldSeat, false });
                Assert.AreEqual("<b>Old</b>", oldLabel.text);
                Assert.IsFalse(oldLabel.richText);
                var oldArt = Ui.Rect(oldFace, "Art").gameObject.AddComponent<RawImage>();
                oldArt.enabled = false;
                oldFace.gameObject.SetActive(false);
                pixels = new Texture2D(1, 1);
                paint.Invoke(null, new object[] { oldArt, oldLabel, pixels });
                Assert.IsFalse(oldArt.enabled);
                Assert.IsTrue(label.enabled);

                paint.Invoke(null, new object[] { art, label, pixels });
                Assert.IsTrue(art.enabled);
                Assert.AreSame(pixels, art.texture);
                Assert.AreEqual(new Rect(.19f, .445f, .62f, .445f), art.uvRect);
                Assert.IsFalse(label.enabled);

                var empty = (TextMeshProUGUI)build.Invoke(null, new object[] { Ui.Rect(root, "Empty"), new LobbySeat(), true });
                var computer = (TextMeshProUGUI)build.Invoke(null, new object[] { Ui.Rect(root, "Computer"), new LobbySeat { ai = true }, false });
                Assert.AreEqual("?", empty.text);
                Assert.AreEqual("AI", computer.text);
            }
            finally
            {
                root.gameObject.SetActive(false);
                if (pixels != null) Object.Destroy(pixels);
                Object.Destroy(root.gameObject);
            }
        }
    }
}
