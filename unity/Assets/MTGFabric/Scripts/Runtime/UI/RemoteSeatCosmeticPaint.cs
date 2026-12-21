using System;
using MTGFabric.Game;
using MTGFabric.Protocol;
using UnityEngine;
using UnityEngine.UI;

namespace MTGFabric.UI
{
    // No input, player settings writes, texture downloads, hidden-card lookup or seat identification here.
    // The caller must resolve the server-confirmed current seat; a stale/ambiguous view returns null.
    internal sealed class RemoteSeatCosmeticPaint
    {
        readonly RectTransform surface;
        RectTransform portrait;
        Image owl, accent, back;
        string paintedSleeve;
        static Sprite astral;
        internal const int AccentWidth = 120, AccentHeight = 40, BadgeSize = 26;

        internal RemoteSeatCosmeticPaint(RectTransform surface) { this.surface = surface; }

        internal void BindPortrait(RectTransform parent)
        {
            if (portrait == parent) return;
            if (owl != null) owl.enabled = false;
            portrait = parent;
            owl = null;
        }

        internal void BindConcealedLibrary(Image image)
        {
            if (back == image) return;
            // Unregister old art before a pooled or replaced graphic can be reused.
            if (back != null && paintedSleeve != null) back.sprite = TableArt.CardBack;
            back = image;
            paintedSleeve = null;
        }

        internal static string SleeveFor(PlayerState current, PublicSeatCosmetics verified)
        {
            // A partially visible library, even without an advertised top card, is not an eligible back.
            if (verified == null || current == null || !ReferenceEquals(current.cosmetics, verified) ||
                current.lost || current.libraryCount <= 0 || current.libraryTopId.HasValue ||
                current.library == null || current.library.Count != 0) return null;
            return verified.sleeve == CommanderSleeveChoice.Compass ? null : verified.sleeve;
        }

        internal void Apply(PlayerState current, PublicSeatCosmetics verified)
        {
            if (current == null || current.lost || !ReferenceEquals(current.cosmetics, verified)) verified = null;
            bool wantAccent = verified?.mat == "astral" && surface != null &&
                FitsAccent(surface.rect.width, surface.rect.height), wantOwl = verified?.icon == "owl";
            if (wantAccent && accent == null && surface != null) accent = CreateAccent(surface);
            if (accent != null && accent.enabled != wantAccent) accent.enabled = wantAccent;
            if (wantOwl && owl == null && portrait != null) owl = CreatePin(portrait);
            if (owl != null && owl.enabled != wantOwl) owl.enabled = wantOwl;
            string id = SleeveFor(current, verified);
            if (back != null && paintedSleeve != id)
            {
                back.sprite = id == null ? TableArt.CardBack : CommanderSleeveArt.For(id);
                paintedSleeve = id;
            }
        }

        internal static bool FitsAccent(float width, float height) =>
            width >= AccentWidth + 24 && height >= AccentHeight + 18;

        static Image CreatePin(RectTransform parent)
        {
            // Top left, INSIDE the existing portrait mask; leave the ally shield, life plate and state rim clear.
            var pin = CommanderHeroIcon.Pin(parent);
            if (pin == null) return null;
            var r = pin.rectTransform;
            r.anchorMin = r.anchorMax = new Vector2(.315f, .685f);
            r.pivot = Vector2.one * .5f;
            r.anchoredPosition = Vector2.zero;
            r.sizeDelta = Vector2.one * BadgeSize;
            return pin;
        }

        static Image CreateAccent(RectTransform parent)
        {
            var image = Ui.Panel(parent, "Public Astral seat etching", Color.white, false);
            if (astral == null)
            {
                var texture = new Texture2D(AccentWidth, AccentHeight, TextureFormat.RGBA32, false)
                    { name = "Astral seat etching", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
                texture.SetPixels32(Etching()); texture.Apply(false, true);
                astral = Sprite.Create(texture, new Rect(0, 0, AccentWidth, AccentHeight), Vector2.one * .5f);
            }
            image.sprite = astral;
            var r = image.rectTransform;
            r.anchorMin = r.anchorMax = r.pivot = new Vector2(1, 0);
            r.sizeDelta = new Vector2(AccentWidth, AccentHeight);
            r.anchoredPosition = new Vector2(-12, 9);
            r.SetAsFirstSibling();
            return image;
        }

        // A small fixed constellation in a seat's woodwork, rather than a replacement table
        // texture. Transparent outside the fine inlay so cards and play/ownership cues keep their contrast.
        internal static Color32[] Etching()
        {
            var pixels = new Color32[AccentWidth * AccentHeight];
            double[] px={7,27,47,63,83,105,114}, py={11,25,17,28,13,24,19};
            for (int y=0;y<AccentHeight;y++) for(int x=0;x<AccentWidth;x++)
            {
                double dot=0,line=0;
                for(int i=0;i<px.Length;i++)
                {
                    double dx=x-px[i], dy=y-py[i];
                    dot=Math.Max(dot, Math.Min(1, 2.45 - (Math.Abs(dx)+Math.Abs(dy))*.8));
                    if(i+1>=px.Length) continue;
                    double vx=px[i+1]-px[i], vy=py[i+1]-py[i];
                    double t=Math.Max(0, Math.Min(1, (dx*vx+dy*vy)/(vx*vx+vy*vy)));
                    double ex=dx-t*vx, ey=dy-t*vy;
                    line=Math.Max(line, Math.Max(0, 1.35 - Math.Sqrt(ex*ex+ey*ey)));
                }
                pixels[y*AccentWidth+x] = dot>0 ? new Color32(226,212,177,(byte)(dot*194)) :
                    new Color32(149,166,206,(byte)(Math.Min(1,line)*148));
            }
            return pixels;
        }
    }
}
