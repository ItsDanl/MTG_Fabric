using System.Collections;
using System.Reflection;
using MTGFabric.UI;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace MTGFabric.Tests
{
    [Explicit("Native synthetic geometry on a verified disposable graphics profile only.")]
    public class CombatCardTravelSurfaceTests
    {
        [UnityTest]
        public IEnumerator PaintOnlyProxyHitsTheSidePortraitThenReturnsWithoutTakingTheRealCardsInput()
        {
            var root=Ui.Rect(null,"Synthetic combat root");
            try
            {
                root.sizeDelta=new Vector2(1280,720);
                var source=Ui.Rect(root,"Public frame");source.sizeDelta=new Vector2(64,90);
                source.anchoredPosition=new Vector2(-320,-90);
                var face=Ui.Rect(source,"Art").gameObject.AddComponent<RawImage>();
                face.texture=Texture2D.whiteTexture;face.raycastTarget=false;
                var target=Ui.Rect(root,"Defending portrait");target.sizeDelta=new Vector2(80,80);
                target.anchoredPosition=new Vector2(370,136);
                var home=source.position;var center=target.position;
                int hit=0;Vector3 contact=default;
                CombatCardTravel.Show(root,source,target,"Visible fixture",true,0,()=>true,p=>{hit++;contact=p;});
                var fx=root.GetComponentInChildren<CombatCardTravel>(true);
                Assert.NotNull(fx);Assert.False(fx.GetComponent<CanvasGroup>().blocksRaycasts);
                foreach(var g in fx.GetComponentsInChildren<Graphic>(true)) Assert.False(g.raycastTarget);
                Assert.False(fx.GetComponentInChildren<GraphicRaycaster>(true));
                Assert.AreSame(root,source.parent);Assert.AreSame(root,target.parent);
                var start=typeof(CombatCardTravel).GetField("start",BindingFlags.NonPublic|BindingFlags.Instance);
                var tick=typeof(CombatCardTravel).GetMethod("LateUpdate",BindingFlags.NonPublic|BindingFlags.Instance);
                start.SetValue(fx,Anim.Now-CardWidget.StrikeHit-.012f);tick.Invoke(fx,null);
                Assert.AreEqual(1,hit);
                Assert.That((contact-center).magnitude,Is.EqualTo(40f).Within(.2f));
                if(!Anim.Reduced)
                {
                    Assert.That((fx.transform.position-contact).magnitude,Is.LessThan(1f));
                    tick.Invoke(fx,null);Assert.AreEqual(1,hit);
                    // Contact stays drawn for the rest of its frame. The trip home starts on a later one.
                    yield return null;
                    start.SetValue(fx,Anim.Now-CardWidget.StrikeLength+.018f);tick.Invoke(fx,null);
                    Assert.That((fx.transform.position-home).magnitude,Is.LessThan(24f));
                }
                Assert.AreEqual(home,source.position);Assert.AreEqual(center,target.position);
            }
            finally {Object.DestroyImmediate(root.gameObject);}
        }
        [Test]
        public void EarlyPumpPutsTheProxyAtContactWithoutWaitingForLateUpdate()
        {
            var root=Ui.Rect(null,"Synthetic lethal damage root");
            try
            {
                root.sizeDelta=new Vector2(1280,720);
                var source=Ui.Rect(root,"Source");source.sizeDelta=new Vector2(54,76);
                source.anchoredPosition=new Vector2(-195,-180);
                var target=Ui.Rect(root,"Target");target.sizeDelta=new Vector2(60,80);
                target.anchoredPosition=new Vector2(285,140);
                int strikes=0;Vector3 point=default;
                var visual=CombatCardTravel.Show(root,source,target,"Public fixture",false,0,()=>true,p=>{strikes++;point=p;});
                Assert.NotNull(visual);
                bool held=visual.ArriveBeforeBoard(Time.frameCount);
                Assert.AreEqual(!Anim.Reduced,held);
                Assert.AreEqual(1,strikes);
                if(held) Assert.That((visual.transform.position-point).magnitude,Is.LessThan(.001f));
                Assert.False(visual.ArriveBeforeBoard(Time.frameCount),"Same strike cannot hit twice");
            } finally {Object.DestroyImmediate(root.gameObject);}
        }
        [Test]
        public void AClippedEndpointOrInvalidViewCreatesNoProxy()
        {
            var root=Ui.Rect(null,"Synthetic combat root");
            try
            {
                root.sizeDelta=new Vector2(1280,720);var source=Ui.Rect(root,"Source");source.sizeDelta=new Vector2(50,70);
                var mask=Ui.Rect(root,"Viewport");mask.sizeDelta=new Vector2(100,100);mask.gameObject.AddComponent<RectMask2D>();
                var hidden=Ui.Rect(mask,"Off page");hidden.sizeDelta=new Vector2(60,80);hidden.anchoredPosition=new Vector2(90,0);
                CombatCardTravel.Show(root,source,hidden,"Visible fixture",false,0,()=>true,_=>Assert.Fail());
                Assert.Null(root.GetComponentInChildren<CombatCardTravel>(true));
                hidden.anchoredPosition=Vector2.zero;
                CombatCardTravel.Show(root,source,hidden,"Visible fixture",false,0,()=>false,_=>Assert.Fail());
                Assert.Null(root.GetComponentInChildren<CombatCardTravel>(true));
            } finally {Object.DestroyImmediate(root.gameObject);}
        }
        [Test]
        public void ACardDrawnOutsideItsRowOnPurposeStillStrikes()
        {
            var root=Ui.Rect(null,"Synthetic combat root");
            try
            {
                root.gameObject.AddComponent<Canvas>();
                root.sizeDelta=new Vector2(1280,720);var source=Ui.Rect(root,"Source");source.sizeDelta=new Vector2(50,70);
                source.anchoredPosition=new Vector2(-300,0);
                var viewport=Ui.Rect(root,"Viewport");viewport.sizeDelta=new Vector2(200,100);
                var mask=viewport.gameObject.AddComponent<RectMask2D>();
                var card=Ui.Rect(viewport,"Stepping out");card.sizeDelta=new Vector2(60,80);card.anchoredPosition=new Vector2(0,-25);
                CombatCardTravel Try()=>CombatCardTravel.Show(root,source,card,"Visible fixture",false,0,()=>true,_=>{});
                Assert.Null(Try(),"Cut by the row");
                mask.padding=new Vector4(0,-20,0,-20);
                Assert.NotNull(Try(),"The row leaves room for the step");
                mask.padding=Vector4.zero;
                card.gameObject.AddComponent<Canvas>().overrideSorting=true;
                Assert.NotNull(Try(),"Raised onto its own layer");
            } finally {Object.DestroyImmediate(root.gameObject);}
        }
    }
}
