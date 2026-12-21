using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace MTGFabric.UI
{
    // Width-dependent TMP heights belong to the popup, not to the game state. Recalculate on resize only.
    internal sealed class PopupHeaderFit : MonoBehaviour
    {
        RectTransform col; TextMeshProUGUI title, detail;
        float priorW=-1, priorH=-1;
        int reserve;
        internal void Setup(RectTransform column, TextMeshProUGUI heading, TextMeshProUGUI note, int reserve=0)
        { col=column; title=heading; detail=note; this.reserve=reserve; LateUpdate(); }
        void LateUpdate()
        {
            if (col == null) return;
            var rt=(RectTransform)transform;
            float w=rt.rect.width-reserve, h=col.rect.height;
            if (w<=0 || h<=0 || (w==priorW && h==priorH)) return;
            priorW=w; priorH=h;
            float th=Mathf.Ceil(title.GetPreferredValues(title.text,w,0).y);
            Ui.Size(title,-1,th,1,0);
            if (detail != null) { float dh=Mathf.Ceil(detail.GetPreferredValues(detail.text,w,0).y); Ui.Size(detail,-1,dh,1,0); th+=dh+2; }
            Ui.Size(rt,-1,Mathf.Min(Mathf.Max(th+4,reserve > 0 ? 48 : 0),Mathf.Max(50,h*.28f)),1,0);
        }
    }

    internal sealed class PopupRowFit : MonoBehaviour
    {
        TextMeshProUGUI text, note;
        float prior = -1, reservedWidth, minimumHeight, verticalInset;
        bool fitChildren;

        internal void Setup(TextMeshProUGUI label, float reserved = 36, float minHeight = 52,
            float inset = 16, TextMeshProUGUI caption = null, bool setChildHeights = false)
        {
            text = label; note = caption; reservedWidth = reserved;
            minimumHeight = minHeight; verticalInset = inset; fitChildren = setChildHeights;
            LateUpdate();
        }

        void LateUpdate()
        {
            if (text == null) return;
            var rt = (RectTransform)transform;
            float width = rt.rect.width - reservedWidth;
            if (width <= 0 || width == prior) return;
            prior = width;
            float labelHeight = Height(text, width);
            float noteHeight = note == null ? 0 : Height(note, width);
            if (fitChildren)
            {
                Ui.Size(text, 0, labelHeight, 1, 0);
                if (note != null) Ui.Size(note, 0, noteHeight, 1, 0);
                if (text.transform.parent != transform)
                    Ui.Size((RectTransform)text.transform.parent, 0, labelHeight + noteHeight + (note == null ? 0 : 4), 1, 0);
            }
            Ui.Size(rt, -1, Mathf.Max(minimumHeight, labelHeight + noteHeight + verticalInset + (note == null ? 0 : 4)), 1, 0);
        }

        static float Height(TextMeshProUGUI label, float width) =>
            Mathf.Ceil(label.GetPreferredValues(label.text, width, 0).y);
    }
}
