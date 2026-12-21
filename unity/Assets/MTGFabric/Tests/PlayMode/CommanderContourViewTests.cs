using System.Reflection;
using MTGFabric.Game;
using MTGFabric.UI;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UI;

namespace MTGFabric.Tests
{
    public sealed class CommanderContourViewTests
    {
        // Decoration-only fixture: no network, images service, profile, or match startup.
        [Test, Explicit("Mounted Unity geometry; run in isolated graphical QA only.")]
        public void RimFollowsCardAndPortraitHaloSharesItsCentre()
        {
            var root=new GameObject("Contour fixture",typeof(RectTransform));
            try
            {
                var turn=Ui.Rect(root.transform,"Turn");
                var dock=typeof(CardWidget).Assembly.GetType("MTGFabric.UI.CommanderDockContour",true);
                var add=dock.GetMethod("Add",BindingFlags.Static|BindingFlags.NonPublic);
                add.Invoke(null,new object[]{turn,122.5f,171.5f,CardHighlight.Playable});
                var rim=turn.Find("Command card rim").GetComponent<Image>();
                Assert.False(rim.raycastTarget);
                Assert.False(rim.fillCenter);
                Assert.AreEqual(CardWidget.HighlightColor(CardHighlight.Playable),rim.color);
                Assert.That(rim.rectTransform.sizeDelta.x-122.5f,Is.EqualTo(rim.rectTransform.sizeDelta.y-171.5f).Within(.001f));
                Assert.That(rim.rectTransform.anchoredPosition,Is.EqualTo(Vector2.zero));
                turn.anchoredPosition=new Vector2(28,40);
                turn.localScale=Vector3.one*1.4f;
                Assert.That(Vector3.Distance(turn.position,rim.rectTransform.position),Is.LessThan(.001f));
                foreach (var state in new[]{CardHighlight.Selectable,CardHighlight.Chosen})
                    add.Invoke(null,new object[]{turn,122.5f,171.5f,state});
                Assert.AreEqual(1,turn.childCount);
                var ring=Ui.Rect(root.transform,"Portrait");
                ring.anchorMin=ring.anchorMax=ring.pivot=new Vector2(0,1);
                ring.sizeDelta=new Vector2(88,88);
                typeof(CommanderSeatInlay).GetMethod("Aura",BindingFlags.Static|BindingFlags.NonPublic)
                    .Invoke(null,new object[]{ring,Color.white});
                var aura=root.transform.Find("Glow").GetComponent<Image>();
                Assert.False(aura.raycastTarget);
                Assert.AreEqual(Image.Type.Simple,aura.type);
                Assert.That(Vector3.Distance(ring.TransformPoint(ring.rect.center),
                    aura.rectTransform.TransformPoint(aura.rectTransform.rect.center)),Is.LessThan(.001f));
                Assert.Less(aura.transform.GetSiblingIndex(),ring.GetSiblingIndex());
            }
            finally { Object.DestroyImmediate(root); }
        }
    }
}
