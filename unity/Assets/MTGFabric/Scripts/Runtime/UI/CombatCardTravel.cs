using System;
using UnityEngine;
using UnityEngine.UI;
using TMPro;
using MTGFabric.Protocol;

namespace MTGFabric.UI
{
    // A paint-only miniature of the visible attacker. The real card, its buttons and
    // board layout stay in place. Never loads new art or asks the engine for a name.
    public sealed class CombatCardTravel : MonoBehaviour
    {
        public const int Limit = 18;
        public static bool PublicFace(CardState card, int id, int pileSize) =>
            card != null && id >= 0 && card.id == id && !card.faceDown && pileSize <= 1 &&
            !string.IsNullOrWhiteSpace(card.name);

        // Only unblocked attacks travel to the declared defender. A block is a clash,
        // not evidence that this attack hit the portrait or the defending permanent.
        public static bool Direct(CombatEntry combat) => combat != null && combat.attackerId >= 0 &&
            combat.defenderId >= 0 && combat.blockerIds != null && combat.blockerIds.Count == 0;

        // Older bridges do not carry "was blocked" once a blocker leaves. Keep the
        // conservative visual history rather than redirect that blow onto a player.
        public sealed class BlockHistory
        {
            readonly System.Collections.Generic.HashSet<int> seen = new System.Collections.Generic.HashSet<int>();
            public void Clear() => seen.Clear();
            public void Observe(StateMessage s) {
                if (s == null || s.combat == null) return;
                foreach (var a in s.combat)
                    if (a.blockerIds != null && a.blockerIds.Count > 0) seen.Add(a.attackerId);
            }
            public bool AllowsDirect(int id) => !seen.Contains(id);
        }

        public static bool OneBlock(CombatEntry entry, int target) =>
            entry != null && entry.blockerIds != null && entry.blockerIds.Count==1 && entry.blockerIds[0]==target && target>=0;
        public static bool Tracks(StateMessage state, int turn, int source, int target, bool player, bool blocker=false)
        {
            if (state == null || state.turn != turn || state.gameOver || state.combat == null) return false;
            foreach (var entry in state.combat)
                if (entry.attackerId == source && (blocker ? !player && OneBlock(entry,target) :
                    Direct(entry) && entry.defenderId == target && entry.defenderIsPlayer == player)) return true;
            return false;
        }
        // A fast server can coalesce declaration and damage. Never present a hit
        // just because a permanent disappeared (sacrifice/flicker are not damage).
        public static bool DirectPermanentHit(CardState before, CardState after)
        {
            if (before == null || after == null || before.id != after.id || before.faceDown || after.faceDown) return false;
            if (after.damage > before.damage) return true;
            if (before.counters == null) return false;
            foreach (var pair in before.counters)
            {
                if (!string.Equals(pair.Key,"LOYALTY",StringComparison.OrdinalIgnoreCase) &&
                    !string.Equals(pair.Key,"DEFENSE",StringComparison.OrdinalIgnoreCase)) continue;
                int left=0; after.counters?.TryGetValue(pair.Key,out left);
                if (pair.Value > left) return true;
            }
            return false;
        }

        public static CardState Battlefield(StateMessage s, int id)
        {
            if (s==null || id<0) return null;
            foreach (var p in s.players)
                if (!p.lost) foreach (var c in p.battlefield) if(c.id==id) return c;
            return null;
        }

        // Find the point on the near edge of the target, in its own space. The ray
        // must use both axes: remote seats and side-by-side attacks are not vertical.
        public static Vector2 NearEdge(Vector2 from, Vector2 half, bool oval)
        {
            if (half.x <= 0 || half.y <= 0) return Vector2.zero;
            double x = from.x / (double)half.x, y = from.y / (double)half.y;
            double scale = oval ? Math.Sqrt(x*x + y*y) : Math.Max(Math.Abs(x), Math.Abs(y));
            return scale <= 1 ? Vector2.zero : from * (float)(1.0 / scale);
        }

