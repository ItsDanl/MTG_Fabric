using UnityEngine;
using UnityEngine.UI;

namespace MTGFabric.UI
{
    // Keep every choice on a grant/order/assignment row reachable without shrinking its controls below readable size.
    internal sealed class PopupChoiceStrip : MonoBehaviour
    {
        RectTransform port, content, thumb;
        ScrollRect scroll;
        internal static float WidthFor(float available, float preferred) => Mathf.Max(1,Mathf.Max(available,preferred));
        internal static RectTransform Create(RectTransform col,string name,float height,float spacing,int padding,bool flexible=false)
        {
            var panel = Ui.Round(Ui.Panel(col,name+" viewport",Theme.PanelLight));
            panel.gameObject.AddComponent<RectMask2D>();
            Ui.Size(panel,-1,height,1,flexible?1:0);
            var scroll = panel.gameObject.AddComponent<ScrollRect>();
            scroll.horizontal = true; scroll.vertical = false; scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.scrollSensitivity = Ui.ScrollSpeed;
            var content = Ui.Rect(panel.transform,name);
            content.anchorMin = Vector2.zero; content.anchorMax = Vector2.up; content.pivot = new Vector2(0,.5f);
            content.offsetMin = content.offsetMax = Vector2.zero;
            var layout = Ui.HRow(content,spacing,padding,TextAnchor.MiddleCenter);
            layout.childForceExpandHeight = layout.childForceExpandWidth = false;
            scroll.content=content; scroll.viewport=panel.rectTransform;
            var thumb=Ui.Panel(panel.transform,"Scroll position",Theme.Hex("#82929F"),false);
            thumb.rectTransform.anchorMin=thumb.rectTransform.anchorMax=thumb.rectTransform.pivot=Vector2.zero;
            thumb.gameObject.SetActive(false);
            var fit=panel.gameObject.AddComponent<PopupChoiceStrip>();
            fit.port=panel.rectTransform;fit.content=content;fit.scroll=scroll;fit.thumb=thumb.rectTransform;
            return content;
        }
        void LateUpdate()
        {
            if (port==null || content==null) return;
            float visible=port.rect.width;
            if (visible<=0) return;
            float width=WidthFor(visible,LayoutUtility.GetPreferredWidth(content));
            if (Mathf.Abs(content.rect.width-width)>.1f)
                content.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal,width);
            bool more=width>visible+1;
            if (thumb.gameObject.activeSelf!=more) thumb.gameObject.SetActive(more);
            if (!more) return;
            float thumbWidth=Mathf.Min(visible,Mathf.Max(24,visible*visible/width));
            thumb.sizeDelta=new Vector2(thumbWidth,3);
            thumb.anchoredPosition=new Vector2((visible-thumbWidth)*Mathf.Clamp01(scroll.horizontalNormalizedPosition),1);
        }
    }
}
