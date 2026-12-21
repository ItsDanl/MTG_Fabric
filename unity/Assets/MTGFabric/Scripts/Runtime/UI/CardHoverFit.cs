using UnityEngine;
using UnityEngine.UI;

namespace MTGFabric.UI
{
    // Card faces share an overlay canvas. Keep paint inside the visible window without
    // changing the slot, widening a scroll mask or moving an input/drag anchor.
    public static class CardHoverFit
    {
        static readonly Vector3[] corners = new Vector3[4];

        public static Rect Intersection(Rect a, Rect b)
        {
            float x = Mathf.Max(a.xMin, b.xMin), y = Mathf.Max(a.yMin, b.yMin);
            return new Rect(x, y, Mathf.Max(0, Mathf.Min(a.xMax, b.xMax) - x),
                Mathf.Max(0, Mathf.Min(a.yMax, b.yMax) - y));
        }

        public static bool ContainsFace(Rect window, Rect face) =>
            window.width > 0 && window.height > 0 && face.width > 0 && face.height > 0
            && face.xMin >= window.xMin && face.xMax <= window.xMax
            && face.yMin >= window.yMin && face.yMax <= window.yMax;

        public static float FitAxis(float center, float extent, float lo, float hi)
        {
            if (hi - lo <= 2 * extent) return (hi + lo) * .5f;
            return Mathf.Clamp(center, lo + extent, hi - extent);
        }

        public static Vector2 Nudge(Rect window, Rect face, Vector2 wanted)
        {
            if (window.width <= 0 || window.height <= 0) return Vector2.zero;
            return new Vector2(FitAxis(face.center.x + wanted.x, face.width * .5f, window.xMin, window.xMax),
                FitAxis(face.center.y + wanted.y, face.height * .5f, window.yMin, window.yMax)) - face.center;
        }

        internal static Rect WorldBounds(RectTransform rt)
        {
            rt.GetWorldCorners(corners);
            return Bounds(corners[0], corners[1], corners[2], corners[3]);
        }

        static Rect Bounds(Vector3 a, Vector3 b, Vector3 c, Vector3 d) =>
            Rect.MinMaxRect(Mathf.Min(Mathf.Min(a.x,b.x),Mathf.Min(c.x,d.x)),
                Mathf.Min(Mathf.Min(a.y,b.y),Mathf.Min(c.y,d.y)),
                Mathf.Max(Mathf.Max(a.x,b.x),Mathf.Max(c.x,d.x)),
                Mathf.Max(Mathf.Max(a.y,b.y),Mathf.Max(c.y,d.y)));

        internal static Rect FaceBounds(Transform pose, float height)
        {
            float y = height * .5f, x = y * CardWidget.BaseWidth / CardWidget.BaseHeight;
            return Bounds(pose.TransformPoint(-x,-y,0),pose.TransformPoint(-x,y,0),
                pose.TransformPoint(x,y,0),pose.TransformPoint(x,-y,0));
        }

        // Ignore the frame's own rounded-art mask; only ancestors can crop its layout cell.
        internal static Rect VisibleWindow(RectTransform slot)
        {
            var visible = new Rect(0, 0, Screen.width, Screen.height);
            for (var p = slot.parent; p != null; p = p.parent)
            {
                if (!p.TryGetComponent<RectMask2D>(out var mask) || !mask.isActiveAndEnabled) continue;
                var rt = mask.rectTransform;
                var r = rt.rect;
                var pad = mask.padding;
                var a = rt.TransformPoint(r.xMin+pad.x, r.yMin+pad.y,0);
                var b = rt.TransformPoint(r.xMin+pad.x, r.yMax-pad.w,0);
                var c = rt.TransformPoint(r.xMax-pad.z, r.yMax-pad.w,0);
                var d = rt.TransformPoint(r.xMax-pad.z, r.yMin+pad.y,0);
                visible = Intersection(visible, Bounds(a,b,c,d));
            }
            return visible;
        }

        public static float ColumnScale(Rect window, Vector2 card, Vector2 column, float gap)
        {
            if (column.x <= 0 || column.y <= 0) return 1;
            return Mathf.Clamp01(Mathf.Min(window.height / column.y, (window.width - card.x - gap) / column.x));
        }

        // Keep the complete image and its text companion on screen. Choose the open side that
        // least disturbs the requested card position; preserve the preferred side on ties.
        public static Vector2 Place(Rect window, Vector2 desired, Vector2 card, float column,
            float gap, bool preferredRight, out bool right)
        {
            float half = card.x * .5f;
            float xr = FitAxis(desired.x, half, window.xMin, window.xMax-column-gap);
            float xl = FitAxis(desired.x, half, window.xMin+column+gap, window.xMax);
            float r = Mathf.Abs(xr-desired.x), l = Mathf.Abs(xl-desired.x);
            right = r == l ? preferredRight : r < l;
            return new Vector2(right ? xr : xl, FitAxis(desired.y, card.y*.5f, window.yMin, window.yMax));
        }
    }
}
