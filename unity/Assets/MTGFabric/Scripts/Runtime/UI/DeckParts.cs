using System;
using System.Collections.Generic;
using MTGFabric.Cards;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace MTGFabric.UI
{
    /// <summary>Small pieces shared by the deck screens: the deck editor, the deck library and the art picker.</summary>
    static class DeckParts
    {
        public static readonly Color Well = Theme.Hex("#0B100E"), Ink = Theme.Hex("#2E271C");
        const float CardShape = 1.395f; // height over width

        public static float CardHeight(float width) => width * CardShape;

        /// <summary>A frame of one solid colour just outside a box: what you picked.</summary>
        public static RectTransform Frame(RectTransform box, float width, Color color, string name = "Selected frame")
        {
            var frame = Ui.Stretch(Ui.Rect(box, name), -width, -width, -width, -width);
            for (int i = 0; i < 4; i++)
            {
                var side = Ui.Panel(frame, "Side", color, false).rectTransform;
                bool upright = i < 2;
                float edge = i % 2;
                side.anchorMin = upright ? new Vector2(edge, 0) : new Vector2(0, edge);
                side.anchorMax = upright ? new Vector2(edge, 1) : new Vector2(1, edge);
                side.pivot = upright ? new Vector2(edge, 0.5f) : new Vector2(0.5f, edge);
                side.sizeDelta = upright ? new Vector2(width, 0) : new Vector2(0, width);
                side.anchoredPosition = Vector2.zero;
            }
            return frame;
        }

        /// <summary>A list whose rows are placed by hand (thousands of layout passes saved): give it its height yourself.</summary>
        public static RectTransform PlainScroll(Transform parent, string name, out ScrollRect scroll)
        {
            var content = Ui.ScrollList(parent, name, out scroll);
            UnityEngine.Object.DestroyImmediate(content.GetComponent<ContentSizeFitter>());
            UnityEngine.Object.DestroyImmediate(content.GetComponent<VerticalLayoutGroup>());
            return content;
        }

        /// <summary>A card-shaped place with a printed card's corners. The picture inside fades in when it is here.</summary>
        public static RawImage CardFace(Transform parent, string name, float width)
        {
            var place = Ui.Rect(parent, name).gameObject.AddComponent<RoundPicture>();
            place.color = Flat.Field;
            return Picture(place.transform);
        }

        /// <summary>An empty card picture filling its parent, with a printed card's corners.</summary>
        public static RawImage Picture(Transform parent)
        {
            var rt = Ui.Stretch(Ui.Rect(parent, "Picture"));
            var view = rt.gameObject.AddComponent<RoundPicture>();
            FadeIn.Add(view);
            return view;
        }

        static readonly Dictionary<char, Color> PipColour = new Dictionary<char, Color>
        {
            ['W'] = Theme.Hex("#F8F0C8"), ['U'] = Theme.Hex("#A9D9F2"), ['B'] = Theme.Hex("#C9C1BD"),
            ['R'] = Theme.Hex("#F3A583"), ['G'] = Theme.Hex("#9CD3AD"),
        };

        /// <summary>One mana symbol as printed on cards: a dark mark on a coloured disc.</summary>
        public static RectTransform Pip(Transform parent, string symbol, float size)
        {
            var place = Ui.Rect(parent, "Mana " + symbol);
            place.sizeDelta = new Vector2(size, size);
            var halves = symbol.Split('/');
            if (halves.Length > 1 && halves[1] != "P")
            {
                // Hybrid: both symbols, smaller, one over the other's edge.
                for (int i = 0; i < 2; i++)
                {
                    var half = Pip(place, halves[i], size * 0.7f);
                    half.anchorMin = half.anchorMax = half.pivot = new Vector2(i, 1 - i);
                    half.anchoredPosition = Vector2.zero;
                }
                return place;
            }
            var disc = Ui.Panel(place, "Disc", PipColour.TryGetValue(symbol[0], out var c) ? c : Theme.Hex("#CBC5C1"), false);
            disc.sprite = Theme.Circle;
            Ui.Stretch(disc.rectTransform);
            string glyph = halves.Length > 1 ? Icons.Phyrexian : Icons.ManaGlyph(symbol);
            var mark = Ui.Text(place, glyph ?? symbol, size * (glyph != null ? 0.66f : 0.7f), Theme.Hex("#14110D"), TextAlignmentOptions.Center, "Mark");
            if (glyph != null && Icons.ManaFont != null) mark.font = Icons.ManaFont;
            mark.textWrappingMode = TextWrappingModes.NoWrap;
            mark.overflowMode = TextOverflowModes.Overflow;
            mark.raycastTarget = false;
            Ui.Stretch(mark.rectTransform);
            return place;
        }

        /// <summary>A mana cost as symbols, ending at the right edge (x from the right, y from the top). Returns its width.</summary>
        public static float Cost(Transform parent, string cost, float size, float right, float top)
        {
            if (string.IsNullOrEmpty(cost) || cost[0] != '{') return 0;
            var symbols = Icons.JoinDigits(cost.Split(new[] { " // " }, StringSplitOptions.None)[0]).Trim('{', '}').Split(new[] { "}{" }, StringSplitOptions.None);
            float step = size + 2;
            for (int i = 0; i < symbols.Length; i++)
            {
                var pip = Pip(parent, symbols[i], size);
                pip.anchorMin = pip.anchorMax = pip.pivot = Vector2.one;
                pip.anchoredPosition = new Vector2(-right - (symbols.Length - 1 - i) * step, -top);
            }
            return symbols.Length * step;
        }

        /// <summary>A red disc with an exclamation mark.</summary>
        public static Image ProblemMark(Transform parent, float size)
        {
            var disc = Ui.Panel(parent, "Problem", Theme.Hex("#B3372F"));
            disc.sprite = Theme.Circle;
            var mark = Words(disc.transform, "!", size * 0.8f, Color.white, TextAlignmentOptions.Center, true, "Mark");
            mark.overflowMode = TextOverflowModes.Overflow;
            Ui.Stretch(mark.rectTransform);
            return disc;
        }

        static readonly Dictionary<string, Texture2D> stones = new Dictionary<string, Texture2D>();
        /// <summary>A picture of the carved table (see tools/art/deck-table.py).</summary>
        public static Texture2D Stone(string name)
        {
            if (!stones.TryGetValue(name, out var tex) || tex == null)
                stones[name] = tex = Flat.RawTexture("Deck/" + name, TextureWrapMode.Clamp);
            return tex;
        }

        /// <summary>The hall's own marble, one slab at its own scale: the ground everything you choose from lies on.</summary>
        public static RectTransform Wall(Transform parent, string name)
        {
            var stone = Ui.Rect(parent, name).gameObject.AddComponent<RawImage>();
            stone.texture = Stone("stone");
            stone.raycastTarget = false;
            stone.gameObject.AddComponent<StoneScale>();
            MenuScreen.Marble(stone.transform, 14); // the same moulding as round the panels in the hall
            return stone.rectTransform;
        }

        /// <summary>The shadow a dark slab throws on the light stone beside or below it. Starts at the slab's edge.</summary>
        public static RectTransform Shade(Transform wall, bool fromAbove)
        {
            var shade = Ui.Panel(wall, "Shade", new Color(.05f, .04f, .03f, .55f), false);
            shade.sprite = fromAbove ? Theme.FadeDown : Theme.FadeRight;
            var rt = shade.rectTransform;
            rt.anchorMin = new Vector2(0, fromAbove ? 1 : 0);
            rt.anchorMax = new Vector2(fromAbove ? 1 : 0, 1);
            rt.pivot = new Vector2(0, 1);
            rt.anchoredPosition = Vector2.zero;
            rt.sizeDelta = fromAbove ? new Vector2(0, 26) : new Vector2(26, 0);
            return rt;
        }

        /// <summary>How far a niche's carved rim reaches past what lies in it.</summary>
        public const float PitRim = 14;
        static Sprite pit;
        /// <summary>A place carved into the light stone.</summary>
        public static Image Pit(Transform parent, string name)
        {
            var tex = Stone("lane");
            if (pit == null && tex != null)
                pit = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), Vector2.one / 2, 200, 0, SpriteMeshType.FullRect, Vector4.one * 96);
            var img = Ui.Panel(parent, name, Color.white, false);
            img.sprite = pit;
            img.type = Image.Type.Sliced;
            img.pixelsPerUnitMultiplier = 1;
            return img;
        }

        /// <summary>Marks what you chose on the light stone, where ivory alone would be lost: ivory in a rim of dark jade.</summary>
        public static RectTransform ChosenOnStone(Transform box)
        {
            var mark = Ui.Stretch(Ui.Rect(box, "Chosen"));
            Frame(mark, 9, Theme.Hex("#1F6B4B"), "Rim");
            Frame(mark, 4, Flat.Ivory);
            return mark;
        }

        /// <summary>Text cut into light stone: dark, with the light catching its lower edge.</summary>
        public static TextMeshProUGUI Engraved(Transform parent, float size, TextAlignmentOptions align, string name)
        {
            var lit = Flat.Title(parent, "", size, align, name + " light");
            lit.color = new Color(1, 1, 1, 0.55f);
            var cut = Flat.Title(lit.transform, "", size, align, name);
            cut.color = Ink;
            Ui.Stretch(cut.rectTransform, -1, 1.5f, 1, -1.5f);
            lit.raycastTarget = cut.raycastTarget = false;
            return lit;
        }

        public static void SetEngraved(TextMeshProUGUI engraved, string text)
        {
            engraved.text = text;
            engraved.transform.GetChild(0).GetComponent<TextMeshProUGUI>().text = text;
        }

        /// <summary>A card's art filling a place, in the printing this deck shows.</summary>
        public static RawImage CoverArtOf(Transform parent, string cardName, string printing, float focus)
        {
            var art = CoverArt.Create(parent, "Art", focus);
            FadeIn.Add(art);
            string shown = PreferredPrintings.Resolve(cardName, printing);
            art.GetComponent<CoverArt>().Face = CardFaces.Of(cardName, shown);
            Standin.Load(art, Standin.Kind.Art, cardName, shown);
            return art;
        }

        public static TextMeshProUGUI Words(Transform parent, string text, float size, Color color,
            TextAlignmentOptions align = TextAlignmentOptions.TopLeft, bool bold = false, string name = "Text")
        {
            var t = Flat.Line(parent, text, size, color, align, name);
            t.raycastTarget = false;
            t.overflowMode = TextOverflowModes.Ellipsis;
            if (bold) t.fontStyle = FontStyles.Bold;
            return t;
        }
    }

    /// <summary>Keeps the stone's grain the same size on every piece of it.</summary>
    [RequireComponent(typeof(RawImage))]
    sealed class StoneScale : MonoBehaviour
    {
        void OnEnable() => Fit();
        void OnRectTransformDimensionsChange() => Fit();
        void Fit()
        {
            var size = ((RectTransform)transform).rect.size;
            // One slab for the widest page, so nothing repeats; a place that is larger still shows it a little bigger.
            float fit = Mathf.Max(1, size.x / 2580, size.y / 1080), w = size.x / (2580 * fit), h = size.y / (1080 * fit);
            GetComponent<RawImage>().uvRect = new Rect(0, 1 - h, w, h);
        }
    }

    /// <summary>A picture that appears softly when it arrives instead of popping in.</summary>
    [RequireComponent(typeof(RawImage))]
    sealed class FadeIn : MonoBehaviour
    {
        const float Seconds = 0.15f;
        RawImage view;
        Texture shown;
        float since;

        int born;

        public static RawImage Add(RectTransform rt)
        {
            Ui.Stretch(rt);
            return Add(rt.gameObject.AddComponent<RawImage>());
        }

        public static RawImage Add(RawImage raw)
        {
            raw.raycastTarget = false;
            raw.enabled = false; // until its picture is here
            raw.gameObject.AddComponent<FadeIn>();
            return raw;
        }

        void Awake()
        {
            view = GetComponent<RawImage>();
            born = Time.frameCount;
        }

        void LateUpdate()
        {
            if (!view.enabled) { shown = null; return; }
            if (view.texture != shown)
            {
                // Only a place that stood empty fades; a picture that was ready, or replaces another, is simply there.
                since = shown == null && !Anim.Reduced && Time.frameCount > born + 1 ? 0 : Seconds;
                shown = view.texture;
            }
            else if (since >= Seconds) return;
            var c = view.color;
            c.a = Anim.OutQuad(since / Seconds);
            view.color = c;
            since += Anim.Dt;
            if (since >= Seconds) { c.a = 1; view.color = c; }
        }
    }
}

    /// <summary>A picture (or, without one, a plain plate) with a printed card's rounded corners, smooth at any size.</summary>
    sealed class RoundPicture : RawImage
    {
        const float Corner = 0.0475f; // of the width, as on printed cards
        const int Steps = 6;

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            var r = GetPixelAdjustedRect();
            if (r.width <= 0 || r.height <= 0) return;
            float radius = r.width * Corner, soft = 1f / Mathf.Max(0.1f, canvas != null ? canvas.scaleFactor : 1);
            Color32 solid = color, clear = new Color(color.r, color.g, color.b, 0);
            void Point(Vector2 p, Color32 c) => vh.AddVert(p, c, new Vector2(
                uvRect.x + uvRect.width * (p.x - r.xMin) / r.width, uvRect.y + uvRect.height * (p.y - r.yMin) / r.height));
            Point(r.center, solid);
            for (int i = 0; i < 4; i++)
            {
                var centre = new Vector2(i == 0 || i == 3 ? r.xMax - radius : r.xMin + radius, i < 2 ? r.yMax - radius : r.yMin + radius);
                for (int k = 0; k <= Steps; k++)
                {
                    float angle = (i + (float)k / Steps) * Mathf.PI / 2;
                    var way = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
                    Point(centre + way * (radius - soft), solid);
                    Point(centre + way * radius, clear);
                }
            }
            const int around = 4 * (Steps + 1);
            for (int i = 0; i < around; i++)
            {
                int a = 1 + i * 2, b = 1 + (i + 1) % around * 2;
                vh.AddTriangle(0, b, a);
                vh.AddTriangle(a, b, a + 1);
                vh.AddTriangle(b, b + 1, a + 1);
            }
        }
    }

    /// <summary>A picture whose right end fades away, so that whatever lies under it shows through.</summary>
    sealed class FadeOutRight : BaseMeshEffect
    {
        const float From = 0.6f;

        public override void ModifyMesh(VertexHelper mesh)
        {
            if (!IsActive() || mesh.currentVertCount != 4) return;
            UIVertex bottomLeft = default, topLeft = default, topRight = default, bottomRight = default;
            mesh.PopulateUIVertex(ref bottomLeft, 0);
            mesh.PopulateUIVertex(ref topLeft, 1);
            mesh.PopulateUIVertex(ref topRight, 2);
            mesh.PopulateUIVertex(ref bottomRight, 3);
            mesh.Clear();
            const int steps = 12;
            for (int i = 0; i <= steps + 1; i++)
            {
                float at = i == 0 ? 0 : From + (1 - From) * (i - 1) / steps;
                float gone = Mathf.SmoothStep(0, 1, (at - From) / (1 - From));
                foreach (var (left, right) in new[] { (bottomLeft, bottomRight), (topLeft, topRight) })
                {
                    var v = left;
                    v.position = Vector3.Lerp(left.position, right.position, at);
                    v.uv0 = Vector4.Lerp(left.uv0, right.uv0, at);
                    v.color.a = (byte)(v.color.a * (1 - gone));
                    mesh.AddVert(v);
                }
                if (i == 0) continue;
                int k = i * 2;
                mesh.AddTriangle(k - 2, k - 1, k + 1);
                mesh.AddTriangle(k - 2, k + 1, k);
            }
        }
    }