        public static float Progress(float age)
        {
            if (age <= 0 || age >= CardWidget.StrikeLength) return 0;
            float t;
            if (age < CardWidget.StrikeHit) {
                t = age / CardWidget.StrikeHit;
                return t*t*(3-2*t);
            }
            if (age <= CardWidget.StrikeHit + CardWidget.HitStop) return 1;
            t = (age - CardWidget.StrikeHit - CardWidget.HitStop) /
                (CardWidget.StrikeLength - CardWidget.StrikeHit - CardWidget.HitStop);
            return 1 - t*t*(3-2*t);
        }

        // Cache the clipping ancestry once, then validate actual geometry as the
        // board pans. Never use a page arrow or an offscreen position as a defender.
        public sealed class Anchor
        {
            readonly RectTransform rect, layer;
            readonly RectMask2D[] masks;
            readonly Mask[] stencil;
            readonly Vector3[] corners = new Vector3[4];
            public Anchor(RectTransform rect, RectTransform layer)
            {
                this.rect = rect; this.layer = layer;
                masks = rect.GetComponentsInParent<RectMask2D>(true);
                stencil = rect.GetComponentsInParent<Mask>(true);
            }
            public bool Visible()
            {
                if (!rect || !layer || !rect.gameObject.activeInHierarchy || rect.rect.width <= 0 || rect.rect.height <= 0) return false;
                var own = OwnLayer();
                rect.GetWorldCorners(corners);
                foreach (var p in corners)
                {
                    if (!Inside(layer, p)) return false;
                    foreach (var m in masks) if (m && m.isActiveAndEnabled && Cuts(m,own) && !Inside(m.rectTransform,p,m.padding)) return false;
                    foreach (var m in stencil) if (m && m.isActiveAndEnabled && m.rectTransform != rect && Cuts(m,own) && !Inside(m.rectTransform,p)) return false;
                }
                return true;
            }
            // Like Unity: a card raised onto its own layer (a lunging blocker) is not cut by masks above that layer.
            static bool Cuts(Component mask, Transform own) => !own || mask.transform.IsChildOf(own);
            Transform OwnLayer()
            {
                for (Transform t = rect; t; t = t.parent)
                    if (t.TryGetComponent<Canvas>(out var c) && c.isActiveAndEnabled && c.overrideSorting) return t;
                return null;
            }
            static bool Inside(RectTransform r, Vector3 p, Vector4 pad = default) {
                var local = r.InverseTransformPoint(p);
                var box = r.rect;
                return local.x >= box.xMin+pad.x-.1f && local.x <= box.xMax-pad.z+.1f && local.y >= box.yMin+pad.y-.1f && local.y <= box.yMax-pad.w+.1f;
            }
        }

