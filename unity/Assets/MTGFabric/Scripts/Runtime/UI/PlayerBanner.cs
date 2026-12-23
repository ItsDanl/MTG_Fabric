using System.Collections.Generic;
using System.Linq;
using MTGFabric.Cards;
using MTGFabric.Protocol;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace MTGFabric.UI
{
    /// <summary>The upper part of a player's banner: art that scoops round their picture, a metal edge under it in their
    /// border's material, name, title and separator. Drawn the same in the lobby and in the Personalize preview.</summary>
    public static class PlayerBanner
    {
        /// <summary>Where the banner's own content (deck, buttons) can start, from its top.</summary>
        public const float HeadHeight = 544;
        const float Bottom = 400; // the lowest point of the art

        /// <param name="profile">What they picked; anything missing comes from <paramref name="commander"/>.</param>
        /// <param name="line">Small words under the name, when they have no title.</param>
        /// <param name="lit">False while they are not ready: the art steps back.</param>
        public static void Head(RectTransform banner, PlayerProfile profile, string name, string line, string commander, float width, bool lit = true)
        {
            string border = profile?.border;
            float size = Mathf.Min(196, width * 0.46f), scale = size / 196;
            float middle = Bottom - Scoop.Radius * scale; // of the picture

            var art = CoverArt.Create(banner, "Art");
            Flat.Across(art, 0, Bottom + 4);
            art.color = lit ? Color.white : new Color(0.6f, 0.6f, 0.6f);
            Art(art, Place(profile, commander), Standin.Kind.Place);
            Scoop.Add(banner, "Panel", null, middle, scale);
            Scoop.Add(banner, "Metal edge", ProfileLook.EdgeStrip(border), middle, scale);
            Portrait(banner, Or(profile?.picture?.card, commander), border, size, new Vector2(0, -middle));

            var who = Flat.Title(banner, name, 44, TextAlignmentOptions.Center, "Player name");
            who.enableAutoSizing = true;
            who.fontSizeMin = 24;
            who.fontSizeMax = 44;
            string words = Or(ProfileLook.Title(profile?.title), line);
            Flat.Across(who, words.Length > 0 ? 408 : 442, 56, 16, 16); // alone it stands in the middle of the stone
            if (words.Length > 0) Flat.Across(Flat.Line(banner, words, 23, Flat.Dim, TextAlignmentOptions.Center, "Title"), 464, 34, 16, 16);
            if (words.Length > 0) Flat.Rule(banner, 520, Mathf.Min(300, width - 60), Or(border, "ivory"));
        }

        /// <summary>The place on a player's banner: the one they picked, else their commander's home.</summary>
        public static string Place(PlayerProfile profile, string commander) => Or(profile?.banner?.card, Home(commander));

        static string Or(string picked, string otherwise) => string.IsNullOrEmpty(picked) ? otherwise : picked;

        /// <summary>A place in the commander's first colour, behind players who never picked a banner (and computers).</summary>
        static string Home(string commander)
        {
            string colours = CardIndexFile.Current?.Cards.FirstOrDefault(c => c.Name == commander)?.Identity;
            switch (string.IsNullOrEmpty(colours) ? ' ' : colours[0])
            {
                case 'W': return "Karakas";
                case 'U': return "Otawara, Soaring City";
                case 'B': return "Cabal Coffers";
                case 'R': return "Valakut, the Molten Pinnacle";
                case 'G': return "Boseiju, Who Endures";
                default: return "Command Tower";
            }
        }

        /// <summary>A round picture inside its border; <paramref name="at"/> counts from the parent's top middle.</summary>
        /// <param name="someone">False for a place nobody sits at yet.</param>
        public static void Portrait(Transform parent, string card, string border, float size, Vector2 at, bool someone = true)
        {
            var disc = Disc(parent, "Picture", someone ? Flat.Raised : Theme.Hex("#0D1210"), size, at, true);
            if (string.IsNullOrEmpty(card)) Standin.Figure(disc, someone);
            else Art(CoverArt.Create(disc, "Face"), card, Standin.Kind.Player);
            var ring = Ui.Rect(parent, "Border").gameObject.AddComponent<RawImage>();
            ring.raycastTarget = false;
            ring.texture = ProfileLook.Border(border);
            ring.enabled = ring.texture != null;
            Middle(ring.rectTransform, size * ProfileLook.BorderScale, at);
        }

        /// <summary>A filled circle; with <paramref name="mask"/> what's put in it is cut to the circle.</summary>
        public static RectTransform Disc(Transform parent, string name, Color color, float size, Vector2 at, bool mask = false)
        {
            var disc = Ui.Panel(parent, name, color, false);
            disc.sprite = Theme.Circle;
            if (mask) disc.gameObject.AddComponent<Mask>();
            return Middle(disc.rectTransform, size, at);
        }

        /// <summary>Nobody here: a champion in the dark inside a ring of dots; for a closed seat only the ring, faint.</summary>
        public static void EmptyMark(Transform parent, Vector2 at, bool open, bool plus = false)
        {
            if (open) Standin.Figure(Disc(parent, "Nobody", Theme.Hex("#0D1210"), 178, at, true), false);
            if (plus)
            {
                foreach (var arm in new[] { new Vector2(92, 7), new Vector2(7, 92) })
                {
                    var line = Ui.Panel(parent, "Plus", Theme.Hex("#8B958F"), false).rectTransform;
                    Middle(line, 0, at).sizeDelta = arm;
                }
            }
            const int dots = 48;
            for (int i = 0; i < dots; i++)
            {
                float a = 2 * Mathf.PI * i / dots;
                Disc(parent, "Dot", open ? Theme.Hex("#6B7A73") : Flat.Raised, 4, at + new Vector2(Mathf.Sin(a), Mathf.Cos(a)) * 98);
            }
        }

        static RectTransform Middle(RectTransform rt, float size, Vector2 at)
        {
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 1);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = at;
            rt.sizeDelta = new Vector2(size, size);
            return rt;
        }

        /// <summary>Shows a card's art when it arrives (from Scryfall, or this PC's copy).</summary>
        public static void Art(RawImage view, string card, Standin.Kind kind)
        {
            if (string.IsNullOrEmpty(card)) return;
            if (view.TryGetComponent<CoverArt>(out var cover)) cover.Face = CardFaces.Of(card);
            Standin.Load(view, kind, card);
        }
    }

    /// <summary>
    /// The line where a banner's art ends: straight at the sides, dipping round the picture in the middle. Draws either the
    /// stone panel below that line, or the metal edge along it.
    /// </summary>
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class Scoop : MaskableGraphic
    {
        /// <summary>From the picture's middle to the lowest point, for a picture 196 wide.</summary>
        public const float Radius = 152;
        const float Shoulder = 78, Turn = 91, Fillet = 24; // below the middle: the straight line, and where the round part starts
        const float Above = 9, Below = 15, Length = 192;   // the edge picture around the line, and how long one repeat is
        Texture strip;
        float middle, scale;

        public static void Add(Transform parent, string name, Texture strip, float middle, float scale)
        {
            var s = Ui.Stretch(Ui.Rect(parent, name)).gameObject.AddComponent<Scoop>();
            s.raycastTarget = false;
            s.strip = strip;
            s.middle = middle;
            s.scale = scale;
            s.edge = name == "Metal edge";
            s.color = s.edge || Flat.Obsidian != null ? Color.white : Flat.PanelColor;
            s.SetAllDirty();
        }

        bool edge;
        public override Texture mainTexture => (edge ? strip : Flat.Obsidian) ?? s_WhiteTexture;

        /// <summary>The line from left to right: x from the banner's middle, y down from the picture's middle.</summary>
        public static List<Vector2> Line(float halfWidth, float scale)
        {
            float x = Mathf.Sqrt(Radius * Radius - Turn * Turn), corner = x + (Turn - Shoulder) * Turn / x;
            Vector2 from = new Vector2(corner + Fillet, Shoulder), by = new Vector2(corner, Shoulder), to = new Vector2(x, Turn);
            var right = new List<Vector2>(); // from the lowest point outwards
            float end = Mathf.Atan2(x, Turn);
            for (int i = 0; i <= 28; i++) { float a = end * i / 28; right.Add(new Vector2(Mathf.Sin(a), Mathf.Cos(a)) * Radius); }
            for (int i = 1; i <= 10; i++) { float t = i / 10f; right.Add((1 - t) * (1 - t) * to + 2 * t * (1 - t) * by + t * t * from); }
            right.Add(new Vector2(Mathf.Max(halfWidth / scale, from.x + 1), Shoulder));
            var line = new List<Vector2>();
            for (int i = right.Count - 1; i > 0; i--) line.Add(new Vector2(-right[i].x, right[i].y) * scale);
            foreach (var p in right) line.Add(p * scale);
            return line;
        }

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            if (edge && strip == null) return;
            var rect = rectTransform.rect;
            var line = Line(rect.width / 2, scale);
            Vector2 centre = new Vector2(rect.center.x, rect.yMax - middle);
            float along = 0;
            for (int i = 0; i < line.Count; i++)
            {
                Vector2 p = line[i], next = line[Mathf.Min(i + 1, line.Count - 1)], last = line[Mathf.Max(i - 1, 0)];
                var at = centre + new Vector2(p.x, -p.y);
                if (edge)
                {
                    var way = (next - last).normalized;
                    var up = new Vector2(way.y, way.x); // square to the line, with y up
                    along += (p - last).magnitude;
                    mesh.AddVert(at + up * Above, color, new Vector2(along / Length, 1));
                    mesh.AddVert(at - up * Below, color, new Vector2(along / Length, 0));
                }
                else
                {
                    var foot = new Vector2(at.x, rect.yMin);
                    mesh.AddVert(at, color, new Vector2(at.x - rect.xMin, at.y - rect.yMax) / Flat.ObsidianSize);
                    mesh.AddVert(foot, color, new Vector2(foot.x - rect.xMin, foot.y - rect.yMax) / Flat.ObsidianSize);
                }
                if (i == 0) continue;
                int v = i * 2;
                mesh.AddTriangle(v - 2, v, v + 1);
                mesh.AddTriangle(v - 2, v + 1, v - 1);
            }
        }
    }
}
