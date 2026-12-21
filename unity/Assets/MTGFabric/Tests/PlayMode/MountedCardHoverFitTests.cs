using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UI;
using MTGFabric.UI;

namespace MTGFabric.Tests
{
    public sealed class MountedCardHoverFitTests
    {
        static void Step(HoverLift lift, Vector2 pointer) =>
            typeof(HoverLift).GetMethod("Step", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(lift, new object[]{pointer, 1f});

        [Test, Explicit("Requires an authorized graphical Unity player; creates synthetic local UI only.")]
        public void TopOfScrollWindowKeepsPaintInsideWithoutMovingTheSlot()
        {
            var go = new GameObject("Synthetic hover viewport", typeof(RectTransform), typeof(Canvas));
            try
            {
                go.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
                var viewport = Ui.Rect(go.transform, "Visible window");
                viewport.sizeDelta = new Vector2(360,260);
                viewport.gameObject.AddComponent<RectMask2D>();
                var widget = CardWidget.CreateEmpty(viewport, 123, _=>{}, _=>{});
                var slot=(RectTransform)widget.transform;
                slot.sizeDelta=new Vector2(140,140);
                slot.anchoredPosition=new Vector2(0,95);
                var lift=slot.gameObject.AddComponent<HoverLift>();
                Canvas.ForceUpdateCanvases();
                var point=(Vector2)slot.position;
                lift.OnPointerEnter(null);
                Step(lift,point);
                Assert.That(widget.Lift.y, Is.EqualTo(-35).Within(.5f));
                Assert.That(slot.anchoredPosition,Is.EqualTo(new Vector2(0,95)));
                // Scrolling the entire slot out of the viewport must not lift an off-page card into view.
                slot.anchoredPosition = new Vector2(0,300);
                Step(lift,point);
                Assert.That(widget.Lift,Is.EqualTo(Vector2.zero));
                Assert.That(slot.anchoredPosition,Is.EqualTo(new Vector2(0,300)));
            }
            finally { Object.DestroyImmediate(go); }
        }
    }
}
