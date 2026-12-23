using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;

namespace MTGFabric.UI
{
    /// <summary>
    /// The menu's left side: a green silk banner on a bronze rod, with the game's name woven in gold. It hangs in the hall's own
    /// air: it sways a little all the time, more when a door swings, and the hall's lanterns light its folds. The menu's words
    /// and your picture are pieces of it that move with it. Pictures: tools/art/menu/banner.py and rod.py.
    /// Lengths are units of 100 points, measured from the cloth's top left corner.
    /// </summary>
    public sealed class WovenBanner : MonoBehaviour
    {
        public const float Left = 84, Top = 62, Wide = 2.74f, Long = 9.4f, Unit = 100;
        const float Metre = .676f; // a unit in the hall's scene

        /// <summary>The air in the hall. A door that swings pushes it.</summary>
        public static float Draught;

        readonly List<WovenPiece> pieces = new List<WovenPiece>();
        readonly List<(RectTransform rect, Vector2 at, Vector2 home)> hung = new List<(RectTransform, Vector2, Vector2)>();
        HallLamps lamps;
        UnityEngine.UI.Image shade;
        float gust, wind;
        /// <summary>Where a light of its own warms the word you point at.</summary>
        Vector2 warm = new Vector2(Wide / 2, 4.4f), warmWanted;
        float warmth, warmthWanted;

        /// <summary>False if a picture is missing: the menu then shows plain words.</summary>
        public bool Ready { get; private set; }

        public static WovenBanner Create(Transform parent)
        {
            var root = Ui.Rect(parent, "Banner");
            root.anchorMin = root.anchorMax = root.pivot = new Vector2(0, 1);
            root.anchoredPosition = new Vector2(Left, -Top);
            root.sizeDelta = new Vector2(Wide, Long) * Unit;
            var banner = root.gameObject.AddComponent<WovenBanner>();
            float high = Long * Metre, middle = 2.72f;
            banner.lamps = new HallLamps
            {
                View = new Vector4(0, Wide * Metre, high, middle),
                // The lantern on the pillar beside it, and the small light that follows your pointer.
                LampsAt = new[] { new Vector3(1.55f, -1.15f, 2.75f), Vector3.zero },
                DoorsAt = new[] { new Vector3(-.2f, 0, 0), new Vector3(-.2f, 0, 0) },
            };
            var shade = banner.shade = Ui.Panel(root, "Shadow", new Color(0, 0, 0, .8f), false); // it hangs before the wall
            shade.sprite = Theme.Soft;
            shade.type = UnityEngine.UI.Image.Type.Sliced;
            Ui.Stretch(shade.rectTransform, -44, 70, -44, -30);
            // The rod hangs still; the cloth's shadow under it is the cloth's own.
            var cloth = banner.Piece("banner", new Rect(0, 0, Wide, Long), 14, 48);
            var rod = banner.Piece("banner-rod", new Rect(Wide / 2 - 1.8f, -.35f - .09f, 3.6f, .7f), 1, 1);
            rod.Still = true;
            banner.Ready = cloth.Picture != null;
            return banner;
        }

        public WovenPiece Piece(string picture, Rect area, int across, int down)
        {
            var piece = Ui.Stretch(Ui.Rect(transform, picture)).gameObject.AddComponent<WovenPiece>();
            piece.Set(this, lamps, area, across, down);
            var stuff = Flat.RawTexture("Menu/" + picture, TextureWrapMode.Clamp);
            piece.Show(stuff, stuff == null ? null : Flat.RawTexture("Menu/" + picture + "-form", TextureWrapMode.Clamp));
            piece.enabled = stuff != null;
            pieces.Add(piece);
            return piece;
        }

        /// <summary>Fastens something to the cloth here: it goes where the cloth goes.</summary>
        public void Hang(RectTransform thing, Vector2 at) => hung.Add((thing, at, thing.anchoredPosition));

        /// <summary>Holds a light to this place, or takes it away.</summary>
        public void Warm(Vector2 at, bool on)
        {
            if (on) { warmWanted = at; if (warmth < .02f) warm = at; }
            else if (at != warmWanted) return; // another word has it already
            warmthWanted = on ? 1 : 0;
        }

        // ---- how the cloth hangs ----

