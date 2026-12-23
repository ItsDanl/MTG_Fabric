using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace MTGFabric.UI
{
    /// <summary>
    /// The hall behind every menu page. First the entrance: two doors, Singleplayer and Multiplayer. Choosing one walks
    /// through it into the room with a door for every way to play; choosing there steps up to that door, and its setup
    /// stands beside it. The door you point at opens a little. Everything is one building, rendered by
    /// tools/art/menu/temple.py into Resources/Menu/(entrance|modes)-(idle|door) and gate-(door). Every picture exists
    /// twice, with its lamps low and (-lit) high; <see cref="HallGlow"/> blends the two so that the light is alive.
    /// </summary>
    public sealed class MenuHall : MonoBehaviour
    {
        public const string Single = "single", Multi = "multi";
        public static string Door(PlayKind kind) => kind.ToString().ToLowerInvariant();

        /// <summary>Where a door stands in its picture, as fractions of it (from the left and the bottom).</summary>
        struct Place
        {
            public float Left, Right, Bottom, Top; // the whole door with its frame
            public Rect Opening;                   // what the two leaves close
            public Place(float left, float right, float bottom, float top, float x0, float y0, float x1, float y1)
            {
                Left = left; Right = right; Bottom = bottom; Top = top;
                Opening = Rect.MinMaxRect(x0, y0, x1, y1);
            }
        }

        // Written down by temple.py (t-entrance.json, t-modes.json, t-commander.json).
        static readonly Dictionary<string, Place> EntranceDoors = new Dictionary<string, Place>
        {
            [Single] = new Place(0.2359f, 0.4246f, 0.0991f, 0.8221f, 0.267f, 0.129f, 0.3969f, 0.5168f),
            [Multi] = new Place(0.5754f, 0.7641f, 0.0991f, 0.8221f, 0.6031f, 0.129f, 0.733f, 0.5168f),
        };
        static readonly Dictionary<string, Place> ModeDoors = new Dictionary<string, Place>
        {
            ["commander"] = new Place(0.2238f, 0.3964f, 0.0991f, 0.7726f, 0.2551f, 0.129f, 0.369f, 0.5032f),
            ["overlord"] = new Place(0.4137f, 0.5863f, 0.0991f, 0.7726f, 0.443f, 0.129f, 0.557f, 0.5032f),
            ["campaign"] = new Place(0.6036f, 0.7762f, 0.0991f, 0.7726f, 0.631f, 0.129f, 0.7449f, 0.5032f),
        };
        static readonly Place CloseUpDoor = new Place(0.1297f, 0.3432f, 0.0747f, 0.9089f, 0.166f, 0.1117f, 0.3069f, 0.5752f); // every close-up is taken from the same spot

        static readonly HallLamps RoomLamps = new HallLamps
        {
            Lamps = new[] { new Vector2(.1892f, .4803f), new Vector2(.8108f, .4803f) },
            Windows = new[] { Rect.MinMaxRect(.4449f, .2731f, .5551f, .7673f), Rect.MinMaxRect(.8356f, .2731f, .9458f, .7673f) },
        };
        static readonly HallLamps ModeLamps = new HallLamps
        {
            Lamps = new[] { new Vector2(.1892f, .4803f), new Vector2(.4024f, .4803f), new Vector2(.5976f, .4803f), new Vector2(.8108f, .4803f) },
            Windows = new[] { Rect.MinMaxRect(.8356f, .2731f, .9458f, .7673f) },
        };
        static readonly HallLamps NearLamps = new HallLamps
        {
            Lamps = new[] { new Vector2(.1151f, .5103f), new Vector2(.3577f, .5103f) },
            Windows = new[] { Rect.MinMaxRect(.7825f, .2822f, .9425f, .8554f) },
            Scale = 1.24f,
        };

        const float LitMargin = .06f; // how much wall the picture of an open door shows on both sides (temple.py)
        const float Shape = 3440f / 1440;
        const float WalkTime = .5f, BackTime = .5f, StepTime = .55f, SwingTime = .5f, DipTime = .14f;
        const float Leaving = .1f;         // the part of the walk in which the picture of the open door gives way to its leaves
        const float Ajar = 58;             // how far a door stands open in its picture, in degrees
        const float Away = 15, Wide = 17.44f; // where temple.py put the camera, and how much wall it sees from there

        /// <summary>One room seen from its middle: a picture, and over it one of each door standing open.</summary>
        sealed class Room
        {
            public string Name;
            public Dictionary<string, Place> Doors;
            public RectTransform Root;
            public CanvasGroup Group;
            public RawImage Idle;
            public HallGlow Glow;
            public HallAir Air;
            public readonly Dictionary<string, HallGlow> LitGlow = new Dictionary<string, HallGlow>();
            public readonly Dictionary<string, RawImage> Lit = new Dictionary<string, RawImage>();
            public readonly Dictionary<string, Swing> Swings = new Dictionary<string, Swing>();
            public readonly Dictionary<string, RectTransform> Spots = new Dictionary<string, RectTransform>();
        }

        /// <summary>A door on its way between closed and open: what lies behind it, and its two leaves turning.</summary>
        sealed class Swing
        {
            public float Open; // 0 closed, 1 as its picture shows it
            public RawImage Behind;
            public DoorLeaves Leaves;
            // First the leaves turn; then the picture with its light on the wall comes up under them. Its own open leaves reach
            // over the wall, so they would show around leaves that are still turning.
            public float Turn => Ajar * Smooth(Mathf.Clamp01(Open / .75f));
            public float Picture => Smooth(Mathf.Clamp01((Open - .75f) / .13f));
            public float View => 1 - Mathf.Clamp01((Open - .88f) / .12f); // goes only when the picture is all there, or the closed door shows through
        }

        Room entrance, modes;
        RectTransform beyond, near;
        RectMask2D nearEdge;
        RawImage nearPicture;
        HallGlow nearGlow;
        HallAir nearAir;
        Image shade, veil, light;
        DoorLeaves leaves;
        readonly Dictionary<string, Texture2D> closeLit = new Dictionary<string, Texture2D>();
        readonly Dictionary<string, Texture2D> close = new Dictionary<string, Texture2D>();
        bool keys, loaded; // keys: the keyboard was used last, not the mouse
        string pointed, bright = Single, through = Single; // through: the door between the two rooms
        string standing; // at which close-up; null = in the middle of a room
        bool inside;     // past the first doors
        float walk, step, veiled, veilWanted, middle, beside, nearShown, nearLight;
        Vector2 size, picture, home; // home: where a room's picture has its middle
        float walkStarted, dip;
        RawImage outside;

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
            entrance = MakeRoom(root, "entrance", EntranceDoors, RoomLamps);
            // The second room is seen through the opening of the door between them, until you stand in it.
            beyond = Ui.Rect(root, "Through the door");
            beyond.gameObject.AddComponent<RectMask2D>();
            modes = MakeRoom(beyond, "modes", ModeDoors, ModeLamps);
            // While it is still far away, the opening shows more than the picture holds: its dark top and its floor just run on.
            Ui.Anchor(modes.Idle.rectTransform, 0, -.5f, 1, 1.5f);
            modes.Idle.uvRect = new Rect(0, -.5f, 1, 2);
            Ui.Anchor(modes.Glow.rectTransform, 0, -.5f, 1, 1.5f);
            modes.Glow.Part = new Rect(0, -.5f, 1, 2);
            var above = Ui.Panel(modes.Root, "Above", Theme.Hex("#0D0B08"), false); // the ceiling lies in the dark
            Ui.Anchor(above.rectTransform, 0, .995f, 1, 1.5f);
            outside = Picture(beyond, "Outside"); // what was behind the door while you stood in front of it
            outside.color = Color.clear;
            light = Ui.Panel(beyond, "Light", Color.clear, false);
            Ui.Stretch(light.rectTransform);
            leaves = new DoorLeaves(root, "Leaves", RoomLamps);
            near = Ui.Rect(root, "Close up");
            nearEdge = near.gameObject.AddComponent<RectMask2D>();
            nearPicture = Picture(near, "Door");
            nearGlow = HallGlow.Create(near, NearLamps, new Rect(0, 0, 1, 1));
            nearAir = HallAir.Create(near, NearLamps, new[] { CloseUpDoor.Opening });
            near.gameObject.SetActive(false);
            shade = Ui.Panel(root, "Rail shade", Color.white, false);
            shade.sprite = RailShade();
            Ui.Anchor(shade.rectTransform, 0, 0, 0, 1);
            shade.rectTransform.offsetMax = new Vector2(520, 0);
            veil = Ui.Panel(root, "Veil", Color.clear, false);
            Ui.Stretch(veil.rectTransform);
        }

        static Room MakeRoom(Transform parent, string name, Dictionary<string, Place> doors, HallLamps lamps)
        {
            var room = new Room { Name = name, Doors = doors, Root = Ui.Rect(parent, name) };
            room.Root.anchorMin = room.Root.anchorMax = new Vector2(.5f, .5f);
            room.Group = room.Root.gameObject.AddComponent<CanvasGroup>();
            room.Idle = Picture(room.Root, "Idle");
            room.Glow = HallGlow.Create(room.Root, lamps, new Rect(0, 0, 1, 1));
            foreach (string door in doors.Keys)
            {
                // Its light falls on the wall beside it, so the picture's sides fade into the one below.
                var part = Ui.Rect(room.Root, "Open " + door);
                part.gameObject.AddComponent<RectMask2D>().softness = new Vector2Int(70, 0);
                var p = doors[door];
                float left = Mathf.Max(0, p.Left - LitMargin), right = Mathf.Min(1, p.Right + LitMargin);
                Ui.Anchor(part, left, 0, right, 1);
                var img = room.Lit[door] = Picture(part, "Picture");
                img.color = new Color(1, 1, 1, 0);
                var glow = room.LitGlow[door] = HallGlow.Create(part, lamps, new Rect(left, 0, right - left, 1));
                glow.Cut = true;
                glow.color = img.color;
            }
            foreach (string door in doors.Keys)
            {
                var swing = room.Swings[door] = new Swing { Behind = Picture(room.Root, "Behind " + door) };
                var o = doors[door].Opening;
                Ui.Anchor(swing.Behind.rectTransform, o.xMin, o.yMin, o.xMax, o.yMax);
                swing.Behind.color = Color.clear;
                swing.Leaves = new DoorLeaves(room.Root, "Leaves of " + door, lamps);
            }
            room.Air = HallAir.Create(room.Root, lamps, doors.Values.Select(p => p.Opening).ToArray());
            foreach (string door in doors.Keys)
            {
                var spot = room.Spots[door] = Ui.Rect(room.Root, "Door " + door);
                var p = doors[door];
                Ui.Anchor(spot, p.Left, p.Bottom, p.Right, p.Top);
            }
            return room;
        }

        static RawImage Picture(Transform parent, string name)
        {
            var img = Ui.Rect(parent, name).gameObject.AddComponent<RawImage>();
            img.raycastTarget = false;
            img.enabled = false;
            Ui.Stretch(img.rectTransform);
            return img;
        }

        Room RoomOf(string door) => entrance.Doors.ContainsKey(door) ? entrance : modes.Doors.ContainsKey(door) ? modes : null;

        /// <summary>The part of a room a door takes up: its button goes in here.</summary>
        public RectTransform Spot(string door) => RoomOf(door).Spots[door];

        /// <summary>The door the keyboard is on.</summary>
        public void Favour(string door) { if (RoomOf(door) != null) bright = door; }
        public void Point(string door, bool on)
        {
            if (on) pointed = door;
            else if (pointed == door) pointed = null;
        }

        /// <summary>To the two first doors: straight there from a page, on foot from the next room.</summary>
        public void Entrance() => Go(false, through);

        /// <summary>Through one of the first doors, into the room with the ways to play.</summary>
        public void Enter(string door) => Go(true, door);

        void Go(bool on, string door)
        {
            veilWanted = 0;
            through = door;
            if (standing != null || step > .5f) walk = on ? 1 : 0; // coming from a page: that room is simply there
            else if (inside != on) walkStarted = Anim.Now;
            inside = on;
            standing = null;
            Reach();
        }

        /// <summary>
        /// The doors you are on your way to can be chosen with the keys at once: the menu puts its focus on one before you
        /// have arrived. The mouse waits until they stand still.
        /// </summary>
        void Reach()
        {
            bool here = standing == null;
            entrance.Group.interactable = here && !inside;
            modes.Group.interactable = here && inside;
            entrance.Root.gameObject.SetActive(walk < 1 && step < 1 || here && !inside);
            beyond.gameObject.SetActive(walk > 0 && step < 1 || here && inside);
            modes.Group.alpha = walk > 0 ? 1 : 0;
        }

        /// <summary>Steps up to one door.</summary>
        public void StepUp(PlayKind kind)
        {
            veilWanted = 0;
            string door = Door(kind);
            if (!modes.Doors.ContainsKey(door)) { Stand("empty"); return; } // Standard and Test have no door of their own
            Favour(door);
            Stand(door);
        }

        /// <summary>To a quiet stretch of wall: behind the pages that aren't about playing.</summary>
        public void Aside()
        {
            Stand("empty");
            veilWanted = .35f;
        }

        void Stand(string where)
        {
            if (Close(where) == null) return;
            standing = where;
            walk = inside ? 1 : 0;
        }

        Texture2D Close(string where)
        {
            if (!close.TryGetValue(where, out var tex) || tex == null) close[where] = tex = Flat.RawTexture("Menu/gate-" + where, TextureWrapMode.Clamp);
            return tex;
        }
        Texture2D CloseLit(string where)
        {
            if (!closeLit.TryGetValue(where, out var tex) || tex == null) closeLit[where] = tex = Flat.RawTexture("Menu/gate-" + where + "-lit", TextureWrapMode.Clamp);
            return tex;
        }

        void ShowClose()
        {
            if (standing == null || nearPicture.enabled && nearPicture.texture == Close(standing)) return;
            nearPicture.texture = Close(standing);
            nearPicture.enabled = true;
            // Reading a close-up takes a moment. If it wasn't read ahead, its light waits until you stand there: one short stop, not two.
            nearGlow.Picture = closeLit.TryGetValue(standing, out var lit) ? lit : null;
            nearLight = nearGlow.Picture != null ? 1 : 0;
            nearAir.Open(0, standing == "empty" ? 0 : 1);
        }

        /// <summary>Reads the big close-ups while nothing moves, so that stepping up to a door doesn't have to wait for them.</summary>
        IEnumerator ReadAhead()
        {
            // A font draws each one the first time it is asked for, and a new page asks for many at once.
            foreach (var font in new[] { Theme.Display, Theme.Body, Theme.Body == null ? null : Theme.Body.fontWeightTable[7].regularTypeface })
                for (int c = 32; font != null && c < 127; c += 12)
                {
                    do yield return null;
                    while (Moving);
                    font.TryAddCharacters(string.Concat(Enumerable.Range(c, 12).Where(i => i < 127).Select(i => (char)i)));
                }
            foreach (string where in new[] { "empty", "commander", "overlord", "campaign" })
                for (int half = 0; half < 2; half++)
                {
                    do yield return Anim.Wait(.12f);
                    while (Moving);
                    if (half == 0) Close(where); else CloseLit(where);
                }
        }

        /// <summary>The close-ups are big: let go of them while a game is played.</summary>
        void OnDisable()
        {
            foreach (var tex in close.Values.Concat(closeLit.Values)) if (tex != null) Destroy(tex);
            close.Clear();
            closeLit.Clear();
            nearGlow.Picture = null;
            nearPicture.texture = null;
            nearPicture.enabled = false;
            pointed = standing = null;
            Settle();
            step = dip = 0;
            StopAllCoroutines();
        }

        void OnEnable()
        {
            size = Vector2.zero;
            if (entrance != null) { StopAllCoroutines(); StartCoroutine(Load()); }
        }

        void Start() { if (!loaded) { StopAllCoroutines(); StartCoroutine(Load()); } }

        bool Moving => walk > 0 && walk < 1 || step > 0 && step < 1 || dip > 0;

        static float Smooth(float t) => t * t * (3 - 2 * t);

        void LateUpdate()
        {
            var room = ((RectTransform)transform).rect.size;
            if (room.x < 1 || room.y < 1) return;
            if (room != size) { size = room; Arrange(); }
            float dt = Anim.Dt;
            if (Input.anyKeyDown)
            {
                keys = !Input.GetMouseButtonDown(0) && !Input.GetMouseButtonDown(1);
                if (Anim.Now > walkStarted + .4f && walk > 0 && walk < 1) walk = inside ? 1 : 0; // any key or click: be there at once
            }

            float wantWalk = inside ? 1 : 0;
            float wantStep = standing != null ? 1 : 0;
            if (Anim.Reduced)
            {
                // Nothing travels: the hall dims, the next place is there, and it comes back up.
                bool moved = walk != wantWalk || step != wantStep || standing != null && nearPicture.texture != Close(standing);
                dip = Mathf.MoveTowards(dip, moved ? 1 : 0, dt / DipTime);
                if (moved && dip >= 1) { walk = wantWalk; step = wantStep; ShowClose(); }
            }
            else
            {
                dip = 0;
                walk = Mathf.MoveTowards(walk, wantWalk, dt / (inside ? WalkTime : BackTime));
                step = Mathf.MoveTowards(step, wantStep, dt / StepTime);
                if (standing != null) ShowClose();
            }

            if (standing != null && modes.Doors.ContainsKey(standing)) stood = standing;
            else if (standing != null) stood = null;
            float near = Smooth(step);
            opposite = Anim.Reduced ? 0 : standing != null ? Smooth(Mathf.Clamp01(near * 2)) : Smooth(Mathf.Clamp01((step - .15f) / .6f));
            Glimmer(entrance, dt, walk > 0 ? through : null);
            Glimmer(modes, dt, standing != null && modes.Lit.ContainsKey(standing) ? standing : null);
            entrance.Group.blocksRaycasts = standing == null && walk <= 0;
            modes.Group.blocksRaycasts = standing == null && walk >= 1;
            Reach();
            if (standing != null && step >= 1 && nearPicture.enabled)
            {
                if (nearGlow.Picture == null) nearGlow.Picture = closeLit.TryGetValue(standing, out var read) ? read : CloseLit(standing);
                else nearLight = Mathf.MoveTowards(nearLight, 1, dt * 4);
            }
            if (leaving != null)
            {
                leavingFor += dt / .18f;
                leaving.GetComponent<CanvasGroup>().alpha = 1 - Smooth(Mathf.Clamp01(leavingFor));
                if (leavingFor >= 1) Settle();
            }
            Walk(Smooth(walk));
            StepCloser(near);

            if (arrival != null) arrival.alpha = Mathf.Clamp01((walk - .75f) * 4);
            veiled = Mathf.MoveTowards(veiled, veilWanted, dt * 3);
            veil.color = new Color(.03f, .04f, .036f, Mathf.Max(veiled, Smooth(dip)));
        }

        // From the middle of the room a door is seen from the side, in the close-up from straight ahead. On the way its leaves turn from
        // the one view (0) into the other (1); only then does the close-up come up over them, or go.
        float opposite;
        const float NameShift = .0213f; // how far a door's name lies from its opening's middle, for every width that you stand aside

        /// <summary>The door you point at swings open; so does the one you are walking through.</summary>
        void Glimmer(Room room, float dt, string open)
        {
            int which = 0;
            foreach (var kv in room.Lit)
            {
                string door = kv.Key;
                var swing = room.Swings[door];
                bool want = kv.Value.enabled && (open != null ? door == open : door == pointed || pointed == null && keys && door == bright);
                swing.Open = Mathf.MoveTowards(swing.Open, want ? 1 : 0, dt / SwingTime);
                bool turns = !Anim.Reduced && swing.Behind.texture != null;
                float a = turns ? swing.Picture : Smooth(swing.Open);
                if (room == entrance && door == open) a *= 1 - Mathf.Clamp01(walk / Leaving); // the way itself is drawn from here on
                bool stepping = room == modes && door == stood && step > 0 && step < 1;
                if (stepping) a *= 1 - Mathf.Clamp01(opposite * 2.5f); // its open leaves stand as seen from the side
                kv.Value.color = room.LitGlow[door].color = new Color(1, 1, 1, a);
                room.Air.Open(which++, a);

                // On its way the door is two leaves turning; standing still it is the picture, with its real shadows.
                bool turning = turns && swing.Open > 0 && (swing.Open < 1 || stepping) && !(room == entrance && walk > 0 && walk < 1);
                swing.Leaves.Show(turning);
                swing.Behind.enabled = turning;
                swing.Behind.color = new Color(1, 1, 1, stepping ? 1 : swing.View);
                if (!turning) continue;
                var o = room.Doors[door].Opening;
                float turned = stepping ? opposite : 0, shift = turned * Aside(o) * NameShift * o.width * picture.x;
                swing.Behind.rectTransform.anchoredPosition = new Vector2(-shift, 0);
                Turn(room, door, swing.Leaves, new Vector2((o.center.x - .5f) * picture.x - shift, (o.center.y - .5f) * picture.y),
                    new Vector2(o.width * picture.x, o.height * picture.y), 1, 1 - turned);
            }
        }

        /// <summary>How far beside a door the camera of its room stands, in widths of the door.</summary>
        static float Aside(Rect opening) => (.5f - opening.center.x) / opening.width;

        /// <summary>Puts a door's two leaves where they are now. <paramref name="scale"/> is how much nearer you stand than the
        /// room's camera, <paramref name="beside"/> how much of its way to the side of the door is left.</summary>
        static void Turn(Room room, string door, DoorLeaves leaves, Vector2 at, Vector2 gap, float scale, float beside, float turn = -1)
        {
            var p = room.Doors[door];
            float from = Mathf.Max(0, p.Left - LitMargin), to = Mathf.Min(1, p.Right + LitMargin);
            var glow = room.Glow.Picture;
            var litGlow = room.LitGlow[door].Picture;
            leaves.Set(room.Idle.texture, glow, room.Lit[door].texture, litGlow, new Rect(from, 0, to - from, 1), p.Opening,
                at, gap, turn < 0 ? room.Swings[door].Turn : turn, Ajar, scale, beside, Away, Wide, Aside(p.Opening));
        }

        /// <summary>From the middle of the entrance (0) through the door into the middle of the next room (1).</summary>
        void Walk(float t)
        {
            bool walking = t > 0 && t < 1;
            leaves.Show(walking);
            light.color = walking ? new Color(1, .72f, .38f, .55f * (1 - t) * (1 - t)) : Color.clear;
            var opening = entrance.Doors[through].Opening;
            // How far the opening must grow to be past every edge of the screen.
            var gap = new Vector2(opening.width * picture.x, opening.height * picture.y);
            var from = home + new Vector2((opening.center.x - .5f) * picture.x, (opening.center.y - .5f) * picture.y);
            float full = Mathf.Max(size.x / gap.x, size.y / gap.y) * 1.02f;
            float scale = Mathf.Pow(full, t); // an even pace: every moment grows by the same share
            var at = Vector2.Lerp(from, Vector2.zero, (scale - 1) / (full - 1)); // the opening's middle on screen
            entrance.Root.sizeDelta = picture;
            entrance.Root.localScale = Vector3.one * (walking ? scale : 1);
            entrance.Root.anchoredPosition = walking ? at + (home - from) * scale : home;

            beyond.anchorMin = beyond.anchorMax = new Vector2(.5f, .5f);
            beyond.sizeDelta = walking ? gap * scale : size;
            beyond.anchoredPosition = walking ? at : Vector2.zero;
            // The room behind is farther away, so it grows more slowly, and fills the screen when you stand in it.
            float depth = Mathf.Lerp(.42f, 1, Mathf.Sqrt((scale - 1) / (full - 1)));
            modes.Root.sizeDelta = picture;
            modes.Root.localScale = Vector3.one * (walking ? depth : 1);
            modes.Root.anchoredPosition = walking ? home * depth : home;
            outside.enabled = false;
            if (!walking) return;
            var swing = entrance.Swings[through];
            outside.texture = swing.Behind.texture;
            outside.enabled = outside.texture != null;
            outside.color = new Color(1, 1, 1, 1 - Smooth(Mathf.Clamp01(t * 5)));
            float turn = Mathf.Lerp(swing.Turn, 88, Mathf.Clamp01((t - Leaving) * 2)); // not before the picture is gone
Turn(entrance, through, leaves, at, gap * scale, scale, 1 - t, turn);
        }

        /// <summary>From the middle of a room (0) to one of its doors (1). Both pictures show the same wall, so they move as one.</summary>
        void StepCloser(float t)
        {
            near.gameObject.SetActive(t > 0);
            // Going back, only the door itself is still seen close up. The wall beside it is dark, and nothing covers it any more.
            bool leaving = standing == null && !Anim.Reduced;
            nearEdge.padding = new Vector4(0, 0, leaving ? (1 - CloseUpDoor.Opening.xMax - .06f) * nearSize.x : 0, 0);
            nearEdge.softness = new Vector2Int(Mathf.RoundToInt(Mathf.Max(leaving ? 120 : 0, 420 * Mathf.Min(1, 3 - 3 * t))), 0); // on the way its left edge is in sight
            foreach (var slab in slabs) // it comes to rest beside the door as you do
            {
                if (slab.rect == null || slab.rect == leaving) continue;
                float there = standing == null ? 1 : Smooth(Mathf.Clamp01(t * 2 - 1));
                Ui.GetOrAdd<CanvasGroup>(slab.rect.gameObject).alpha = there;
                slab.rect.anchoredPosition = new Vector2(slab.x + beside + (Anim.Reduced ? 0 : 60 * (1 - there)), slab.rect.anchoredPosition.y);
            }
            if (t <= 0) { nearShown = 0; return; }
            // Coming, the close-up takes over on the way. Going back it is the first thing to leave.
            float show = standing != null ? Mathf.Min(Mathf.Clamp01((t - .5f) * 5), stood == null ? 1 : Mathf.Clamp01((modes.Swings[stood].Open - .75f) * 5)) : // when the leaves stand as it shows them
                 Mathf.Clamp01(1 - (1 - step) * 4);
            nearShown = Anim.Reduced ? show : Mathf.MoveTowards(nearShown, show, Anim.Dt * 9);
            nearPicture.color = nearAir.color = new Color(1, 1, 1, nearShown);
            nearGlow.color = new Color(1, 1, 1, nearShown * nearLight);
            var room = inside ? modes : entrance;
            float scaleFar;
            if (inside && stood != null && modes.Doors.TryGetValue(stood, out var p))
            {
                var there = CloseUpDoor;
                scaleFar = there.Opening.width * nearSize.x / (p.Opening.width * picture.x);
                var a = home + new Vector2((p.Opening.center.x - .5f) * picture.x, (p.Opening.center.y - .5f) * picture.y);
                var b = nearHome + new Vector2((there.Opening.center.x - .5f) * nearSize.x, (there.Opening.center.y - .5f) * nearSize.y);
                // From the middle of the room a door is seen a little from the side: its name, which stands out of the wall, lies
                // beside where the close-up has it. The two pictures meet on the name, or it would be read double.
                b.x += Aside(p.Opening) * NameShift * there.Opening.width * nearSize.x;
                float s = Anim.Reduced ? 1 : Mathf.Lerp(1, scaleFar, t);
                var at = Anim.Reduced ? a : Vector2.Lerp(a, b, t);
                room.Root.localScale = Vector3.one * s;
                room.Root.anchoredPosition = at + (home - a) * s;
                float n = Anim.Reduced ? 1 : s / scaleFar;
                near.localScale = Vector3.one * n;
                near.anchoredPosition = Anim.Reduced ? nearHome : at + (nearHome - b) * n;
                return;
            }
            near.localScale = Vector3.one * (Anim.Reduced ? 1 : Mathf.Lerp(.96f, 1, t));
            near.anchoredPosition = nearHome;
        }
        string stood;
        Vector2 nearSize, nearHome;

        RectTransform leaving, leavingFrom;
        float leavingFor;
        /// <summary>A slab whose page is closed goes out softly: it stands over the hall, untouchable, until it is gone.</summary>
        public void LetGo(RectTransform slab)
        {
            // Only what you really stood in front of: while the menu is being built, every page is on for a moment.
            if (Anim.Reduced || standing == null || slab == null || !slab.gameObject.activeInHierarchy) return;
            Settle();
            leaving = slab;
            leavingFrom = (RectTransform)slab.parent;
            leavingFor = 0;
            slab.SetParent(transform.parent, false);
            var group = Ui.GetOrAdd<CanvasGroup>(slab.gameObject);
            group.blocksRaycasts = group.interactable = false;
        }

        /// <summary>Puts the slab back on its page, ready for the next time.</summary>
        public void Settle()
        {
            if (leaving == null) return;
            var group = leaving.GetComponent<CanvasGroup>();
            group.blocksRaycasts = group.interactable = true;
            group.alpha = 1;
            leaving.SetParent(leavingFrom, false);
            leaving.SetAsFirstSibling();
            leaving = null;
        }

        CanvasGroup arrival;
        /// <summary>Appears when you have walked in.</summary>
        public void ShowOnArrival(RectTransform thing)
        {
            arrival = Ui.GetOrAdd<CanvasGroup>(thing.gameObject);
            arrival.alpha = walk < 1 ? 0 : 1;
        }

        readonly List<RectTransform> centred = new List<RectTransform>();
        /// <summary>Keeps something in line with the middle of the rooms, whatever the screen's shape.</summary>
        public void KeepUnderMiddle(RectTransform thing)
        {
            centred.RemoveAll(t => t == null);
            centred.Add(thing);
            Centre(thing);
        }

        readonly List<(RectTransform rect, float x)> slabs = new List<(RectTransform, float)>();
        /// <summary>A slab that stands beside the close-up door, this far from the left edge on an ordinary screen.</summary>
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
            // The doors stand in the middle of what the menu's words leave free. A wider screen shows more wall.
            float high = Mathf.Max(size.y, (size.x > size.y * 2.6f ? 0 : size.x - 300) / Shape) + 6; // past the edges, or they'd show as a thin dark line
            picture = new Vector2(high * Shape, high);
            middle = Mathf.Min(150, picture.x / 2 - 3); // half the width of the words
            home = new Vector2(middle, 0);
            foreach (var thing in centred) Centre(thing);

            high = Mathf.Max(size.y, size.x / Shape);
            if (size.x / size.y > 2.6f) high = size.y;
            high += 4;
            nearSize = new Vector2(high * Shape, high);
            near.anchorMin = near.anchorMax = new Vector2(.5f, .5f);
            near.sizeDelta = nearSize;
            // On a very wide screen the door and its slab move together towards the middle; the wall is dark behind the words.
            beside = Mathf.Clamp((size.x - 1920) / 2 - 140, 0, 190);
            foreach (var slab in slabs) if (slab.rect != null) slab.rect.anchoredPosition = new Vector2(slab.x + beside, slab.rect.anchoredPosition.y);
            // On a squarer one the door is bigger, so it steps left to stay clear of the slab.
            float clear = Mathf.Max(0, high - 1090) * .85f;
            nearHome = new Vector2(beside - clear + (nearSize.x - size.x) / 2, 0);
        }

        IEnumerator Load()
        {
            void Show(RawImage view, string name)
            {
                if (view.texture == null) view.texture = Flat.RawTexture("Menu/" + name, TextureWrapMode.Clamp);
                view.enabled = view.texture != null;
            }
            void Glow(HallGlow view, string name)
            {
                if (view.Picture == null) view.Picture = Flat.RawTexture("Menu/" + name, TextureWrapMode.Clamp);
            }
            // One picture a frame, both rooms first, and nothing more while you walk: every reading is felt as a short stop.
            foreach (var room in new[] { entrance, modes })
            {
                Show(room.Idle, room.Name + "-idle");
                yield return null;
                Glow(room.Glow, room.Name + "-idle-lit");
                yield return null;
            }
            foreach (var room in new[] { entrance, modes })
                foreach (string door in room.Doors.Keys)
                {
                    var behind = room.Swings[door].Behind;
                    while (Moving) yield return null;
                    if (behind.texture == null) behind.texture = Flat.RawTexture("Menu/" + room.Name + "-" + door + "-way", TextureWrapMode.Clamp);
                    Show(room.Lit[door], room.Name + "-" + door);
                    yield return null;
                    while (Moving) yield return null;
                    Glow(room.LitGlow[door], room.Name + "-" + door + "-lit");
                    yield return null;
                }
            loaded = true;
            yield return ReadAhead();
        }

        static Sprite railShade;
        /// <summary>Dark behind the menu's words at the left edge, gone where the doors begin.</summary>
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

    /// <summary>
    /// The two leaves of a door, turning on their hinges towards you, as in temple.py. They start as the closed door's picture and
    /// end as the open door's: at that angle every point of a leaf shows the very pixel the picture has there, so the picture can
    /// take over unseen. Like the hall itself each of the two is drawn twice, lamps low and lamps high.
    /// </summary>
    public sealed class DoorLeaves
    {
        readonly DoorLeaf[] layers = new DoorLeaf[4];

        public DoorLeaves(Transform parent, string name, HallLamps lamps)
        {
            var root = Ui.Stretch(Ui.Rect(parent, name));
            for (int i = 0; i < 4; i++)
            {
                layers[i] = Ui.Stretch(Ui.Rect(root, new[] { "Closed", "Closed bright", "Open", "Open bright" }[i])).gameObject.AddComponent<DoorLeaf>();
                layers[i].raycastTarget = false;
                layers[i].Lamps = i % 2 == 1 ? lamps : null;
                layers[i].Opened = i > 1;
            }
            Show(false);
        }

        public void Show(bool on) => layers[0].transform.parent.gameObject.SetActive(on);

        /// <param name="cut">The part of the hall that the open door's picture shows.</param>
        /// <param name="opening">The opening in the hall's picture; <paramref name="at"/> and <paramref name="gap"/> are its middle and size on screen.</param>
        /// <param name="ajar">How far the leaves stand open in the picture, in degrees.</param>
        public void Set(Texture closed, Texture closedBright, Texture open, Texture openBright, Rect cut, Rect opening, Vector2 at, Vector2 gap,
            float turn, float ajar, float scale, float beside, float away, float wide, float aside)
        {
            float own = open == null ? 0 : Mathf.Clamp01((turn / ajar - .35f) / .65f); // seen edge-on in its picture, a leaf is too narrow to be shown flat
            var textures = new[] { closed, closedBright, open, openBright };
            for (int i = 0; i < 4; i++)
            {
                var l = layers[i];
                l.Set(textures[i]);
                l.Cut = cut; l.Opening = opening; l.Middle = at; l.Gap = gap;
                l.Turn = turn * Mathf.Deg2Rad; l.Ajar = ajar * Mathf.Deg2Rad;
                l.Eye = away / (opening.width * wide); l.Aside = aside;
                l.Scale = scale; l.Beside = beside;
                l.Shade = Mathf.Lerp(1, .6f, turn / ajar * (i < 2 ? 1 : 0)) * Mathf.Lerp(1, .75f, (turn - ajar) / 30);
                l.Strength = i < 2 ? 1 : own;
                l.SetVerticesDirty();
            }
        }
    }

    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class DoorLeaf : MaskableGraphic
    {
        // In widths of the opening: a leaf's front (its bronze stands out a little) and its back, from the line of its hinge.
        const float Front = -.013f, Back = .044f;
        const int Strips = 12, Rows = 8; // small pieces, so that the picture bends to the perspective
        Texture picture;
        public Rect Cut, Opening;
        public Vector2 Middle, Gap;
        public float Turn, Ajar, Eye, Aside, Scale = 1, Beside = 1, Shade = 1, Strength = 1;
        public bool Opened;
        public HallLamps Lamps;

        public override Texture mainTexture => picture != null ? picture : s_WhiteTexture;
        public void Set(Texture texture)
        {
            if (picture == texture) return;
            picture = texture;
            SetMaterialDirty();
        }

        /// <summary>A point of a leaf as you see it, from the middle of the opening, in widths and heights of the opening.</summary>
        Vector2 Seen(int side, float along, float behind, float up, float turn, float eye, float aside)
        {
            float cos = Mathf.Cos(turn), sin = Mathf.Sin(turn);
            float x = side * (.5f - along * cos - behind * sin), nearer = along * sin - behind * cos;
            float large = eye / Mathf.Max(eye - nearer, eye * .04f); // a leaf you walk past ends beside you, never behind your eyes
            const float level = .12f; // your eyes are a little above the middle of the door
            return new Vector2(aside + (x - aside) * large, level + (up - .5f - level) * large);
        }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            if (picture == null || Strength <= 0) return;
            float time = Anim.Now;
            for (int side = -1; side <= 1; side += 2)
            {
                for (int i = 0; i <= Strips; i++) Upright(vh, side, .5f * i / Strips, Front, time, i > 0);
                // The edge where the two leaves meet: you see it as soon as they stand open.
                Upright(vh, side, .5f, Front, time, false);
                Upright(vh, side, .5f, Back, time, true);
            }
        }

        /// <summary>One upright line of a leaf, joined to the line before it.</summary>
        void Upright(VertexHelper vh, int side, float along, float behind, float time, bool join)
        {
            // The closed door's picture doesn't show the edge, so there it wears the bronze beside it.
            float flat = behind > 0 ? along - .035f : along;
            // In the open door's picture the frame hides the leaf at its hinge: that strip is marble, and may only show in its own place.
            float strength = Opened && along < .1f ? Mathf.Clamp01((Strength - .85f) / .15f) : Strength;
            for (int j = 0; j <= Rows; j++)
            {
                float up = (float)j / Rows;
                var at = Seen(side, along, behind, up, Turn, Eye / Scale, Aside * Beside);
                var from = Opened ? Seen(side, along, behind, up, Ajar, Eye, Aside) : new Vector2(side * (.5f - flat), up - .5f);
                var place = Opening.center + Vector2.Scale(from, Opening.size); // in the picture of the hall
                var c = new Color(Shade * color.r, Shade * color.g, Shade * color.b, color.a * strength);
                if (Lamps != null) c.a *= Lamps.Level(place.x, Mathf.Clamp01(place.y), time);
                var uv = Opened ? new Vector2((place.x - Cut.x) / Cut.width, (place.y - Cut.y) / Cut.height) : place;
                vh.AddVert(Middle + Vector2.Scale(at, Gap), c, uv);
                if (!join || j == 0) continue;
                int n = vh.currentVertCount - 1, left = n - Rows - 1;
                vh.AddTriangle(left - 1, left, n);
                vh.AddTriangle(left - 1, n, n - 1);
            }
        }
    }

    /// <summary>A door's own button: pointing at it (or reaching it with the keys) opens it a little.</summary>
    public sealed class GateButton : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, ISelectHandler
    {
        public MenuHall Hall;
        public string Door;
        public void OnPointerEnter(PointerEventData e) => Hall.Point(Door, true);
        public void OnPointerExit(PointerEventData e) => Hall.Point(Door, false);
        public void OnSelect(BaseEventData e) => Hall.Favour(Door);
        void OnDisable() { if (Hall != null) Hall.Point(Door, false); }
    }
}
