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
    /// stands beside it. The door you point at opens. Everything is one building, taken from the 3D scene
    /// tools/art/menu/temple.py into Resources/Menu/(entrance|modes)-(idle|door-way) and gate-(door). The pictures hold no
    /// light, only materials and (-form) shape; <see cref="HallSurface"/> lights them live.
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
            View = new Vector4(0, Wide, 7.3f, 2.72f),
            LampsAt = new[] { new Vector3(-5.25f, -.63f, 2.57f), new Vector3(5.25f, -.63f, 2.57f), new Vector3(-8.6f, -.63f, 2.57f), new Vector3(8.65f, -.63f, 2.57f) },
            DoorsAt = new[] { new Vector3(-2.95f, 1.14f, 2.85f), new Vector3(2.95f, 1.14f, 2.85f) },
            DoorTop = 4.61f,
            WindowNow = { [0] = new Vector4(0, 1.05f, .98f, 3.75f), [1] = new Vector4(6.95f, 1.05f, .98f, 3.75f) },
            Outside = { [0] = new Vector4(1253, 196.5f, 1, 1), [1] = new Vector4(745, 314, 1, .9f), [2] = new Vector4(905, 600, 1, 1.3f), [3] = new Vector4(790, 500, 1, 1.3f) },
        };
        static readonly HallLamps ModeLamps = new HallLamps
        {
            Lamps = new[] { new Vector2(.1892f, .4803f), new Vector2(.4024f, .4803f), new Vector2(.5976f, .4803f), new Vector2(.8108f, .4803f) },
            Windows = new[] { Rect.MinMaxRect(.8356f, .2731f, .9458f, .7673f) },
            View = new Vector4(0, Wide, 7.3f, 2.72f),
            LampsAt = new[] { new Vector3(-5.25f, -.63f, 2.57f), new Vector3(-1.65f, -.63f, 2.57f), new Vector3(1.65f, -.63f, 2.57f), new Vector3(5.25f, -.63f, 2.57f), new Vector3(-8.6f, -.63f, 2.57f), new Vector3(8.65f, -.63f, 2.57f) },
            DoorsAt = new[] { new Vector3(-3.3f, 1, 2.75f), new Vector3(0, 1, 2.75f), new Vector3(3.3f, 1, 2.75f) },
            DoorTop = 4.25f,
            WindowNow = { [0] = new Vector4(6.95f, 1.05f, .98f, 3.75f) },
            Outside = { [0] = new Vector4(745, 314, 1, .9f), [2] = new Vector4(905, 600, 1, 1.3f), [3] = new Vector4(1545, 560, 1, 1.1f), [4] = new Vector4(790, 500, -1, 1.3f) },
        };
        static readonly HallLamps NearLamps = new HallLamps
        {
            Lamps = new[] { new Vector2(.1151f, .5103f), new Vector2(.3577f, .5103f) },
            Windows = new[] { Rect.MinMaxRect(.7825f, .2822f, .9425f, .8554f) },
            Scale = 1.24f,
            View = new Vector4(.26357f * 14.0944f, 14.0944f, 5.9f, 2.30f),
            LampsAt = new[] { new Vector3(-1.68f, -.42f, 2.37f), new Vector3(1.68f, -.42f, 2.37f) },
            DoorsAt = new[] { new Vector3(0, 1, 2.75f) },
            DoorTop = 4.25f,
            WindowNow = { [0] = new Vector4(9, 1, 1.15f, 3.3f) },
            Outside = { [0] = new Vector4(745, 269, 1, .9f) },
        };
        static readonly Dictionary<string, Vector4> NearOutside = new Dictionary<string, Vector4>
        {
            ["commander"] = new Vector4(905, 600, 1, 1.3f), ["overlord"] = new Vector4(1545, 560, 1, 1.1f), ["campaign"] = new Vector4(790, 500, -1, 1.3f),
        };

        const float More = 400f / 3440; // how much further to the left the two rooms' pictures reach than the view (temple.py)
        static readonly Rect Whole = new Rect(-More, 0, 1 + More, 1);
        const float Shape = 3440f / 1440;
        const float WalkTime = .5f, BackTime = .5f, StepTime = .55f, DipTime = .14f;
        const float Ajar = 58;             // how far a door stands open in its picture, in degrees
        const float Away = 15, Wide = 17.44f; // where temple.py put the camera, and how much wall it sees from there

        /// <summary>One room seen from its middle: a picture, and over it one of each door standing open.</summary>
        sealed class Room
        {
            public string Name;
            public Dictionary<string, Place> Doors;
            public RectTransform Root;
            public CanvasGroup Group;
            public HallLamps Lamps;
            public HallSurface Idle;
            public HallAir Air;
            public readonly Dictionary<string, Swing> Swings = new Dictionary<string, Swing>();
            public readonly Dictionary<string, RectTransform> Spots = new Dictionary<string, RectTransform>();
        }

        /// <summary>A door on its way between closed and open: what lies behind it, and its two leaves turning.</summary>
        sealed class Swing
        {
            public float Open, Speed; // 0 closed, 1 open; a little more than 1 while it settles
            public float Pointed;
            public HallSurface Behind;
            public DoorLeaves Leaves;
            public float Turn => Ajar * Open;

            /// <summary>
            /// A door is heavy: it takes a moment to get going, runs on a little past where it was sent, and comes to rest.
            /// Falling shut it meets its frame, and springs back by a hair.
            /// </summary>
            public void Swing_(bool want, float dt)
            {
                const float Pull = 88, Drag = 13.5f;
                for (float left = Mathf.Min(dt, .1f); left > 0; left -= .008f)
                {
                    float step = Mathf.Min(left, .008f);
                    Speed += ((want ? 1 : 0) - Open) * Pull * step - Speed * Drag * step;
                    Open += Speed * step;
                    if (Open >= 0) continue;
                    Open = 0;
                    Speed = want || Speed > -.35f ? 0 : -.22f * Speed;
                }
                if (!want && Open < .0015f && Mathf.Abs(Speed) < .03f) Open = Speed = 0;
                if (want && Mathf.Abs(Open - 1) < .0008f && Mathf.Abs(Speed) < .01f) { Open = 1; Speed = 0; }
            }
        }

        Room entrance, modes;
        RectTransform beyond, near;
        RectMask2D nearEdge;
        HallSurface nearPicture;
        HallAir nearAir;
        Image veil, light;
        DoorLeaves leaves;
        readonly Dictionary<string, Texture2D> closeForm = new Dictionary<string, Texture2D>();
        readonly Dictionary<string, Texture2D> close = new Dictionary<string, Texture2D>();
        bool keys, loaded; // keys: the keyboard was used last, not the mouse
        string pointed, bright = Single, through = Single; // through: the door between the two rooms
        string standing; // at which close-up; null = in the middle of a room
        bool inside;     // past the first doors
        float walk, step, veiled, veilWanted, middle, beside, nearShown;
        Vector2 size, picture, home; // home: where a room's picture has its middle
        float walkStarted, dip;
        HallSurface outside;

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
            Ui.Anchor(modes.Idle.rectTransform, -More, -.5f, 1, 1.5f);
            modes.Idle.Drawn = new Rect(0, -.5f, 1, 2);
            var above = Ui.Panel(modes.Root, "Above", Theme.Hex("#0D0B08"), false); // the ceiling lies in the dark
            Ui.Anchor(above.rectTransform, 0, .995f, 1, 1.5f);
            outside = HallSurface.Create(beyond, "Outside", RoomLamps, new Rect(0, 0, 1, 1)); // what was behind the door while you stood in front of it
            outside.color = Color.clear;
            light = Ui.Panel(beyond, "Light", Color.clear, false);
            Ui.Stretch(light.rectTransform);
            leaves = DoorLeaves.Create(root, "Leaves", RoomLamps);
            near = Ui.Rect(root, "Close up");
            nearEdge = near.gameObject.AddComponent<RectMask2D>();
            nearPicture = HallSurface.Create(near, "Door", NearLamps, new Rect(0, 0, 1, 1));
            nearAir = HallAir.Create(near, NearLamps, new[] { CloseUpDoor.Opening });
            near.gameObject.SetActive(false);
            veil = Ui.Panel(root, "Veil", Color.clear, false);
            Ui.Stretch(veil.rectTransform);
        }

        static Room MakeRoom(Transform parent, string name, Dictionary<string, Place> doors, HallLamps lamps)
        {
            var room = new Room { Name = name, Doors = doors, Lamps = lamps, Root = Ui.Rect(parent, name) };
            room.Root.anchorMin = room.Root.anchorMax = new Vector2(.5f, .5f);
            room.Group = room.Root.gameObject.AddComponent<CanvasGroup>();
            room.Idle = HallSurface.Create(room.Root, "Idle", lamps, Whole);
            Ui.Anchor(room.Idle.rectTransform, -More, 0, 1, 1);
            foreach (string door in doors.Keys)
            {
                var o = doors[door].Opening;
                var swing = room.Swings[door] = new Swing { Behind = HallSurface.Create(room.Root, "Behind " + door, lamps, o) };
                Ui.Anchor(swing.Behind.rectTransform, o.xMin, o.yMin, o.xMax, o.yMax);
                swing.Leaves = DoorLeaves.Create(room.Root, "Leaves of " + door, lamps);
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
        Texture2D CloseForm(string where)
        {
            if (!closeForm.TryGetValue(where, out var tex) || tex == null) closeForm[where] = tex = Flat.RawTexture("Menu/gate-" + where + "-form", TextureWrapMode.Clamp);
            return tex;
        }

        void ShowClose()
        {
            if (standing == null || nearPicture.enabled && nearPicture.Picture == Close(standing)) return;
            if (NearOutside.TryGetValue(standing, out var world)) NearLamps.Outside[2] = world;
            NearLamps.DoorsAt[0].y = standing == "empty" ? 0 : 1;
            nearPicture.Show(Close(standing), CloseForm(standing));
            nearPicture.enabled = true;
            nearAir.Open(0, standing == "empty" ? 0 : 1);
            NearLamps.Open[0] = standing == "empty" ? 0 : 1;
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
                    if (half == 0) Close(where); else CloseForm(where);
                }
        }

        /// <summary>The close-ups are big: let go of them while a game is played.</summary>
        void OnDisable()
        {
            foreach (var tex in close.Values.Concat(closeForm.Values)) if (tex != null) Destroy(tex);
            close.Clear();
            closeForm.Clear();
            nearPicture.Show(null, null);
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
            LookAround(dt);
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
                bool moved = walk != wantWalk || step != wantStep || standing != null && nearPicture.Picture != Close(standing);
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
            Glimmer(modes, dt, standing != null && modes.Doors.ContainsKey(standing) ? standing : null);
            entrance.Group.blocksRaycasts = standing == null && walk <= 0;
            modes.Group.blocksRaycasts = standing == null && walk >= 1;
            Reach();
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

        const float LookX = .30f, LookZ = .12f; // how far your eye moves with the mouse, in metres
        Vector2 look;
        /// <summary>
        /// The hall follows the mouse very slightly: your eye moves, so what is near shifts against what is far. The wall itself
        /// stays where it is, and with it the doors you want to click. It is never quite still: you breathe.
        /// </summary>
        void LookAround(float dt)
        {
            var want = Vector2.zero;
            if (!Anim.Reduced)
            {
                var mouse = new Vector2(Mathf.Clamp01(Input.mousePosition.x / Mathf.Max(1, Screen.width)), Mathf.Clamp01(Input.mousePosition.y / Mathf.Max(1, Screen.height)));
                float time = Anim.Now % 3600;
                want = new Vector2((mouse.x * 2 - 1) * LookX + .045f * HallLamps.Wander(time * .11f, 91), (mouse.y * 2 - 1) * LookZ + .025f * HallLamps.Wander(time * .13f, 95));
            }
            look = Vector2.Lerp(look, want, 1 - Mathf.Exp(-3.2f * dt));
            HallLamps.Look = look;
        }

        /// <summary>The door you point at swings open; so does the one you are walking through.</summary>
        void Glimmer(Room room, float dt, string open)
        {
            int which = 0;
            bool walking = room == entrance && walk > 0 && walk < 1;
            foreach (string door in room.Doors.Keys)
            {
                var swing = room.Swings[door];
                bool pointedAt = open != null ? door == open : door == pointed || pointed == null && keys && door == bright;
                bool want = room.Idle.enabled && pointedAt;
                if (Anim.Reduced) { swing.Open = Mathf.MoveTowards(swing.Open, want ? 1 : 0, dt / .2f); swing.Speed = 0; }
                else swing.Swing_(want, dt);
                WovenBanner.Draught = Mathf.Max(WovenBanner.Draught, Mathf.Abs(swing.Speed) * .16f);
                swing.Pointed = Mathf.MoveTowards(swing.Pointed, want ? 1 : 0, dt * 5);
                bool stepping = room == modes && door == stood && step > 0 && step < 1;
                room.Lamps.Open[which] = Mathf.Clamp01(swing.Open);
                room.Lamps.Pointed[which] = swing.Pointed;
                room.Air.Open(which++, Mathf.Clamp01(swing.Open));

                bool shown = swing.Open > 0 && swing.Behind.Picture != null && !(walking && door == open);
                swing.Leaves.enabled = shown;
                swing.Behind.enabled = shown;
                if (!shown) continue;
                // With reduced motion nothing turns: the open door comes up where the closed one was.
                swing.Behind.color = swing.Leaves.color = new Color(1, 1, 1, Anim.Reduced ? swing.Open : 1);
                var o = room.Doors[door].Opening;
                float turned = stepping ? opposite : 0, shift = turned * Aside(o) * NameShift * o.width * picture.x;
                swing.Behind.rectTransform.anchoredPosition = new Vector2(-shift, 0);
                Turn(room, door, swing.Leaves, new Vector2((o.center.x - .5f) * picture.x - shift, (o.center.y - .5f) * picture.y),
                    new Vector2(o.width * picture.x, o.height * picture.y), 1, 1 - turned, Anim.Reduced ? Ajar : swing.Turn);
            }
        }

        /// <summary>How far beside a door the camera of its room stands, in widths of the door.</summary>
        static float Aside(Rect opening) => (.5f - opening.center.x) / opening.width;

        /// <summary>Puts a door's two leaves where they are now. <paramref name="scale"/> is how much nearer you stand than the
        /// room's camera, <paramref name="beside"/> how much of its way to the side of the door is left.</summary>
        static void Turn(Room room, string door, DoorLeaves leaves, Vector2 at, Vector2 gap, float scale, float beside, float turn)
        {
            var o = room.Doors[door].Opening;
            leaves.Of(room.Idle, Whole);
            leaves.Opening = o; leaves.Middle = at; leaves.Gap = gap;
            leaves.Turn = turn * Mathf.Deg2Rad;
            leaves.Eye = Away / (o.width * Wide); leaves.Aside = Aside(o);
            leaves.Scale = scale; leaves.Beside = beside;
            leaves.Place = room.Lamps.DoorsAt[room.Doors.Keys.ToList().IndexOf(door)];
            leaves.SetVerticesDirty();
        }

        /// <summary>From the middle of the entrance (0) through the door into the middle of the next room (1).</summary>
        void Walk(float t)
        {
            bool walking = t > 0 && t < 1;
            leaves.enabled = walking;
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
            outside.Part = opening;
            outside.Show(swing.Behind.Picture, swing.Behind.Form);
            outside.enabled = outside.Picture != null;
            outside.color = new Color(1, 1, 1, 1 - Smooth(Mathf.Clamp01(t * 5)));
            float turn = Mathf.Lerp(swing.Turn, 88, Smooth(Mathf.Clamp01(t * 1.7f)));
            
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
            float show = standing != null ? Mathf.Min(Mathf.Clamp01((t - .5f) * 5), stood == null ? 1 : Mathf.Clamp01((modes.Swings[stood].Open - .8f) * 6)) : // when the leaves stand as it shows them
                 Mathf.Clamp01(1 - (1 - step) * 4);
            nearShown = Anim.Reduced ? show : Mathf.MoveTowards(nearShown, show, Anim.Dt * 9);
            nearPicture.color = nearAir.color = new Color(1, 1, 1, nearShown);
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
            float high = Mathf.Max(size.y, (size.x > size.y * 2.6f ? 0 : size.x - 330) / Shape) + 6; // past the edges, or they'd show as a thin dark line
            picture = new Vector2(high * Shape, high);
            middle = 168; // half the width of the banner and its margins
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
            // One picture a frame, both rooms first, and nothing more while you walk: every reading is felt as a short stop.
            foreach (var room in new[] { entrance, modes })
            {
                if (room.Idle.Picture != null) continue;
                var stuff = Flat.RawTexture("Menu/" + room.Name + "-idle", TextureWrapMode.Clamp);
                yield return null;
                room.Idle.Show(stuff, Flat.RawTexture("Menu/" + room.Name + "-idle-form", TextureWrapMode.Clamp));
                room.Idle.enabled = stuff != null;
                yield return null;
            }
            foreach (var room in new[] { entrance, modes })
                foreach (string door in room.Doors.Keys)
                {
                    var behind = room.Swings[door].Behind;
                    while (Moving) yield return null;
                    if (behind.Picture == null) behind.Show(Flat.RawTexture("Menu/" + room.Name + "-" + door + "-way", TextureWrapMode.Clamp), Flat.RawTexture("Menu/" + room.Name + "-" + door + "-way-form", TextureWrapMode.Clamp));
                    yield return null;
                }
            loaded = true;
            yield return ReadAhead();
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
