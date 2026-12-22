using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace MTGFabric.UI
{
    /// <summary>
    /// The eclipse hall behind every menu page. From afar three gates stand in it, one per way to play; the gate you point
    /// at lights up. Choosing one steps up to it, and its setup page stands beside it. The pictures are the slots
    /// Resources/Menu/hall-(wide|std)-(idle|gate) and gate-(gate); tools/art/menu renders them.
    /// </summary>
    public sealed class MenuHall : MonoBehaviour
    {
        public static readonly PlayKind[] Gates = { PlayKind.Commander, PlayKind.Overlord, PlayKind.Campaign };

        /// <summary>Where a gate stands in a picture, as fractions of it (x from the left, y from the bottom).</summary>
        struct Place
        {
            public float Left, Right, PlateY, LitLeft, LitRight;
            public Place(float left, float right, float plateY)
            {
                Left = left; Right = right; PlateY = plateY;
                LitLeft = Mathf.Max(0, left - .045f); LitRight = Mathf.Min(1, right + .045f); // what the lit picture covers
            }
            public float Middle => (Left + Right) / 2;
        }

        const float GateBottom = .108f, GateTop = .905f;
        static readonly Dictionary<PlayKind, Place> Wide = new Dictionary<PlayKind, Place>
        {
            [PlayKind.Commander] = new Place(.3040f, .4548f, .3706f),
            [PlayKind.Overlord] = new Place(.5029f, .6472f, .3716f),
            [PlayKind.Campaign] = new Place(.6987f, .8535f, .3706f),
        };
        static readonly Dictionary<PlayKind, Place> Std = new Dictionary<PlayKind, Place>
        {
            [PlayKind.Commander] = new Place(.2179f, .4210f, .3706f),
            [PlayKind.Overlord] = new Place(.4860f, .6799f, .3716f),
            [PlayKind.Campaign] = new Place(.7487f, .9563f, .3706f),
        };

        const float StepTime = .5f;
        RectTransform far, near, embers;
        CanvasGroup farGroup;
        TMPro.TextMeshProUGUI plate;
        RawImage idle, nearPicture;
        Image shade, veil;
        readonly Dictionary<PlayKind, RawImage> lit = new Dictionary<PlayKind, RawImage>();
        readonly Dictionary<PlayKind, RectTransform> spots = new Dictionary<PlayKind, RectTransform>();
        readonly Dictionary<string, Texture2D> close = new Dictionary<string, Texture2D>();
        bool keys; // the keyboard was used last, not the mouse
        bool? wide;
        PlayKind bright = PlayKind.Commander;
        PlayKind? pointed;
        string standing; // at which close-up; null = in the middle of the hall
        float step, veiled, veilWanted;
        Vector2 size;

        public static MenuHall Create(RectTransform parent)
        {
            var root = Ui.Stretch(Ui.Rect(parent, "Hall"));
            root.gameObject.AddComponent<RectMask2D>();
            var hall = root.gameObject.AddComponent<MenuHall>();
            hall.Build(root);
            return hall;
        }

        void Build(RectTransform root)
        {
            Ui.Stretch(Ui.Panel(root, "Dark", Theme.Hex("#0B0C0B")).rectTransform);
            far = Ui.Rect(root, "From afar");
            farGroup = far.gameObject.AddComponent<CanvasGroup>();
            idle = Picture(far, "Idle");
            foreach (var gate in Gates)
            {
                lit[gate] = Picture(far, "Lit " + gate);
                lit[gate].color = new Color(1, 1, 1, 0);
            }
            foreach (var gate in Gates) spots[gate] = Ui.Rect(far, "Gate " + gate);
            near = Ui.Rect(root, "Close up");
            nearPicture = Picture(near, "Gate");
            plate = MenuScreen.PlateWords(near);
            near.gameObject.SetActive(false);
            shade = Ui.Panel(root, "Rail shade", Color.white, false);
            shade.sprite = RailShade();
            Ui.Anchor(shade.rectTransform, 0, 0, 0, 1);
            shade.rectTransform.offsetMax = new Vector2(520, 0);
            veil = Ui.Panel(root, "Veil", Color.clear, false);
            Ui.Stretch(veil.rectTransform);
            embers = Ui.Stretch(Ui.Rect(root, "Motes"));
            embers.gameObject.AddComponent<Motes>().Tint = new Color(1f, .93f, .8f, .4f);
        }

        static RawImage Picture(Transform parent, string name)
        {
            var img = Ui.Rect(parent, name).gameObject.AddComponent<RawImage>();
            img.raycastTarget = false;
            img.enabled = false;
            Ui.Stretch(img.rectTransform);
            return img;
        }

        /// <summary>The part of the hall a gate takes up: what belongs on it goes in here.</summary>
        public RectTransform Spot(PlayKind gate) => spots[gate];

        /// <summary>The gate that is lit while nobody points at one.</summary>
        public void Favour(PlayKind gate) { if (lit.ContainsKey(gate)) bright = gate; }
        public void Point(PlayKind gate, bool on)
        {
            if (on) pointed = gate;
            else if (pointed == gate) pointed = null;
        }

        /// <summary>Back to the middle of the hall, where the gates are.</summary>
        public void FromAfar()
        {
            standing = null;
            veilWanted = 0;
        }

        /// <summary>Steps up to one gate.</summary>
        public void StepUp(PlayKind gate)
        {
            veilWanted = 0;
            if (!lit.ContainsKey(gate)) { Stand("empty", ""); return; } // Standard and Test have no gate of their own
            Favour(gate);
            Stand(gate.ToString().ToLowerInvariant(), gate.ToString());
        }

        /// <summary>Turns away from the gates, to the quiet end of the hall: behind the pages that aren't about playing.</summary>
        public void Aside()
        {
            Stand("empty", "");
            veilWanted = .5f;
        }

        void Stand(string where, string words)
        {
            if (!close.TryGetValue(where, out var tex) || tex == null) close[where] = tex = Flat.RawTexture("Menu/gate-" + where, TextureWrapMode.Clamp);
            if (tex == null) return;
            nearPicture.texture = tex;
            nearPicture.enabled = true;
            plate.text = words;
            standing = where;
            size = Vector2.zero; // lay out again
        }

        /// <summary>The close-ups are big: let go of them while a game is played.</summary>
        void OnDisable()
        {
            foreach (var tex in close.Values) if (tex != null) Destroy(tex);
            close.Clear();
            nearPicture.texture = null;
            nearPicture.enabled = false;
            pointed = null;
            standing = null;
            step = 0;
        }

        void OnEnable()
        {
            size = Vector2.zero;
            foreach (var img in lit.Values) if (img.texture == null) wide = null; // it was closed while still loading
        }

        void LateUpdate()
        {
            var room = ((RectTransform)transform).rect.size;
            if (room.x < 1 || room.y < 1) return;
            if (room != size) { size = room; Arrange(); }
            float dt = Anim.Dt;
            if (Input.anyKeyDown) keys = !Input.GetMouseButtonDown(0) && !Input.GetMouseButtonDown(1);

            float breath = Anim.Reduced ? 1 : .95f + .05f * Mathf.Sin(Anim.Now * 1.7f) * Mathf.Sin(Anim.Now * .63f + 1);
            foreach (var kv in lit)
            {
                float a = kv.Value.color.a, want = !kv.Value.enabled ? 0 : kv.Key == pointed ? breath : pointed == null && keys && kv.Key == bright ? .3f : 0; // the keys' place glimmers, once they are used
                kv.Value.color = new Color(1, 1, 1, Mathf.MoveTowards(a, want, dt * (want > a ? 7 : 4)));
            }

            step = Mathf.MoveTowards(step, standing != null ? 1 : 0, dt / (Anim.Reduced ? .15f : StepTime));
            float e = step * step * (3 - 2 * step), show = Mathf.Clamp01((e - .35f) / .65f);
            far.gameObject.SetActive(step < 1);
            near.gameObject.SetActive(step > 0);
            farGroup.blocksRaycasts = farGroup.interactable = standing == null;
            if (Anim.Reduced) far.localScale = near.localScale = Vector3.one;
            else
            {
                far.localScale = Vector3.one * (1 + .32f * e);
                near.localScale = Vector3.one * Mathf.Lerp(.93f, 1, e);
            }
            nearPicture.color = new Color(1, 1, 1, show);
            plate.alpha = show;

            veiled = Mathf.MoveTowards(veiled, veilWanted, dt * 3);
            veil.color = new Color(.03f, .04f, .036f, veiled);
        }

        readonly List<RectTransform> centred = new List<RectTransform>();
        float middle;
        /// <summary>Keeps something in line with the middle gate, whatever the screen's shape.</summary>
        public void KeepUnderMiddle(RectTransform thing)
        {
            centred.RemoveAll(t => t == null);
            centred.Add(thing);
            Centre(thing);
        }

        readonly List<(RectTransform rect, float x)> slabs = new List<(RectTransform, float)>();
        float beside;
        /// <summary>A slab that stands beside the close-up gate, this far from the left edge on an ordinary screen.</summary>
        public void KeepBesideGate(RectTransform slab, float x)
        {
            slabs.Add((slab, x));
            slab.anchoredPosition = new Vector2(x + beside, slab.anchoredPosition.y);
        }

        void Centre(RectTransform thing)
        {
            if (thing == null || size.x < 1) return;
            var at = thing.position;
            at.x = transform.TransformPoint(middle, 0, 0).x;
            thing.position = at;
        }

        void Arrange()
        {
            bool nowWide = size.x / size.y > 2.05f;
            if (wide != nowWide)
            {
                wide = nowWide;
                StopAllCoroutines();
                StartCoroutine(LoadHall(nowWide ? "wide" : "std"));
            }
            float shape = nowWide ? 3440f / 1440 : 16f / 9;
            // Fill the screen; on a very wide one keep the whole height instead (the hall is dark at both ends).
            float width = (nowWide && size.x / size.y > 2.6f ? size.y * shape : Mathf.Max(size.x, size.y * shape)) + 6; // past the edges, or they'd show as a thin dark line
            var picture = new Vector2(width, width / shape);
            far.anchorMin = far.anchorMax = new Vector2(.5f, .5f);
            far.sizeDelta = picture;
            var places = nowWide ? Wide : Std;
            var focus = places[bright];
            far.pivot = new Vector2(focus.Middle, .45f); // steps towards this gate
            float spare = Mathf.Max(0, picture.x - size.x); // a squarer screen loses more on the left, behind the rail
            float left = picture.x > size.x ? -size.x / 2 - spare * .7f : -picture.x / 2;
            far.anchoredPosition = new Vector2(left + picture.x * far.pivot.x, picture.y * (far.pivot.y - .5f));
            middle = left + picture.x * places[PlayKind.Overlord].Middle;
            foreach (var thing in centred) Centre(thing);
            foreach (var gate in Gates)
            {
                var p = places[gate];
                Ui.Anchor(lit[gate].rectTransform, p.LitLeft, 0, p.LitRight, 1);
                Ui.Anchor(spots[gate], p.Left, GateBottom, p.Right, GateTop);
            }
            const float nearShape = 3440f / 1440;
            float high = Mathf.Max(size.y, size.x / nearShape);
            if (size.x / size.y > 2.6f) high = size.y;
            high += 4;
            near.anchorMin = near.anchorMax = new Vector2(0, .5f);
            near.pivot = new Vector2(610f / 2580, .45f);
            near.sizeDelta = new Vector2(high * nearShape, high);
            float w = near.sizeDelta.x * .118f, h = high * .062f;
            plate.rectTransform.anchorMin = plate.rectTransform.anchorMax = new Vector2(610f / 2580, .3711f);
            plate.rectTransform.sizeDelta = new Vector2(w, h);
            plate.fontSize = high * .0232f;
            // On a very wide screen the gate and its slab move together towards the middle; the hall is dark behind the rail.
            beside = Mathf.Clamp((size.x - 1920) / 2 - 140, 0, 190);
            foreach (var slab in slabs) if (slab.rect != null) slab.rect.anchoredPosition = new Vector2(slab.x + beside, slab.rect.anchoredPosition.y);
            // On a squarer one the gate is bigger, so it steps left to stay clear of the slab.
            float clear = Mathf.Max(0, high - 1080) * .85f;
            near.anchoredPosition = new Vector2(beside - clear + near.sizeDelta.x * near.pivot.x, high * (near.pivot.y - .5f));
        }

        /// <summary>How high the name plate is on a gate's spot (0 to 1).</summary>
        public const float PlateHeight = (.3711f - GateBottom) / (GateTop - GateBottom);

        IEnumerator LoadHall(string shape)
        {
            void Show(RawImage view, string name)
            {
                if (view.texture != null) Destroy(view.texture);
                view.texture = Flat.RawTexture($"Menu/hall-{shape}-{name}", TextureWrapMode.Clamp);
                view.enabled = view.texture != null;
            }
            Show(idle, "idle");
            foreach (var gate in Gates) // one a frame: reading them all at once would be felt
            {
                yield return null;
                Show(lit[gate], gate.ToString().ToLowerInvariant());
            }
        }

        static Sprite railShade;
        /// <summary>Dark behind the menu's words at the left edge, gone where the hall begins.</summary>
        static Sprite RailShade()
        {
            if (railShade != null) return railShade;
            const int w = 256;
            var tex = new Texture2D(w, 1, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            for (int x = 0; x < w; x++)
                tex.SetPixel(x, 0, new Color(.025f, .03f, .028f, .93f * (1 - Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.38f, 1, x / (w - 1f))))));
            tex.Apply(false, true);
            return railShade = Sprite.Create(tex, new Rect(0, 0, w, 1), Vector2.one * .5f);
        }
    }

    /// <summary>A gate's own button: pointing at it (or reaching it with the keys) lights the gate.</summary>
    public sealed class GateButton : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, ISelectHandler
    {
        public MenuHall Hall;
        public PlayKind Gate;
        public void OnPointerEnter(PointerEventData e) => Hall.Point(Gate, true);
        public void OnPointerExit(PointerEventData e) => Hall.Point(Gate, false);
        public void OnSelect(BaseEventData e) => Hall.Favour(Gate);
        void OnDisable() { if (Hall != null) Hall.Point(Gate, false); }
    }
}