        /// <summary>Where a point of the cloth is now (in units, from its top left corner), how far its fold stands out, and how it is turned.</summary>
        internal Vector2 At(float x, float y, out float stands, out float turn)
        {
            float u = x / Wide, v = Mathf.Clamp01(y / Long), t = Anim.Reduced ? 0 : Anim.Now % 3600;
            const float Pi2 = Mathf.PI * 2;
            float loose = .30f + .70f * v; // the rings hold it at the top
            float a1 = u * Pi2 * 1.55f + .7f + v * .9f + .35f * Mathf.Sin(t * .43f), a2 = u * Pi2 * 2.9f + 2.1f - v * 1.6f - t * .31f, a3 = v * 7.5f - t * 1.25f + u * 1.8f;
            float deep1 = .17f * loose, deep2 = .070f * loose, deep3 = (.035f + .10f * wind) * v;
            stands = deep1 * Mathf.Sin(a1) + deep2 * Mathf.Sin(a2) + deep3 * Mathf.Sin(a3);
            float slope = (deep1 * Mathf.Cos(a1) * Pi2 * 1.55f + deep2 * Mathf.Cos(a2) * Pi2 * 2.9f + deep3 * Mathf.Cos(a3) * 1.8f) / Wide;
            turn = Mathf.Atan(slope);
            float swing = v * v * (.030f * Mathf.Sin(t * .52f + .6f) + .014f * Mathf.Sin(t * 1.13f) + .20f * gust);
            // Where a fold turns away you see less of the cloth: its picture draws together there.
            float draw = -.018f * loose * Mathf.Sin(2 * a1);
            float lift = -.10f * v * v * Mathf.Abs(gust) + .012f * v * Mathf.Sin(a3);
            return new Vector2(x + swing + draw, y + lift);
        }

        void LateUpdate()
        {
            float dt = Anim.Dt;
            if (Anim.Reduced) { gust = wind = Draught = 0; warmth = warmthWanted; warm = warmWanted; }
            else
            {
                Draught = Mathf.Lerp(Draught, 0, 1 - Mathf.Exp(-2.2f * dt));
                wind = Mathf.Lerp(wind, Mathf.Clamp01(Draught), 1 - Mathf.Exp(-3 * dt));
                gust = Mathf.Lerp(gust, -.55f * Mathf.Clamp01(Draught) * (.8f + .2f * Mathf.Sin(Anim.Now * 5)), 1 - Mathf.Exp(-2.6f * dt));
                warmth = Mathf.Lerp(warmth, warmthWanted, 1 - Mathf.Exp(-9 * dt));
                warm = Vector2.Lerp(warm, warmWanted, 1 - Mathf.Exp(-14 * dt));
            }
            var at = World(warm.x, warm.y);
            lamps.LampsAt[1] = new Vector3(at.x - .25f, -1.05f, at.y + .10f);
            lamps.LampPower[1] = .30f * warmth;
            lamps.LampPower[0] = .85f;
            lamps.KeyAt[0] = new Vector3(World(Wide / 2, 2.0f).y / .44f, .95f, 0);
            lamps.KeyAt[1] = new Vector3(World(Wide / 2, 5.6f).y / .44f, .80f, 0);
            // The lantern on its right throws its shadow to the left, a little further whenever the flame ducks.
            float flame = HallLamps.Flame(0, Anim.Now % 3600);
            shade.rectTransform.anchoredPosition = new Vector2(-16 + 10 * flame + 60 * gust, 0);
            foreach (var p in pieces) if (!p.Still) p.SetVerticesDirty();
            foreach (var (rect, spot, home) in hung)
            {
                if (rect == null) continue;
                var now = At(spot.x, spot.y, out float stands, out float turn);
                rect.anchoredPosition = home + new Vector2(now.x - spot.x, spot.y - now.y) * Unit;
            }
        }

        internal static Vector2 World(float x, float y) => new Vector2((x - Wide / 2) * Metre, 2.72f + (Long / 2 - y) * Metre);
        internal static float Depth(float stands) => -.35f - stands * Metre;
    }

    /// <summary>A piece of the banner: the cloth itself, a word on it, a mark. All of them follow the same folds.</summary>
    public sealed class WovenPiece : HallSurface
    {
        WovenBanner banner;
        Rect area; // units from the cloth's top left corner, y downwards
        int across, down;
        public bool Still;
        /// <summary>Its size, from its middle.</summary>
        public float Size = 1;
        public float Bright = 1;

        internal void Set(WovenBanner on, HallLamps light, Rect where, int columns, int rows)
        {
            Begin(light, new Rect(where.x / WovenBanner.Wide, 1 - (where.y + where.height) / WovenBanner.Long, where.width / WovenBanner.Wide, where.height / WovenBanner.Long));
            banner = on;
            area = where;
            across = columns;
            down = rows;
        }

