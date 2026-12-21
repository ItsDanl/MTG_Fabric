using System;
using System.Collections.Generic;
using MTGFabric.Protocol;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace MTGFabric.UI
{
    // A local editing gesture: the authoritative indices stay in the same draft list used by
    // Up, Down and Done. The list is not changed until a valid drop. Never sends a game action.
    internal sealed class AbilityOrderDrag : MonoBehaviour
    {
        internal const float GripWidth = 48;
        sealed class Row
        {
            internal RectTransform rect;
            internal Image grip;
            internal Action<int> number;
        }

        readonly Dictionary<int, Row> rows = new Dictionary<int, Row>();
        readonly List<float> mids = new List<float>();
        readonly List<Behaviour> suspended = new List<Behaviour>();
        List<int> order;
        Func<bool> current;
        ScrollRect scroll;
        RectTransform marker;
        bool dragging;
        int pointer, source, gap;
        Vector2 point;
        Camera cameraAtPress;
        static readonly Color Rest = new Color(.22f,.24f,.27f,.8f);

        internal static bool IsAbilityOrder(RequestMessage r)
        {
            if (r?.kind != "order" || r.options == null || r.options.Count < 2) return false;
            var ids = new HashSet<int>();
            foreach (var o in r.options)
                if (o == null || o.kind != "ability" || o.index < 0 || !ids.Add(o.index)) return false;
            return true;
        }

        // gap is the insertion boundary in the ORIGINAL list (0 before first, Count after last).
        internal static bool TryMove(List<int> order, int id, int gap)
        {
            if (order == null || gap < 0 || gap > order.Count || new HashSet<int>(order).Count != order.Count) return false;
            int old = order.IndexOf(id);
            if (old < 0) return false;
            int next = gap > old ? gap - 1 : gap;
            if (old == next) return false;
            order.RemoveAt(old);
            order.Insert(next, id);
            return true;
        }

        // Unity local Y increases upwards. Do not invent a landing before layout has valid rows.
        internal static int Gap(IReadOnlyList<float> descendingMids, float pointerY)
        {
            if (descendingMids == null || descendingMids.Count == 0 || !Finite(pointerY)) return -1;
            int result = descendingMids.Count;
            for (int i = 0; i < descendingMids.Count; i++)
            {
                float y = descendingMids[i];
                if (!Finite(y) || (i > 0 && y >= descendingMids[i-1])) return -1;
                if (result == descendingMids.Count && pointerY >= y) result = i;
            }
            return result;
        }

        static bool Finite(float x) => !float.IsNaN(x) && !float.IsInfinity(x);

        internal static float EdgeSpeed(float y, float low, float high)
        {
            if (!Finite(y) || !Finite(low) || !Finite(high) || y < low || y > high || high <= low) return 0;
            float band = Mathf.Min(48, (high - low) * .20f);
            if (y > high - band) return 570 * (1 - (high - y) / band);
            if (y < low + band) return -570 * (1 - (y - low) / band);
            return 0;
        }

        internal void Init(ScrollRect scroll, List<int> order, Func<bool> current)
        {
            this.scroll = scroll; this.order = order; this.current = current;
            marker = Ui.Panel(scroll.viewport, "Drop ability here", Theme.Gold, false).rectTransform;
            marker.anchorMin = new Vector2(0,.5f); marker.anchorMax = new Vector2(1,.5f);
            marker.pivot = new Vector2(.5f,.5f);
            marker.sizeDelta = new Vector2(-10,4);
            marker.gameObject.SetActive(false);
        }

        internal bool Dragging => dragging;
        internal void ResetRows() { Cancel(); rows.Clear(); }

        internal void Register(int id, RectTransform row, Action<int> updatePosition)
        {
            var grip = Ui.Round(Ui.Panel(row, "Drag ability", Rest));
            grip.transform.SetAsFirstSibling();
            var size = Ui.Size(grip, GripWidth,-1,0,1);
            size.minWidth = GripWidth; size.minHeight = 48;
            for (int x = 0; x < 2; x++)
                for (int y = 0; y < 3; y++)
                {
                    var dot = Ui.Panel(grip.transform,"Grip dot",Theme.TextDim,false);
                    dot.sprite = Theme.Circle;
                    var rt = dot.rectTransform;
                    rt.anchorMin = rt.anchorMax = new Vector2(.5f,.5f);
                    rt.sizeDelta = new Vector2(4,4);
                    rt.anchoredPosition = new Vector2(x == 0 ? -4 : 4, (y-1)*7);
                }
            grip.gameObject.AddComponent<AbilityOrderGrip>().Init(this,id);
            rows.Add(id,new Row { rect=row, grip=grip, number=updatePosition });
        }

        bool Live => scroll != null && isActiveAndEnabled && current != null && current();

        internal void Begin(int id, PointerEventData e)
        {
            if (e == null || e.button != PointerEventData.InputButton.Left || dragging || !Live ||
                !rows.ContainsKey(id) || rows.Count != order.Count) return;
            dragging=true; pointer=e.pointerId; source=id; point=e.position; cameraAtPress=e.pressEventCamera;
            scroll.StopMovement();
            // Do not pop card previews or a tooltip over the insertion line as the pointer crosses rows.
            foreach (var row in rows.Values)
            {
                Suspend(row.rect.GetComponent<Tooltip>());
                Suspend(row.rect.GetComponent<Hover>());
            }
            rows[id].grip.color=Theme.Accent;
            Preview(0);
        }

        internal void MovePointer(PointerEventData e)
        {
            if (!Owns(e)) return;
            point=e.position;
            Preview(0);
        }

        internal void Release(PointerEventData e)
        {
            if (!Owns(e)) return;
            point=e.position;
            var hit=e.pointerCurrentRaycast.gameObject;
            bool onList=hit != null && scroll != null && (hit.transform == scroll.viewport || hit.transform.IsChildOf(scroll.viewport));
            bool apply=onList && Preview(0) && !Input.GetKeyDown(KeyCode.Escape);
            int from=source, to=gap;
            Cancel();
            if (!apply || !Live || !TryMove(order,from,to)) return;
            for (int i=0; i<order.Count; i++)
            {
                var row=rows[order[i]];
                row.rect.SetSiblingIndex(i);
                row.number(i);
            }
            LayoutRebuilder.MarkLayoutForRebuild(scroll.content);
            PopupNavigation.ClaimFrame();
        }

        bool Owns(PointerEventData e) => dragging && e != null && e.pointerId == pointer && e.button == PointerEventData.InputButton.Left;

        void LateUpdate()
        {
            if (!dragging) return;
            if (Input.GetKeyDown(KeyCode.Escape)) { Cancel(); return; }
            Preview(Mathf.Min(.05f,Time.unscaledDeltaTime));
        }

        bool Preview(float dt)
        {
            if (!dragging || !Live) { Cancel(); return false; }
            var v=scroll.viewport;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(v,point,cameraAtPress,out var p) ||
                !v.rect.Contains(p)) { Cancel(); return false; }
            var content=scroll.content;
            float overflow=content.rect.height - v.rect.height;
            float advance=EdgeSpeed(p.y,v.rect.yMin,v.rect.yMax) * dt;
            if (advance != 0 && overflow>1)
                scroll.verticalNormalizedPosition=Mathf.Clamp01(scroll.verticalNormalizedPosition+advance/overflow);

            mids.Clear();
            for (int i=0;i<order.Count;i++)
            {
                if (!rows.TryGetValue(order[i],out var row) || !row.rect || !row.rect.gameObject.activeInHierarchy)
                { Cancel(); return false; }
                mids.Add(v.InverseTransformPoint(row.rect.TransformPoint(row.rect.rect.center)).y);
            }
            gap=Gap(mids,p.y);
            if (gap<0) { marker.gameObject.SetActive(false); return false; }

            var anchor=rows[order[Mathf.Min(gap,order.Count-1)]].rect;
            float edge=gap == order.Count ? anchor.rect.yMin : anchor.rect.yMax;
            float y=v.InverseTransformPoint(anchor.TransformPoint(new Vector3(0,edge,0))).y;
            // Merge lines for the two no-op gaps into the unchanged grip highlight.
            int old=order.IndexOf(source);
            marker.gameObject.SetActive(gap != old && gap != old+1);
            marker.anchoredPosition=new Vector2(0,Mathf.Clamp(y,v.rect.yMin+2,v.rect.yMax-2)-v.rect.center.y);
            return true;
        }

        void Suspend(Behaviour component)
        {
            if (component == null || !component.enabled) return;
            suspended.Add(component);
            component.enabled = false;
        }

        void Cancel()
        {
            foreach (var component in suspended)
                if (component != null) component.enabled = true;
            suspended.Clear();
            if (dragging && rows.TryGetValue(source,out var row) && row.grip != null) row.grip.color=Rest;
            dragging=false; gap=-1; cameraAtPress=null;
            if (marker != null) marker.gameObject.SetActive(false);
        }

        void OnDisable() => Cancel();
        void OnApplicationFocus(bool focus) { if (!focus) Cancel(); }
    }

    // Only the grip captures a drag. Dragging the text/art or using the wheel still scrolls.
    internal sealed class AbilityOrderGrip : MonoBehaviour, IInitializePotentialDragHandler, IBeginDragHandler, IDragHandler, IEndDragHandler
    {
        AbilityOrderDrag owner; int id;
        internal void Init(AbilityOrderDrag owner, int id) { this.owner=owner; this.id=id; }
        public void OnInitializePotentialDrag(PointerEventData e) { e.useDragThreshold=true; }
        public void OnBeginDrag(PointerEventData e) { if (owner != null) owner.Begin(id,e); }
        public void OnDrag(PointerEventData e) { if (owner != null) owner.MovePointer(e); }
        public void OnEndDrag(PointerEventData e) { if (owner != null) owner.Release(e); }
    }
}