        RectTransform source, target, layer, body;
        Anchor sourceClip, targetClip;
        CanvasGroup ink, home;
        FxRibbon trail;
        Func<bool> mayDraw;
        Action<Vector3> impact;
        bool portrait, struck;
        EdgeMark mark, carried; // the attacker's blades lead the way
        Vector3 way;
        float start;
        public static CombatCardTravel Show(RectTransform layer, RectTransform frame, RectTransform target, string publicName,
            bool portrait, float delay, Func<bool> valid, Action<Vector3> impact)
        {
            if (!layer || !frame || !target || !valid()) return null;
            var sc = new Anchor(frame,layer); var tc = new Anchor(target,layer);
            if (!sc.Visible() || !tc.Visible()) return null;
            var art = frame.Find("Art")?.GetComponent<RawImage>();
            var body = Ui.Rect(layer,"Combat card travel");
            var group = body.gameObject.AddComponent<CanvasGroup>();
            group.blocksRaycasts = false; group.interactable = false; group.alpha = 0;
            var border = Ui.CardShape(Ui.Panel(body,"Edge",new Color(.02f,.03f,.03f),false));
            Ui.Stretch(border.rectTransform);
            var face = Ui.CardShape(Ui.Panel(body,"Face",Theme.Background,false));
            Ui.Stretch(face.rectTransform,1.5f,1.5f,1.5f,1.5f);
            face.gameObject.AddComponent<Mask>();
            if (art && art.isActiveAndEnabled && art.texture)
            {
                var image = Ui.Rect(face.transform,"Art").gameObject.AddComponent<RawImage>();
                image.raycastTarget = false; image.texture = art.texture; image.uvRect = art.uvRect;
                Ui.Stretch(image.rectTransform);
            }
            else
            {
                var label = Ui.Text(face.transform,publicName,16,Theme.Text,TextAlignmentOptions.Center,"Public title");
                label.richText = false; label.raycastTarget = false;
                label.enableAutoSizing=true; label.fontSizeMin=9;label.fontSizeMax=16;
                label.overflowMode=TextOverflowModes.Ellipsis; Ui.Stretch(label.rectTransform,3,2,3,2);
            }
            var fx = body.gameObject.AddComponent<CombatCardTravel>();
            fx.layer=layer; fx.source=frame; fx.target=target; fx.body=body;
            fx.sourceClip=sc; fx.targetClip=tc; fx.ink=group;
            fx.home=Ui.GetOrAdd<CanvasGroup>(frame.gameObject);
            fx.trail=FxRibbon.Create(layer,new Color(1f,.52f,.22f),34f);
            if (fx.trail) fx.trail.transform.SetSiblingIndex(body.GetSiblingIndex());
            fx.mayDraw=valid; fx.impact=impact; fx.portrait=portrait; fx.start=Anim.Now+delay;
            float h=Mathf.Clamp(frame.rect.height * frame.lossyScale.y / Mathf.Max(.0001f,layer.lossyScale.y) *1f,24,260); // the card itself, at its own size
            body.sizeDelta=new Vector2(h*frame.rect.width/Mathf.Max(1f,frame.rect.height),h);
            fx.mark=frame.GetComponentInParent<CardWidget>()?.Mark;
            if (fx.mark) fx.carried=fx.mark.Carried(body);
            return fx;
        }
        // Visible contact must be able to win over the board update on their shared due frame.
        // No snapshot is extended if the visual played already, is invalid, or is reduced motion.
        public bool ArriveBeforeBoard(int frame)
        {
            if (struck || !Endpoints(out _,out var end)) return false;
            Land(end);
            if (Anim.Reduced) return false;
            DrawAtContact(end);
            pinnedDrawFrame=frame;
            return true;
        }

