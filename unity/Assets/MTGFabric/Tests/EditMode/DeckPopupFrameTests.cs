using NUnit.Framework;
using System.Reflection;
using UnityEngine;
using MTGFabric.UI;

namespace MTGFabric.Tests
{
    public sealed class DeckPopupFrameTests
    {
        static Vector3 Fit(Vector2 view,float scale,Vector2 size,bool fill)
        {
            var type=typeof(MenuScreen).Assembly.GetType("MTGFabric.UI.DeckPopupFrame",true);
            return (Vector3)type.GetMethod("Compute",BindingFlags.NonPublic|BindingFlags.Static).Invoke(null,new object[]{view,scale,size,fill});
        }
        [TestCase(1920,1080)]
        [TestCase(1280,720)]
        [TestCase(1024,768)]
        [TestCase(720,1280)]
        [TestCase(2560,1080)]
        public void TransferAndSaveRemainInViewWithReadableButtons(int width,int height)
        {
            float canvasScale = Mathf.Min(width/1920f,height/1080f);
            var view = new Vector2(width/canvasScale,height/canvasScale);
            foreach (var size in new[]{ new Vector2(840,640),new Vector2(840,280),new Vector2(660,280),new Vector2(900,715) })
            {
                var f=Fit(view,canvasScale,size,false);
                Assert.Greater(f.x,0); Assert.Greater(f.y,0);
                Assert.Less(f.x*f.z*canvasScale,width); Assert.Less(f.y*f.z*canvasScale,height);
                Assert.GreaterOrEqual(18*f.z*canvasScale,13.5f,"Physical size of 18-unit secondary action");
                Assert.GreaterOrEqual(52*f.z*canvasScale,39f,"52-unit action hit height");
            }
        }

        [TestCase(1920,1080)]
        [TestCase(1280,720)]
        [TestCase(1024,768)]
        [TestCase(720,1280)]
        public void ChooserKeepsGuttersAndRoomForBothPanels(int width,int height)
        {
            float scale=Mathf.Min(width/1920f,height/1080f);
            var view=new Vector2(width/scale,height/scale);
            var f=Fit(view,scale,new Vector2(.92f,.91f),true);
            Assert.AreEqual(width*.92f,f.x*f.z*scale,.1f);
            Assert.AreEqual(height*.91f,f.y*f.z*scale,.1f);
            Assert.GreaterOrEqual(f.x*.29f,210,"Back and confirm footer remains in the sheet");
        }

        [TestCase(0,"SET:7","OTHER:1",true)]
        [TestCase(39,"SET:7","OTHER:1",true)]
        [TestCase(40,"SET:7","OTHER:1",false)]
        [TestCase(154,"set:7","SET:7",true)]
        [TestCase(154,"SET:7",null,false)]
        [TestCase(154,null,null,false)]
        public void PrintingPageKeepsOnlyFirstPageOrExactEquipped(int i,string p,string saved,bool include)
            => Assert.AreEqual(include,typeof(PrintingPicker).GetMethod("IncludePrinting",BindingFlags.NonPublic|BindingFlags.Static)
                .Invoke(null,new object[]{i,40,p,saved}));
    }
}
