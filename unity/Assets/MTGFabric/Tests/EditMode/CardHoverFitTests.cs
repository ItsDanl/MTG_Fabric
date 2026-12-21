using NUnit.Framework;
using UnityEngine;
using MTGFabric.UI;

namespace MTGFabric.Tests
{
    public sealed class CardHoverFitTests
    {
        [TestCase(1280f,720f)]
        [TestCase(1920f,1080f)]
        [TestCase(1024f,768f)]
        [TestCase(2560f,1080f)]
        public void BothFaceAndCompanionFitAtEveryEdgeAndAfterResize(float w,float h)
        {
            var view = new Rect(8,8,w-16,h-16);
            var card = new Vector2(h*.5f*100/140,h*.5f);
            foreach (float columnHeight in new[]{80f,400f,1800f})
            {
                float scale=CardHoverFit.ColumnScale(view,card,new Vector2(330,columnHeight),14);
                Assert.That(columnHeight*scale, Is.LessThanOrEqualTo(view.height+.01f));
                foreach(float x in new[]{-w,0,w/2,w,w*2})
                foreach(float y in new[]{-h,0,h/2,h,h*2})
                foreach(bool prefer in new[]{false,true})
                {
                    var p=CardHoverFit.Place(view,new Vector2(x,y),card,330*scale,14,prefer,out bool right);
                    Assert.That(p.x-card.x/2,Is.GreaterThanOrEqualTo(view.xMin-.01f));
                    Assert.That(p.x+card.x/2,Is.LessThanOrEqualTo(view.xMax+.01f));
                    Assert.That(p.y-card.y/2,Is.GreaterThanOrEqualTo(view.yMin-.01f));
                    Assert.That(p.y+card.y/2,Is.LessThanOrEqualTo(view.yMax+.01f));
                    Assert.That(right?p.x+card.x/2+14+330*scale:p.x-card.x/2-14-330*scale,
                        Is.InRange(view.xMin-.01f,view.xMax+.01f));
                }
            }
        }

        [TestCase(0, 10)] [TestCase(90,-5)] [TestCase(-8,20)]
        public void AClippedOrRotatedFaceGetsAnInwardPaintOffset(float angle,float overshoot)
        {
            float radians=angle*Mathf.Deg2Rad;
            float x=Mathf.Abs(Mathf.Cos(radians))*100+Mathf.Abs(Mathf.Sin(radians))*140;
            float y=Mathf.Abs(Mathf.Cos(radians))*140+Mathf.Abs(Mathf.Sin(radians))*100;
            var view=new Rect(10,20,280,220);
            var face=new Rect(view.xMax-x+overshoot,view.yMax-y+overshoot,x,y);
            var delta=CardHoverFit.Nudge(view,face,new Vector2(0,22));
            face.position+=delta;
            Assert.That(CardHoverFit.ContainsFace(view,face),Is.True);
        }

        [Test] public void NestedScrollingAndPartialSourcesDontDisableTheInspector()
        {
            var screen = new Rect(0,0,1280,720);
            var view=CardHoverFit.Intersection(screen,new Rect(-20,520,580,280));
            Assert.That(view,Is.EqualTo(new Rect(0,520,560,200)));
            var full=new Rect(20,530,110,165);
            var partial=new Rect(20,650,110,165);
            Assert.That(CardHoverFit.ContainsFace(view,full),Is.True);
            Assert.That(CardHoverFit.ContainsFace(view,partial),Is.False);
            Assert.That(CardHoverFit.ContainsFace(CardHoverFit.Intersection(view,new Rect(800,0,50,50)),full),Is.False);
        }

        [Test] public void InBoundsOffsetAndPreferredSideAreUntouched()
        {
            var view=new Rect(-960,-540,1920,1080);
            var face=new Rect(-50,-70,100,140);
            Assert.That(CardHoverFit.Nudge(view,face,new Vector2(0,22)),Is.EqualTo(new Vector2(0,22)));
            foreach(bool want in new[]{false,true})
            {
                Assert.That(CardHoverFit.Place(view,Vector2.zero,new Vector2(200,280),330,14,want,out bool actual),Is.EqualTo(Vector2.zero));
                Assert.That(actual,Is.EqualTo(want));
            }
        }
    }
}
