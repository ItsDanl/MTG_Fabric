using System;
using MTGFabric.Cards;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace MTGFabric.UI
{
    /// <summary>
    /// What stands where a card's picture will be. Each case looks different: a jade ring turns while the picture is on
    /// its way, a card lies face down, a player without a picture is a stone champion, and where a
    /// picture can't be had the hall stands in the dark and says so. It steps back as soon as the picture is there.
    /// </summary>
    public sealed class Standin : MonoBehaviour
    {
        /// <summary>Art = a piece of art in a box; Card = a whole card; Player = a round portrait; Place = a wide banner.</summary>
        public enum Kind { Art, Card, Player, Place }

        const float Patience = .15f; // a picture from this PC is there before this: no flash of something else
        /// <summary>For what takes the place of a stand-in that is already on screen: no pause before it shows.</summary>
        internal static bool AtOnce;
        RawImage view, mark, ring;
        TextMeshProUGUI words;
        Kind kind;
        bool missing, sized;
        float since, shown;

        /// <summary>Puts one behind a picture's view, or takes the one that is there back to waiting.</summary>
        public static Standin Behind(RawImage view, Kind kind)
        {
            foreach (Transform t in view.transform.parent)
                if (t.TryGetComponent<Standin>(out var has) && has.view == view) { has.Wait(); return has; }
            var place = Ui.Stretch(Ui.Rect(view.transform.parent, "Stand-in"));
            place.SetSiblingIndex(view.transform.GetSiblingIndex());
            var it = place.gameObject.AddComponent<Standin>();
            it.view = view;
            it.kind = kind;
            it.Build();
            it.Wait();
            return it;
        }

        static RawImage Layer(Transform parent, string name, Texture picture)
        {
            var raw = Ui.Rect(parent, name).gameObject.AddComponent<RawImage>();
            raw.raycastTarget = false;
            raw.texture = picture;
            raw.enabled = false;
            Ui.Stretch(raw.rectTransform);
            return raw;
        }

        void Build()
        {
            if (kind == Kind.Card)
            {
                var back = CommanderSleeveArt.For(null);
                mark = Ui.Stretch(Ui.Rect(transform, "Face down")).gameObject.AddComponent<RoundPicture>();
                mark.raycastTarget = false;
                mark.enabled = false;
                mark.texture = back != null ? back.texture : null;
            }
            else if (kind != Kind.Player)
            {
                mark = CoverArt.Create(transform, "Hall", .5f);
                mark.texture = Resources.Load<Texture2D>("UI/EclipseHome");
            }
            else mark = Layer(transform, "Champion", Champion);
            if (kind != Kind.Place) ring = Layer(transform, "Turning ring", Ring);
        }

        static Texture Champion => Craft.Picture("Menu/seat")?.texture;
        static Texture Ring => Craft.Picture("Menu/waiting")?.texture;

        /// <summary>A picture was asked for.</summary>
        void Wait()
        {
            missing = false;
            since = AtOnce ? Anim.Now - 1 : Anim.Now;
            shown = AtOnce ? 1 : 0;
            if (words != null) words.enabled = false;
            LateUpdate();
        }

        /// <summary>It won't come.</summary>
        public void Missing(string say = "No picture")
        {
            missing = true;
            if (kind != Kind.Art && kind != Kind.Card) return;
            if (words == null)
            {
                words = Flat.Line(transform, say, 20, Flat.Ivory, TextAlignmentOptions.Center, "No picture");
                Ui.Stretch(words.rectTransform, 8, 0, 8, 0);
            }
            words.text = say;
        }

        void LateUpdate()
        {
            if (view == null) { Destroy(gameObject); return; }
            bool here = view.enabled && view.texture != null;
            // Under a picture that fades in it stays until that one covers it.
            float want = here ? 0 : Anim.Now - since > Patience || missing ? 1 : 0;
            shown = here && view.color.a < .98f ? shown : Mathf.MoveTowards(shown, want, Anim.Dt * 7);
            bool waiting = !missing;
            float breath = Anim.Reduced ? .5f : .5f + .5f * Mathf.Sin(Anim.Now * 3.2f);
            if (mark != null)
            {
                float light = kind == Kind.Place ? .42f : kind == Kind.Player ? .80f : kind == Kind.Card ? .50f : .30f;
                bool on = missing || kind == Kind.Card || kind == Kind.Place;
                Paint(mark, light, on ? shown : 0);
            }
            if (ring != null)
            {
                Paint(ring, 1, waiting ? shown * (.45f + .35f * breath) : 0);
                if (ring.enabled)
                {
                    var box = ((RectTransform)transform).rect.size;
                    float size = Mathf.Min(Mathf.Min(box.x, box.y) * (kind == Kind.Player ? .5f : .34f), 120);
                    var rt = ring.rectTransform;
                    rt.anchorMin = rt.anchorMax = new Vector2(.5f, .5f);
                    rt.sizeDelta = new Vector2(size, size);
                    if (!Anim.Reduced) rt.localRotation = Quaternion.Euler(0, 0, -Anim.Now * 90 % 360);
                }
            }
            if (words != null)
            {
                words.enabled = missing && shown > 0 && ((RectTransform)transform).rect.width > 110;
                words.alpha = shown;
            }
        }

        static void Paint(RawImage layer, float light, float alpha)
        {
            layer.enabled = alpha > 0 && layer.texture != null;
            if (layer.enabled) layer.color = new Color(light, light, light, alpha);
        }

        /// <summary>A stone champion where a player would be: bright when someone sits there, in the dark when nobody does.</summary>
        public static RawImage Figure(Transform parent, bool someone)
        {
            var figure = Layer(parent, someone ? "Champion" : "Nobody yet", Champion);
            figure.enabled = figure.texture != null;
            figure.color = someone ? new Color(.80f, .80f, .80f) : new Color(.26f, .29f, .275f);
            return figure;
        }

        /// <summary>Shows a card's picture (or only its art) when it arrives, and what stands in for it until then.</summary>
        /// <param name="still">False once the view is meant to show something else.</param>
        public static void Load(RawImage view, Kind kind, string card, string printing = null, Func<bool> still = null, bool exact = false)
        {
            var standin = Behind(view, kind);
            CardImages.Instance.Get(card, printing, tex =>
            {
                if (view == null || tex == null || still != null && !still()) return;
                view.texture = tex;
                view.enabled = true;
            }, art: kind != Kind.Card, exact: exact, missing: () =>
            {
                if (standin != null && (still == null || still())) standin.Missing();
            });
        }
    }
}
