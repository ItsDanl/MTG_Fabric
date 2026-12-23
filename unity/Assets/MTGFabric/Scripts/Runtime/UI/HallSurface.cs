using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace MTGFabric.UI
{
    /// <summary>
    /// A part of the menu's hall, lit live. Its two pictures hold no light: one says what everything is made of, the other
    /// (its name ends in -form) which way each spot faces and how far it stands out. Fx/Hall.shader works out the light on
    /// them every frame, from what <see cref="HallLamps"/> says. If the graphics card can't run it, the hall is shown evenly lit.
    /// </summary>
    [RequireComponent(typeof(CanvasRenderer))]
    public class HallSurface : MaskableGraphic
    {
        protected HallLamps lamps;
        protected Rect part = new Rect(0, 0, 1, 1); // which part of the hall's view the picture shows
        Texture picture, form;
        Material lit;
        static Texture2D world, clouds, gems;

        public static HallSurface Create(Transform parent, string name, HallLamps lamps, Rect part)
        {
            var s = Ui.Stretch(Ui.Rect(parent, name)).gameObject.AddComponent<HallSurface>();
            s.Begin(lamps, part);
            s.enabled = false;
            return s;
        }

        protected void Begin(HallLamps hall, Rect shown)
        {
            raycastTarget = false;
            lamps = hall;
            part = shown;
        }

        public Texture Picture => picture;
        public Texture Form => form;
        public override Texture mainTexture => picture != null ? picture : s_WhiteTexture;

        /// <summary>Which part of the hall's view the picture shows.</summary>
        public Rect Part { set { if (part == value) return; part = value; SetVerticesDirty(); } }

        /// <summary>More than 0 to 1 lets the picture's edges run on: the shares of it that are drawn.</summary>
        public Rect Drawn { set { drawn = value; SetVerticesDirty(); } }
        Rect drawn = new Rect(0, 0, 1, 1);

        public void Show(Texture stuff, Texture shape)
        {
            if (picture == stuff && form == shape) return;
            picture = stuff;
            form = shape;
            if (form != null && lit == null && Shader() != null) lit = new Material(Shader()) { name = "Hall", hideFlags = HideFlags.HideAndDontSave };
            material = form != null ? lit : null;
            SetMaterialDirty();
            Light();
        }

        static Shader shader;
        static bool looked;
        static Shader Shader()
        {
            if (looked) return shader;
            looked = true;
            shader = Resources.Load<Shader>("Fx/Hall");
            if (shader != null && !shader.isSupported) shader = null;
            if (shader == null) return null;
            world = Flat.RawTexture("Menu/world", TextureWrapMode.Clamp);
            clouds = Flat.RawTexture("Menu/world-clouds", TextureWrapMode.Clamp);
            gems = Flat.RawTexture("Menu/world-gems", TextureWrapMode.Clamp);
            return shader;
        }

        /// <summary>The live light needs a second set of numbers with every corner; a canvas only passes them on when asked.</summary>
        protected override void OnEnable()
        {
            base.OnEnable();
            if (canvas != null) canvas.additionalShaderChannels |= AdditionalCanvasShaderChannels.TexCoord1;
        }

        protected override void OnDestroy()
        {
            if (lit != null) Destroy(lit);
            base.OnDestroy();
        }

        void LateUpdate() => Light();

        static readonly int Form_ = UnityEngine.Shader.PropertyToID("_Form"), World = UnityEngine.Shader.PropertyToID("_World"), Clouds = UnityEngine.Shader.PropertyToID("_Clouds"), Gems = UnityEngine.Shader.PropertyToID("_Gems"), View = UnityEngine.Shader.PropertyToID("_View"),
            EyeAt = UnityEngine.Shader.PropertyToID("_Eye"), Part_ = UnityEngine.Shader.PropertyToID("_Part"), Power = UnityEngine.Shader.PropertyToID("_Power"),
            Lamp = UnityEngine.Shader.PropertyToID("_Lamp"), Door = UnityEngine.Shader.PropertyToID("_Door"), Key = UnityEngine.Shader.PropertyToID("_Key"),
            Window = UnityEngine.Shader.PropertyToID("_Window"), Outside = UnityEngine.Shader.PropertyToID("_Outside"), Rest = UnityEngine.Shader.PropertyToID("_Rest");

        void Light()
        {
            if (lit == null || form == null) return;
            lamps.Refresh();
            lit.SetTexture(Form_, form);
            lit.SetTexture(World, world);
            lit.SetTexture(Clouds, clouds);
            lit.SetTexture(Gems, gems);
            lit.SetVector(View, lamps.View);
            lit.SetVector(EyeAt, lamps.EyeNow);
            lit.SetVector(Part_, new Vector4(part.x, part.y, part.width, part.height));
            lit.SetVector(Power, lamps.Power);
            lit.SetVectorArray(Lamp, lamps.LampNow);
            lit.SetVectorArray(Door, lamps.DoorNow);
            lit.SetVectorArray(Key, lamps.KeyNow);
            lit.SetVectorArray(Window, lamps.WindowNow);
            lit.SetVectorArray(Outside, lamps.Outside);
            lit.SetVector(Rest, lamps.Rest);
        }

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            if (picture == null) return;
            var r = rectTransform.rect;
            var v = UIVertex.simpleVert;
            v.color = color;
            v.uv1 = new Vector4(0, 0, 0, 1);
            for (int i = 0; i < 4; i++)
            {
                float a = i == 1 || i == 2 ? 1 : 0, b = i > 1 ? 1 : 0;
                float x = drawn.x + a * drawn.width, y = drawn.y + b * drawn.height;
                v.position = new Vector3(r.xMin + a * r.width, r.yMin + b * r.height);
                v.uv0 = new Vector4(x, y, part.x + x * part.width, part.y + y * part.height);
                mesh.AddVert(v);
            }
            mesh.AddTriangle(0, 1, 2);
            mesh.AddTriangle(0, 2, 3);
        }
    }

    /// <summary>
    /// The two leaves of a door, turning on their hinges towards you. They are cut out of the closed door's pictures and bent
    /// into perspective; the light is worked out for where each of them stands at that moment, so it slides over the carving.
    /// </summary>
    public sealed class DoorLeaves : HallSurface
    {
        // In widths of the opening: a leaf's front (its bronze stands out a little) and its back, from the line of its hinge.
        const float Front = -.013f, Back = .044f;
        const int Strips = 12, Rows = 8; // small pieces, so that the picture bends to the perspective

        public Rect Opening;       // in the hall's view
        public Vector2 Middle, Gap; // the opening's middle and size on screen
        public float Turn;          // radians
        public float Eye, Aside, Scale = 1, Beside = 1;
        public Vector3 Place;       // the door in the 3D scene: middle, half width, height

        public static DoorLeaves Create(Transform parent, string name, HallLamps lamps)
        {
            var s = Ui.Stretch(Ui.Rect(parent, name)).gameObject.AddComponent<DoorLeaves>();
            s.Begin(lamps, new Rect(0, 0, 1, 1));
            s.enabled = false;
            return s;
        }

        /// <summary>The closed door's pictures, and which part of the view they show.</summary>
        public void Of(HallSurface room, Rect shown)
        {
            part = shown;
            Show(room.Picture, room.Form);
        }

        /// <summary>A point of a leaf as you see it, from the middle of the opening, in widths and heights of the opening.</summary>
        Vector2 Seen(int side, float along, float behind, float up)
        {
            float cos = Mathf.Cos(Turn), sin = Mathf.Sin(Turn), eye = Eye / Scale, aside = Aside * Beside;
            float x = side * (.5f - along * cos - behind * sin), nearer = along * sin - behind * cos;
            float large = eye / Mathf.Max(eye - nearer, eye * .04f); // a leaf you walk past ends beside you, never behind your eyes
            const float level = .12f; // your eyes are a little above the middle of the door
            return new Vector2(aside + (x - aside) * large, level + (up - .5f - level) * large);
        }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            if (Picture == null) return;
            for (int side = -1; side <= 1; side += 2)
            {
                for (int i = 0; i <= Strips; i++) Upright(vh, side, .5f * i / Strips, Front, i > 0);
                // The edge where the two leaves meet: you see it as soon as they stand open.
                Upright(vh, side, .5f, Front, false);
                Upright(vh, side, .5f, Back, true);
            }
        }

        /// <summary>One upright line of a leaf, joined to the line before it.</summary>
        void Upright(VertexHelper vh, int side, float along, float behind, bool join)
        {
            // The closed door's picture doesn't show the edge, so there it wears the bronze beside it.
            float flat = behind > 0 ? along - .035f : along, wide = Place.y * 2;
            var v = UIVertex.simpleVert;
            for (int j = 0; j <= Rows; j++)
            {
                float up = (float)j / Rows;
                var hall = Opening.center + new Vector2(side * (.5f - flat) * Opening.width, (up - .5f) * Opening.height);
                v.position = Middle + Vector2.Scale(Seen(side, along, behind, up), Gap);
                v.color = color;
                v.uv0 = new Vector4((hall.x - part.x) / part.width, (hall.y - part.y) / part.height, Place.x + side * (.5f - along * Mathf.Cos(Turn)) * wide, up * Place.z);
                v.uv1 = new Vector4(-side * Turn, -along * Mathf.Sin(Turn) * wide, 1, behind > 0 ? .55f : 1);
                vh.AddVert(v);
                if (!join || j == 0) continue;
                int n = vh.currentVertCount - 1, left = n - Rows - 1;
                vh.AddTriangle(left - 1, left, n);
                vh.AddTriangle(left - 1, n, n - 1);
            }
        }
    }
}
