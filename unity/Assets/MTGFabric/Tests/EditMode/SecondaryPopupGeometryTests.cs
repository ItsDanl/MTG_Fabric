using System.Reflection;
using MTGFabric.UI;
using NUnit.Framework;
using UnityEngine;

namespace MTGFabric.Tests
{
    public sealed class SecondaryPopupGeometryTests
    {
        static Vector2 Origin(Vector2 point, Vector2 canvas, Vector2 menu) =>
            (Vector2)typeof(CardDetails).Assembly.GetType("MTGFabric.UI.SecondaryPopupChrome",true)
                .GetMethod("ContextOrigin",BindingFlags.Static|BindingFlags.NonPublic)
                .Invoke(null,new object[]{point,canvas,menu});

        [TestCase(1280,720)]
        [TestCase(1920,1080)]
        [TestCase(1024,768)]
        [TestCase(480,300)]
        public void InventoryActionsStayInsideAllFourCorners(int w, int h)
        {
            var size = new Vector2(w,h);
            var box = new Vector2(Mathf.Min(336,w-12),Mathf.Min(536,h-12));
            for(int x=-1;x<=1;++x)
            for(int y=-1;y<=1;++y)
            {
                var p = Origin(new Vector2((w/2f-1)*x,(h/2f-1)*y),size,box);
                Assert.GreaterOrEqual(p.x,-w/2f+6);
                Assert.LessOrEqual(p.y,h/2f-6);
                Assert.LessOrEqual(p.x+box.x,w/2f-6);
                Assert.GreaterOrEqual(p.y-box.y,-h/2f+6);
            }
        }

        [Test]
        public void InteriorPointerRemainsExactMenuOrigin()
        {
            var pointer=new Vector2(53,27);
            Assert.AreEqual(pointer,Origin(pointer,new Vector2(1920,1080),new Vector2(336,172)));
        }
    }
}
