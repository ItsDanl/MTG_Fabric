using System.Reflection;
using MTGFabric.UI;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace MTGFabric.Tests
{
    public sealed class SecondaryPopupReadingTests
    {
        [Test,Explicit("Mounted layout only; requires isolated Unity QA.")]
        public void LongHeadingUsesScrollableContentWithoutCoveringTheActionBar()
        {
            var root=new GameObject("Popup fixture",typeof(RectTransform),typeof(Canvas));
            try
            {
                var rt=(RectTransform)root.transform;
                rt.sizeDelta=new Vector2(1080,720);
                var helper=typeof(CardDetails).Assembly.GetType("MTGFabric.UI.SecondaryPopupChrome",true);
                var make=helper.GetMethod("ReadingPane",BindingFlags.Static|BindingFlags.NonPublic);
                string heading=string.Concat(System.Linq.Enumerable.Repeat("A long commander name, ",40));
                object[] argv={rt,"Reading pane",heading,28f,Color.white,TextAlignmentOptions.TopLeft,null};
                var label=(TextMeshProUGUI)make.Invoke(null,argv);
                var view=(RectTransform)argv[6];
                Ui.Anchor(view,0,.2f,1,.35f);
                var actions=Ui.Rect(rt,"Actions");
                Ui.Anchor(actions,0,0,1,.15f);
                Canvas.ForceUpdateCanvases();
                var scroller=view.GetComponent<ScrollRect>();
                LayoutRebuilder.ForceRebuildLayoutImmediate(scroller.content);
                Assert.AreEqual(heading,label.text);
                Assert.AreEqual(TextWrappingModes.Normal,label.textWrappingMode);
                Assert.AreEqual(TextOverflowModes.Overflow,label.overflowMode);
                Assert.IsNotNull(view.GetComponent<RectMask2D>());
                Assert.IsTrue(scroller.vertical);
                Assert.Greater(label.GetPreferredValues(heading,view.rect.width,0).y, view.rect.height);
                Assert.IsFalse(actions.IsChildOf(scroller.content));
                Assert.Greater(view.anchorMin.y,actions.anchorMax.y);
            }
            finally { Object.DestroyImmediate(root); }
        }

        [Test,Explicit("Mounted scroll indicators; requires isolated Unity QA.")]
        public void ReadingCueShowsOnlyUnseenDirectionsWithoutTakingInput()
        {
            var root = new GameObject("Title overflow fixture",typeof(RectTransform),typeof(Canvas));
            try
            {
                var view = Ui.ScrollList(root.transform,"Title",out var scroll);
                var pane = scroll.viewport;
                pane.anchorMin = pane.anchorMax = new Vector2(.5f,.5f);
                pane.sizeDelta = new Vector2(320,100);
                Object.DestroyImmediate(view.GetComponent<ContentSizeFitter>());
                Object.DestroyImmediate(view.GetComponent<VerticalLayoutGroup>());
                view.sizeDelta = new Vector2(0,300);
                var assembly = typeof(CardDetails).Assembly;
                assembly.GetType("MTGFabric.UI.DeckPopupFrame",true)
                    .GetMethod("IndicateOverflow",BindingFlags.Static|BindingFlags.NonPublic)
                    .Invoke(null,new object[]{scroll});
                var progressType = assembly.GetType("MTGFabric.UI.DeckReadingProgress",true);
                var progress = pane.GetComponent(progressType);
                var late = progressType.GetMethod("LateUpdate",BindingFlags.Instance|BindingFlags.NonPublic);
                var rail = pane.Find("Title scroll cue");
                var above = rail.Find("More title above").gameObject;
                var below = rail.Find("More title below").gameObject;
                Assert.AreEqual(0,rail.GetComponentsInChildren<Selectable>(true).Length);
                foreach (var g in rail.GetComponentsInChildren<Graphic>(true)) Assert.IsFalse(g.raycastTarget);

                Canvas.ForceUpdateCanvases();
                void At(float position, bool up, bool down)
                {
                    scroll.verticalNormalizedPosition = position;
                    late.Invoke(progress,null);
                    Assert.IsTrue(rail.gameObject.activeSelf);
                    Assert.AreEqual(up, above.activeSelf);
                    Assert.AreEqual(down, below.activeSelf);
                }
                At(1,false,true);
                At(.5f,true,true);
                At(0,true,false);
                view.sizeDelta = new Vector2(0,80);
                Canvas.ForceUpdateCanvases();
                late.Invoke(progress,null);
                Assert.IsFalse(rail.gameObject.activeSelf,"Short text needs no scroll hint.");
            }
            finally { Object.DestroyImmediate(root); }
        }
    }
}
