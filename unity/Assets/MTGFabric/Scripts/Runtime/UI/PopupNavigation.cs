using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace MTGFabric.UI
{
    // The stock EventSystem intentionally does not dispatch navigation in a game.
    // A caller supplies ONLY its current topmost popup; it retains Escape, text editing and all game rules.
    internal sealed class PopupNavigation
    {
        RectTransform scope, frame;
        MoveDirection held;
        float repeatAt;
        bool waitNeutral, wasTyping;
        static int claimedFrame = -1;
        internal static bool ClaimedThisFrame => claimedFrame == Time.frameCount;
        internal static void ClaimFrame() => claimedFrame = Time.frameCount;
        readonly List<Selectable> choices = new List<Selectable>(24);
        readonly Vector3[] corners = new Vector3[4];

        internal static MoveDirection Axis(float x, float y)
        {
            if (Mathf.Max(Mathf.Abs(x), Mathf.Abs(y)) < .55f) return MoveDirection.None;
            return Mathf.Abs(x) >= Mathf.Abs(y) ? (x < 0 ? MoveDirection.Left : MoveDirection.Right)
                                                : (y < 0 ? MoveDirection.Down : MoveDirection.Up);
        }

        internal static bool HasNavigationGesture =>
            Input.GetButtonDown("Submit") || Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter) ||
            Input.GetKeyDown(KeyCode.Space) || Input.GetKeyDown(KeyCode.Tab) ||
            Axis(Input.GetAxisRaw("Horizontal"), Input.GetAxisRaw("Vertical")) != MoveDirection.None;

        internal static bool CanLeaveField(bool singleLine, bool control) => singleLine || control;

        internal static int Step(int count, int index, int delta) =>
            count == 0 ? -1 : (index + count + delta) % count;

        internal bool Tick(RectTransform surface, Selectable initial = null, bool preserveDirectDefault = false)
        {
            var es = EventSystem.current;
            if (surface == null || !surface.gameObject.activeInHierarchy || es == null || es.sendNavigationEvents)
            { Reset(); return false; }
            var axis = Axis(Input.GetAxisRaw("Horizontal"), Input.GetAxisRaw("Vertical"));
            bool down = Input.GetButtonDown("Submit"), submitHeld = Input.GetButton("Submit"), tab = Input.GetKeyDown(KeyCode.Tab);
            bool shift = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
            bool typing = Ui.Typing();
            if (scope != surface)
            {
                Reset(); scope = surface; waitNeutral = submitHeld || axis != MoveDirection.None;
                wasTyping = typing;
                // Never spend a key which opened or rebuilt the popup on one of its responses.
                if (waitNeutral || tab) return true;
            }
            if (claimedFrame == Time.frameCount) return true;
            if (Input.GetKeyDown(KeyCode.Escape)) { held=MoveDirection.None; return false; }
            if (waitNeutral)
            {
                if (submitHeld || axis != MoveDirection.None) return true;
                waitNeutral=false;
            }
            bool was = wasTyping; wasTyping = typing;
            if (typing || was)
            {
                held = MoveDirection.None;
                // Tab leaves a single-line search. Keep literal Tab available in multiline deck text;
                // Ctrl+Tab is its explicit traverse gesture. Do not submit the field or activate the next item.
                if (typing && tab && es.currentSelectedGameObject != null &&
                    es.currentSelectedGameObject.TryGetComponent<TMP_InputField>(out var edit) && Eligible(edit,surface) &&
                    string.IsNullOrEmpty(Input.compositionString) && CanLeaveField(edit.lineType==TMP_InputField.LineType.SingleLine,
                        Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl)))
                {
                    edit.DeactivateInputField();
                    claimedFrame=Time.frameCount;
                    Dispatch(surface,MoveDirection.None,!shift,shift,false,initial);
                }
                // Do not turn a field's own Enter/Space into a second popup/game action.
                return down || tab || axis != MoveDirection.None;
            }
            if (frame != null && (es.currentSelectedGameObject != frame.parent?.gameObject || Input.GetMouseButtonDown(0)))
                frame.gameObject.SetActive(false);
            float now = Time.unscaledTime;
            bool move = axis != MoveDirection.None && (axis != held || now >= repeatAt);
            if (move) repeatAt = now + (held == axis ? .14f : .36f);
            held = axis;
            if (!tab && !move && !down) return false;
            // A direct table question previously accepted Enter/Space as Forge OK without navigation. Leave
            // that default alone until the player has intentionally focused one of the sheet's controls.
            if (preserveDirectDefault && down && !move && !tab &&
                !Eligible(es.currentSelectedGameObject?.GetComponent<Selectable>(), surface) &&
                (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter) || Input.GetKeyDown(KeyCode.Space)))
                return false;
            claimedFrame = Time.frameCount;
            Dispatch(surface, move ? axis : MoveDirection.None, tab && !shift, tab && shift, down && !move && !tab, initial);
            return true;
        }

        void Reset()
        {
            if(frame != null && frame.gameObject.activeSelf) frame.gameObject.SetActive(false);
            scope=null; held=MoveDirection.None; waitNeutral=false; wasTyping=false;
        }

        internal bool Dispatch(RectTransform surface, MoveDirection direction, bool next, bool previous, bool submit, Selectable initial = null)
        {
            var es = EventSystem.current;
            if (surface == null || !surface.gameObject.activeInHierarchy || es == null || Ui.Typing()) return false;
            if (direction == MoveDirection.None && !next && !previous && !submit) return false;
            var selected = es.currentSelectedGameObject;
            var current = selected == null ? null : selected.GetComponent<Selectable>();
            choices.Clear(); surface.GetComponentsInChildren(false, choices);
            for (int i=choices.Count-1;i>=0;i--) if (!Eligible(choices[i],surface)) choices.RemoveAt(i);
            if (choices.Count==0) return false;
            int at = choices.IndexOf(current);
            if (at < 0)
            {
                var first=choices.Contains(initial) ? initial : choices[previous ? choices.Count-1 : 0];
                Focus(es,surface,first); return true; // never submit merely because focus was missing
            }
            if (next || previous) { Focus(es,surface,choices[Step(choices.Count,at,previous ? -1:1)]);return true; }
            if (direction != MoveDirection.None)
            {
                var target=direction==MoveDirection.Left ? current.FindSelectableOnLeft() : direction==MoveDirection.Right ?
                    current.FindSelectableOnRight() : direction==MoveDirection.Up ? current.FindSelectableOnUp() : current.FindSelectableOnDown();
                if (!choices.Contains(target) || target == current)
                    target = choices[Step(choices.Count,at,direction==MoveDirection.Left || direction==MoveDirection.Up ? -1:1)];
                Focus(es,surface,target); return true;
            }
            return ExecuteEvents.Execute(current.gameObject,new BaseEventData(es),ExecuteEvents.submitHandler);
        }

        internal bool RestoreExactFocus(RectTransform surface, GameObject former, Selectable replacement)
        {
            var es = EventSystem.current;
            if (es == null || es.sendNavigationEvents || former == null || former.activeInHierarchy ||
                (es.currentSelectedGameObject != null && es.currentSelectedGameObject != former) ||
                !Eligible(replacement, surface)) return false;
            // The replacement sits in a new layout. Mark this as a consumed input frame, even if
            // the rebuild originated from a pointer press. Restoring focus must never submit it.
            claimedFrame = Time.frameCount;
            Canvas.ForceUpdateCanvases();
            if (!Eligible(replacement, surface)) return false;
            Focus(es, surface, replacement);
            return es.currentSelectedGameObject == replacement.gameObject;
        }

        internal static bool Eligible(Selectable choice, RectTransform surface)
        {
            if (surface==null || choice==null || choice.transform==surface || !choice.transform.IsChildOf(surface) ||
                !choice.isActiveAndEnabled || !choice.IsInteractable() || choice.navigation.mode==Navigation.Mode.None) return false;
            for (Transform t=choice.transform; t!=null; t=t.parent)
            {
                if (t.TryGetComponent<CanvasGroup>(out var g))
                {
                    if (!g.interactable || !g.blocksRaycasts || g.alpha<=.001f) return false;
                    if (g.ignoreParentGroups) break;
                }
                if(t==surface) break;
            }
            return true;
        }
        void Focus(EventSystem es,RectTransform surface,Selectable selected)
        {
            es.SetSelectedGameObject(selected.gameObject);
            if(selected==null || !Eligible(selected,surface) || es.currentSelectedGameObject!=selected.gameObject) return;
            if (frame == null)
            {
                frame = Ui.Rect(selected.transform,"Popup keyboard focus");
                frame.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
                var ink=Theme.Hex("#F4DBA8");
                for(int i=0;i<4;i++)
                {
                    var line=Ui.Panel(frame,"Inset",ink,false).rectTransform;
                    bool vertical=i<2;float side=(i%2);
                    line.anchorMin=vertical?new Vector2(side,0):new Vector2(0,side);
                    line.anchorMax=vertical?new Vector2(side,1):new Vector2(1,side);
                    line.pivot=vertical?new Vector2(side,.5f):new Vector2(.5f,side);
                    line.sizeDelta=vertical?new Vector2(2,-4):new Vector2(-4,2);
                    line.anchoredPosition=Vector2.zero;
                }
            }
            else frame.SetParent(selected.transform,false);
            frame.gameObject.SetActive(true); Ui.Stretch(frame,3,3,3,3); frame.SetAsLastSibling();
            Reveal(surface,(RectTransform)selected.transform);
        }

        // Positive delta moves the content left/upstream in normalized coordinates on either axis.
        internal static float Edge(float lo,float hi,float targetLo,float targetHi,bool leadingHigh)
        {
            if (hi<=lo || targetHi<=targetLo) return 0;
            if (targetHi-targetLo > hi-lo) return leadingHigh ? targetHi-hi : targetLo-lo;
            if (targetLo < lo) return targetLo-lo;
            return targetHi>hi ? targetHi-hi : 0;
        }
        internal void Reveal(RectTransform surface,RectTransform selected)
        {
            if(surface==null || selected==null || !selected.IsChildOf(surface)) return;
            for(Transform t=selected.parent;t!=null;t=t.parent)
            {
                if(t.TryGetComponent<ScrollRect>(out var s) && s.content!=null && selected.IsChildOf(s.content) && s.viewport!=null)
                {
                    var port=s.viewport;
                    selected.GetWorldCorners(corners);
                    Vector2 lo=new Vector2(float.MaxValue,float.MaxValue),hi=new Vector2(float.MinValue,float.MinValue);
                    for(int i=0;i<4;i++){Vector2 p=port.InverseTransformPoint(corners[i]);lo=Vector2.Min(lo,p);hi=Vector2.Max(hi,p);}
                    var range=s.content.rect.size-port.rect.size;
                    float dx=s.horizontal && range.x>.5f? Edge(port.rect.xMin,port.rect.xMax,lo.x,hi.x,false):0;
                    float dy=s.vertical && range.y>.5f? Edge(port.rect.yMin,port.rect.yMax,lo.y,hi.y,true):0;
                    if(Mathf.Abs(dx)>.5f || Mathf.Abs(dy)>.5f) s.StopMovement();
                    if(Mathf.Abs(dx)>.5f) s.horizontalNormalizedPosition=Mathf.Clamp01(s.horizontalNormalizedPosition+dx/range.x);
                    if(Mathf.Abs(dy)>.5f) s.verticalNormalizedPosition=Mathf.Clamp01(s.verticalNormalizedPosition+dy/range.y);
                }
                if(t==surface)break;
            }
        }
    }
}