        protected override void OnPopulateMesh(UnityEngine.UI.VertexHelper vh)
        {
            vh.Clear();
            if (Picture == null || Size <= .001f) return;
            var r = rectTransform.rect;
            var v = UIVertex.simpleVert;
            v.color = color;
            for (int i = 0; i <= across; i++)
                for (int j = 0; j <= down; j++)
                {
                    float a = i / (float)across, b = j / (float)down, stands = .06f, turn = 0;
                    var spot = new Vector2(area.x + (.5f + (a - .5f) * Size) * area.width, area.y + (.5f + (b - .5f) * Size) * area.height);
                    var at = Still ? spot : banner.At(spot.x, spot.y, out stands, out turn);
                    v.position = new Vector3(r.xMin + at.x * WovenBanner.Unit, r.yMax - at.y * WovenBanner.Unit);
                    var world = WovenBanner.World(at.x, at.y);
                    v.uv0 = new Vector4(a, 1 - b, world.x, world.y);
                    v.uv1 = new Vector4(turn, WovenBanner.Depth(stands), 2, Bright * (Still ? 1 : 1 + 1.5f * Mathf.Clamp(stands, -.22f, .12f))); // less light reaches into a fold
                    vh.AddVert(v);
                    if (i == 0 || j == 0) continue;
                    int n = i * (down + 1) + j;
                    vh.AddTriangle(n - down - 2, n - down - 1, n);
                    vh.AddTriangle(n - down - 2, n, n - 1);
                }
        }
    }

    /// <summary>
    /// One of the menu's words. At rest it is ivory. Pointed at (or reached with the keys) a light comes to it and two gold
    /// marks begin to show beside it; the page you are on has them whole, and its word in gold.
    /// </summary>
    public sealed class BannerWord : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, ISelectHandler, IDeselectHandler, IPointerDownHandler, IPointerUpHandler
    {
        static readonly Color Rest = new Color(.90f, .88f, .84f), Lit = new Color(1.0f, .98f, .93f), Gold = new Color(1.0f, .77f, .38f);
        WovenBanner banner;
        WovenPiece word, one, two;
        Vector2 middle;
        bool over, focused, down;
        float mark, speed, gold, press;

        /// <summary>The page this word stands for is open.</summary>
        public bool On;

        public static BannerWord Create(WovenBanner banner, GameObject button, string word, float y, float half)
        {
            var w = button.AddComponent<BannerWord>();
            w.banner = banner;
            w.middle = new Vector2(WovenBanner.Wide / 2, y);
            w.word = banner.Piece("banner-" + word.ToLowerInvariant(), new Rect(WovenBanner.Wide / 2 - 1.05f, y - .36f, 2.1f, .72f), 10, 3);
            w.one = banner.Piece("banner-mark", new Rect(WovenBanner.Wide / 2 - half - .36f, y - .36f + .04f, .36f, .72f), 2, 2);
            w.two = banner.Piece("banner-mark", new Rect(WovenBanner.Wide / 2 + half, y - .36f + .04f, .36f, .72f), 2, 2);
            w.one.Size = w.two.Size = 0;
            return w;
        }

        public bool Ready => word.Picture != null;

        public void OnPointerEnter(PointerEventData e) { over = true; Tell(); }
        public void OnPointerExit(PointerEventData e) { over = down = false; Tell(); }
        public void OnSelect(BaseEventData e) { focused = true; Tell(); }
        public void OnDeselect(BaseEventData e) { focused = false; Tell(); }
        public void OnPointerDown(PointerEventData e) => down = true;
        public void OnPointerUp(PointerEventData e) => down = false;
        void OnDisable() { over = focused = down = false; Tell(); }
        void Tell() { if (banner != null) banner.Warm(middle, over || focused); }

        void LateUpdate()
        {
            float dt = Anim.Dt, want = On ? 1 : over || focused ? .62f : 0;
            if (Anim.Reduced) { mark = want; gold = On ? 1 : 0; press = down ? 1 : 0; }
            else
            {
                // The marks open like a held breath let go: a little past their size, and back.
                for (float left = dt; left > 0; left -= .008f)
                {
                    float step = Mathf.Min(left, .008f);
                    speed += ((want - mark) * 260 - speed * 21) * step;
                    mark = Mathf.Max(0, mark + speed * step);
                }
                gold = Mathf.MoveTowards(gold, On ? 1 : 0, dt * 5);
                press = Mathf.Lerp(press, down ? 1 : 0, 1 - Mathf.Exp(-26 * dt));
            }
            one.Size = two.Size = mark;
            word.Size = 1 - .035f * press + .025f * gold + (Anim.Reduced ? 0 : .02f * Mathf.Clamp01(mark) * (1 - gold));
            word.color = Color.Lerp(over || focused ? Lit : Rest, Gold, gold);
        }
    }
}
