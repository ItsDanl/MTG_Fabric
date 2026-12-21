using System.Collections;
using System.Linq;
using MTGFabric.UI;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace MTGFabric.Tests
{
    public sealed class PopupReadableWindowPlayModeTests
    {
        [UnityTest, Explicit("Mounted synthetic focus only, on separately approved disposable Unity host.")]
        public IEnumerator SelectingAClippedAnswerRevealsItWithoutSubmitting()
        {
            var host = new GameObject("Synthetic focus", typeof(RectTransform), typeof(Canvas), typeof(Image));
            var system = EventSystem.current;
            bool ownedSystem = system == null;
            if (ownedSystem) system = new GameObject("Synthetic focus event system", typeof(EventSystem)).GetComponent<EventSystem>();
            var previouslySelected = system.currentSelectedGameObject;
            try
            {
                var root = (RectTransform)host.transform;
                root.sizeDelta = new Vector2(450, 420);
                var row = Stage.Question(root, "Stacked answers", "", null);
                int clicks = 0;
                string line = string.Concat(Enumerable.Repeat("Unusually long answer ", 4));
                var first = Ui.Button(row, line, () => clicks++);
                var middle = Ui.Button(row, line, () => clicks++);
                var last = Ui.Button(row, line, () => clicks++);
                Stage.Answer(first, false); Stage.Answer(middle, false); Stage.Answer(last, true);
                yield return null;

                var scroll = row.GetComponentInParent<ScrollRect>();
                Canvas.ForceUpdateCanvases();
                scroll.verticalNormalizedPosition = 1;
                Assert.Greater(scroll.content.rect.height, scroll.viewport.rect.height);
                var lastRect = (RectTransform)last.transform;
                float Bottom() => scroll.viewport.InverseTransformPoint(lastRect.TransformPoint(new Vector3(0, lastRect.rect.yMin, 0))).y;
                Assert.Less(Bottom(), scroll.viewport.rect.yMin - 1);
                system.SetSelectedGameObject(last.gameObject);
                yield return null; Canvas.ForceUpdateCanvases();
                Assert.That(Bottom(), Is.GreaterThanOrEqualTo(scroll.viewport.rect.yMin - 1));
                Assert.AreSame(last.gameObject, system.currentSelectedGameObject);
                Assert.AreEqual(0, clicks);
            }
            finally
            {
                if (ownedSystem) Object.DestroyImmediate(system.gameObject);
                else if (system != null) system.SetSelectedGameObject(previouslySelected);
                Object.DestroyImmediate(host);
            }
        }

        [UnityTest, Explicit("Mounted synthetic layout only, on separately approved disposable Unity host.")]
        public IEnumerator LongCommanderNameStaysAboveTheSameEnabledAnswers()
        {
            var host = new GameObject("Synthetic question",typeof(RectTransform),typeof(Canvas),typeof(Image));
            try
            {
                var rt=(RectTransform)host.transform;
                rt.sizeDelta=new Vector2(730,420);
                var img=host.GetComponent<Image>();
                img.raycastTarget=false;
                const string name="Asmoranomardicadaistinaculdacar, Second of Two Very Long Commander Names";
                var row=Stage.Question(rt,"Send "+name+" to the command zone?","",name);
                int pick=-1;
                var no=Ui.Button(row,"Leave it",()=>pick=0);
                var yes=Ui.Button(row,"Command zone",()=>pick=1);
                Stage.Answer(no,false); Stage.Answer(yes,true);
                yield return null; Canvas.ForceUpdateCanvases();
                var sheet=rt.Find("Question");
                var title=sheet.GetComponentsInChildren<TextMeshProUGUI>().Single(t=>t.name=="Commander name");
                var body=sheet.Find("Body/Question text");
                var foot=sheet.Find("Answer area");
                Assert.AreEqual(name,title.text); Assert.IsFalse(title.richText);
                Assert.IsFalse(img.raycastTarget,"Table decision must leave the log available outside its bounds.");
                // Use view rectangles, not their scroll content (content can legitimately extend beyond the mask).
                Vector3[] corners=new Vector3[4];
                ((RectTransform)body).GetWorldCorners(corners); float bodyBottom=corners[0].y;
                ((RectTransform)foot).GetWorldCorners(corners); Assert.LessOrEqual(corners[1].y,bodyBottom);
                no.onClick.Invoke();Assert.AreEqual(0,pick);
                yes.onClick.Invoke();Assert.AreEqual(1,pick);
                Assert.AreEqual(no.transform.GetSiblingIndex()+1,yes.transform.GetSiblingIndex());
            }
            finally {Object.DestroyImmediate(host);}
        }
    }
}
