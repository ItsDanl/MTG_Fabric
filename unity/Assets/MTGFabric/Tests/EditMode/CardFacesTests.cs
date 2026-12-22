using MTGFabric.UI;
using NUnit.Framework;
using UnityEngine;

namespace MTGFabric.Tests
{
    public class CardFacesTests
    {
        [TestCase(412, 466), TestCase(108, 108), TestCase(168, 186), TestCase(337, 196), TestCase(434, 380)]
        public void AFaceAtTheEdgeOfThePictureStaysInView(float width, float height)
        {
            var face = CardFaces.Of("Kozilek, the Great Distortion").Value;
            var seen = CoverArt.Crop(626, 457, width, height, .7f, face);
            Assert.That(face.x, Is.InRange(seen.xMin + .1f * seen.width, seen.xMax - .1f * seen.width));
            Assert.That(1 - face.y, Is.InRange(seen.yMin + .1f * seen.height, seen.yMax));
            Assert.That(seen.xMin >= 0 && seen.yMin >= 0 && seen.xMax <= 1.0001f && seen.yMax <= 1.0001f, Is.True);
        }

        [Test]
        public void AnUnknownCardOrAnotherPrintingIsCroppedRoundItsMiddle()
        {
            Assert.IsNull(CardFaces.Of("Island"));
            Assert.IsNull(CardFaces.Of("Kozilek, the Great Distortion", "CMM#4"));
            Assert.That(CoverArt.Crop(626, 457, 412, 466, .7f).center.x, Is.EqualTo(.5f).Within(.001f));
        }
    }
}