        int pinnedDrawFrame=-1;
        bool Endpoints(out Vector3 home, out Vector3 end)
        {
            home=end=default;
            if (!layer || !source || !target || !mayDraw() || !sourceClip.Visible() || !targetClip.Visible()) return false;
            home=source.TransformPoint(source.rect.center);
            Vector2 local=(Vector2)target.InverseTransformPoint(home)-target.rect.center;
            var edge=NearEdge(local,target.rect.size*.5f,portrait);
            end=target.TransformPoint(target.rect.center+edge);
            way=(end-home).normalized;
            // Into the blocker's shield, not onto the blocker: the points go halfway through it.
            if (portrait && carried) end-=way*(.5f*body.sizeDelta.y+.6f*carried.rectTransform.rect.height)*layer.lossyScale.y*.78f; // the points reach the portrait, the card doesn't cover it
            if (!portrait && carried) end-=way*(Reach()+1.25f*carried.rectTransform.rect.height*layer.lossyScale.y);
            return true;
        }
        // From the card's middle to its edge in the direction of the blow (it flies the way it lies).
        float Reach()
        {
            Vector2 d=Quaternion.Inverse(body.rotation)*way, half=body.sizeDelta*.5f;
            return Mathf.Min(half.x/Mathf.Max(.001f,Mathf.Abs(d.x)),half.y/Mathf.Max(.001f,Mathf.Abs(d.y)))*layer.lossyScale.y;
        }
        // Blocked, it slams in sideways as it lies. On its way to a player it turns head first, like a thrown spear.
        Quaternion Facing(float turned) => !portrait || !carried ? source.rotation
            : Quaternion.Slerp(source.rotation,Quaternion.LookRotation(Vector3.forward,way),turned);
        void Point()
        {
            if (!carried) return;
            carried.transform.rotation=Quaternion.LookRotation(Vector3.forward,way);
            carried.transform.position=body.position+way*(Reach()+.4f*carried.rectTransform.rect.height*layer.lossyScale.y)*body.localScale.y;
        }
        void Land(Vector3 end)
        {
            struck=true;
            if (trail) { trail.Release(); trail=null; }
            if (carried) carried.Struck();
            impact?.Invoke(!carried ? end : portrait ? target.TransformPoint(target.rect.center) : end+way*(Reach()+.72f*carried.rectTransform.rect.height*layer.lossyScale.y));
        }
        void DrawAtContact(Vector3 end)
        {
            body.position=end;
            body.rotation=carried ? Facing(1) : Quaternion.Slerp(source.rotation,layer.rotation,.72f);
            Point();
            ink.alpha=1;
        }
        void LateUpdate()
        {
            float age=Anim.Now-start;
            if (age < 0) return;
            if (!Endpoints(out var home,out var end)) { ink.alpha=0; Destroy(gameObject); return; }
            if (pinnedDrawFrame==Time.frameCount && !Anim.Reduced) return;
            // If the authoritative view moves on during the return, disappear instead of
            // following a stale ID. A stalled frame cannot erase a confirmed contact.
            if (!struck && age>=CardWidget.StrikeHit)
            {
                Land(end);
                if (!Anim.Reduced)
                {
                    pinnedDrawFrame=Time.frameCount;
                    DrawAtContact(end);
                    return;
                }
            }
            if (age>=CardWidget.StrikeLength || age>=CardWidget.StrikeHit && Anim.Reduced) { Destroy(gameObject); return; }
            if (Anim.Reduced) { ink.alpha=0; return; }
            float p=Progress(age);
            // It draws back, then throws itself at the target; the slot it left stays as a ghost until it returns.
            float back=struck ? 0 : .07f*Anim.Bump(Mathf.Clamp01(age/(CardWidget.StrikeHit*.55f)));
            float reach=struck ? p : p*p;
            body.position=Vector3.LerpUnclamped(home,end,reach-back);
            // Blocked, it has hardly any room: a longer draw-back gives the blow its weight.
            if (carried && !portrait) body.position-=way*(back*4.2f*body.sizeDelta.y*layer.lossyScale.y);
            body.localScale=Vector3.one*(1+.16f*Anim.Bump(reach)-(portrait ? .22f*reach : 0));
            if (!struck && trail) trail.Set(home,Vector3.Lerp(home,end,.5f),end,reach-.55f,reach);
            if (!struck && portrait && carried && reach>.05f) CombatFx.Rushing(carried.transform.position,way,body.sizeDelta.y*.6f);
            if (this.home) this.home.alpha=1-.75f*Mathf.Clamp01(p*6);
            body.rotation=carried ? Facing(struck ? p : Mathf.Clamp01(age/(CardWidget.StrikeHit*.6f))) : Quaternion.Slerp(source.rotation,layer.rotation,.72f*p);
            Point();
            if (mark) mark.There(1-Mathf.Clamp01(Mathf.Max(p*6,back*40)));
            ink.alpha=Mathf.Clamp01(Mathf.Max(p*6,back*40));
        }

        void OnDestroy()
        {
            if (home) home.alpha=1;
            if (mark) mark.There(1);
            if (trail) trail.Release();
        }

        /// <summary>Applies only to the exact queued snapshot. May keep one frame of live old anchors to draw contact,
        /// even if Pump runs before LateUpdate or is called more than once during the same Unity frame.</summary>
        public sealed class ContactFrame
        {
            StateMessage pending;
            int? shownFrame;
            readonly System.Collections.Generic.List<Func<int,bool>> arrivals = new System.Collections.Generic.List<Func<int,bool>>();
            public void Begin(StateMessage next) { pending=next; arrivals.Clear(); shownFrame=null; }
            public void Add(Func<int,bool> arrive) => arrivals.Add(arrive);
            public bool Yield(StateMessage next, int frame)
            {
                if (pending==null || !ReferenceEquals(pending,next)) return false;
                if (shownFrame.HasValue)
                {
                    if (shownFrame.Value==frame) return true;
                    Begin(null);
                    return false;
                }
                bool showed=false;
                foreach(var arrive in arrivals) showed|=arrive(frame);
                if (showed) { shownFrame=frame; arrivals.Clear(); }
                else Begin(null);
                return showed;
            }
        }
    }
}
