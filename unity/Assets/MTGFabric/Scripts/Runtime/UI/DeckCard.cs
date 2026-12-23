using System;
using MTGFabric.Cards;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace MTGFabric.UI
{
    /// <summary>
    /// A card on the deck editor's table or in its card finder. It glides to its place when the cards around it change.
    /// Until its picture is here it shows its name and cost, so you can already work with it.
    /// </summary>
    sealed class DeckCard : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, IPointerClickHandler
    {
        const float Glide = 16;
        static readonly Color Shaded = new Color(0.36f, 0.38f, 0.37f);

        public string CardName { get; private set; }
        public float Width { get; private set; }
        /// <summary>Where it belongs: its top left corner, from its parent's.</summary>
        public Vector2 Place;
        /// <summary>How much of it you can see, from its top: the next card in the lane covers the rest.</summary>
        public float Showing;
        public Action Entered, Left, Clicked;
        RoundPicture plate, edge, back;
        float born = -1, faced;
        RawImage picture;
        Standin waiting;
        RectTransform tab, tick;
        TextMeshProUGUI tabCount;
        Image problem;
        int version;
        bool dim;

        public RectTransform Rect => (RectTransform)transform;

        public static DeckCard Create(Transform parent, string name, string printing, CardInfo info, float width)
        {
            var rt = Ui.Rect(parent, "Card " + name);
            Flat.At(rt, 0, 0, width, DeckParts.CardHeight(width));
            var card = rt.gameObject.AddComponent<DeckCard>();
            card.CardName = name;
            card.Width = width;
            var shadow = Ui.Panel(rt, "Shadow", new Color(0, 0, 0, 0.5f), false);
            shadow.sprite = Theme.Soft;
            shadow.type = Image.Type.Sliced;
            Ui.Stretch(shadow.rectTransform, -12, -18, -12, -4);
            card.edge = Ui.Stretch(Ui.Rect(rt, "Picked")).gameObject.AddComponent<RoundPicture>();
            card.edge.color = Flat.Ivory;
            card.edge.raycastTarget = card.edge.enabled = false;
            card.plate = Ui.Stretch(Ui.Rect(rt, "Plate")).gameObject.AddComponent<RoundPicture>();
            card.plate.color = Theme.Hex("#26302C");
            // The waiting face: what you need to know, where a printed card has it.
            float cost = DeckParts.Cost(card.plate.transform, info?.mana_cost, 19, 9, 11);
            var words = DeckParts.Words(card.plate.transform, name, 18, Flat.Ivory, TextAlignmentOptions.Left, true, "Name");
            Flat.At(words, 10, 6, width - 20 - cost, 28);
            var type = DeckParts.Words(card.plate.transform, info?.type_line ?? "", 18, Flat.Dim, TextAlignmentOptions.Left, false, "Type");
            Flat.At(type, 10, DeckParts.CardHeight(width) * 0.565f, width - 20, 26);
            var art = Ui.Panel(card.plate.transform, "Art place", Flat.Field, false).rectTransform;
            Flat.At(art, 9, 38, width - 18, DeckParts.CardHeight(width) * 0.565f - 42);
            card.waiting = Standin.Behind(DeckParts.Picture(art), Standin.Kind.Art);
            card.back = Ui.Stretch(Ui.Rect(card.plate.transform, "Face down")).gameObject.AddComponent<RoundPicture>();
            card.back.texture = CommanderSleeveArt.For(null)?.texture;
            card.back.raycastTarget = false;
            card.back.enabled = card.back.texture != null;
            card.picture = DeckParts.Picture(card.plate.transform);
            card.Show(printing);
            return card;
        }

        /// <summary>Loads the picture of a printing; an earlier, slower one can no longer replace it.</summary>
        public void Show(string printing)
        {
            int mine = ++version;
            CardImages.Instance.Get(CardName, printing, tex =>
            {
                if (this == null || mine != version) return;
                tex.mipMapBias = -0.7f; // names on small cards need the sharper copy
                picture.texture = tex;
                if (!picture.enabled) faced = born < 0 || Anim.Now - born < .07f ? 1 : 0; // it was at hand: no turning up
                picture.enabled = true;
                Face(0);
                if (waiting != null) waiting.gameObject.SetActive(false);
            }, missing: () => { if (this != null && mine == version && waiting != null) waiting.Missing(); });
        }

        public void SetPlace(float x, float y, bool now = false)
        {
            Place = new Vector2(x, -y);
            if (now || Anim.Reduced) Rect.anchoredPosition = Place;
        }

        /// <summary>An ivory frame inside the card's own outline, so it never covers the name on the card above.</summary>
        public bool Picked
        {
            set
            {
                edge.enabled = value;
                float inset = value ? 4 : 0;
                Ui.Stretch(plate.rectTransform, inset, inset, inset, inset);
            }
        }

        /// <summary>Stands back: it isn't one of the cards you asked for.</summary>
        public bool Dim
        {
            set
            {
                if (dim == value) return;
                dim = value;
                var c = value ? Shaded : Color.white;
                picture.color = new Color(c.r, c.g, c.b, picture.color.a);
            }
        }

        const float Patience = .9f;
        /// <summary>A new card lies face down until its picture is here, and then comes up once. Only after a long wait does it
        /// show its name and cost instead.</summary>
        void Face(float dt)
        {
            if (picture.enabled && faced < 1)
            {
                faced = Anim.Reduced ? 1 : Mathf.Min(1, faced + dt / .12f); // it turns over, once
            }
            else if (!picture.enabled && back.enabled && Anim.Now - born > Patience)
            {
                float a = back.color.a - dt / .2f;
                back.color = new Color(1, 1, 1, a);
                back.enabled = a > 0;
            }
            if (!picture.enabled) return;
            var c = picture.color;
            picture.color = new Color(c.r, c.g, c.b, faced >= .5f ? 1 : 0);
            plate.transform.localScale = new Vector3(Mathf.Max(.02f, Mathf.Abs(Mathf.Cos(faced * Mathf.PI))), 1, 1);
            if (faced >= 1) back.enabled = false;
        }

        /// <summary>A small stone tag at the card's right edge.</summary>
        RectTransform Tag(string name, float top, Vector2 size)
        {
            var stone = Flat.Textured(Ui.Panel(transform, name, Flat.PanelColor, false), Flat.PanelColor).rectTransform;
            stone.anchorMin = stone.anchorMax = stone.pivot = Vector2.one;
            stone.anchoredPosition = new Vector2(0, -top);
            stone.sizeDelta = size;
            Flat.Across(Ui.Panel(stone, "Light edge", new Color(1, 1, 1, 0.3f), false), 0, 2);
            Flat.AcrossBottom(Ui.Panel(stone, "Shade edge", new Color(0, 0, 0, 0.6f), false), 0, 2);
            return stone;
        }

        /// <summary>A dark tab with the number of copies, only when there is more than one.</summary>
        public void SetCount(int count, bool shown = true)
        {
            if (count < 2 || !shown) { if (tab != null) tab.gameObject.SetActive(false); return; }
            if (tab == null)
            {
                tab = Tag("Copies", 5, new Vector2(46, 28));
                tabCount = DeckParts.Words(tab, "", 23, Flat.Ivory, TextAlignmentOptions.Center, true, "Count");
                Ui.Stretch(tabCount.rectTransform);
            }
            tab.gameObject.SetActive(true);
            tabCount.text = count.ToString();
        }

        /// <summary>A tick on the art: this card is in your deck.</summary>
        public void SetTick(bool on)
        {
            if (!on) { if (tick != null) tick.gameObject.SetActive(false); return; }
            if (tick == null)
            {
                tick = Tag("In your deck", Width * 0.17f, new Vector2(40, 36));
                var mark = Ui.Panel(tick, "Tick", Flat.Jade, false);
                mark.sprite = Flat.TickSprite;
                Ui.Stretch(mark.rectTransform, 7, 7, 7, 7);
            }
            tick.gameObject.SetActive(true);
        }

        /// <summary>A red mark beside the title with the reason on hover; null = nothing wrong.</summary>
        public void SetProblem(string reason)
        {
            if (reason == null) { if (problem != null) problem.gameObject.SetActive(false); return; }
            if (problem == null)
            {
                problem = DeckParts.ProblemMark(transform, 28);
                Flat.At(problem, -16, 4, 28, 28); // over the edge: the name stays readable
            }
            problem.gameObject.SetActive(true);
            Tooltip.Attach(problem, reason);
        }

        void LateUpdate()
        {
            if (born < 0) born = Anim.Now;
            if (faced < 1) Face(Anim.Dt);
            var at = Rect.anchoredPosition;
            if (at == Place) return;
            at = Vector2.Lerp(at, Place, Anim.Smooth(Glide));
            Rect.anchoredPosition = (at - Place).sqrMagnitude < 0.1f ? Place : at;
        }

        public void OnPointerEnter(PointerEventData e) => Entered?.Invoke();
        public void OnPointerExit(PointerEventData e) => Left?.Invoke();
        public void OnPointerClick(PointerEventData e) { if (e.button == PointerEventData.InputButton.Left && !e.dragging) Clicked?.Invoke(); }
    }
}
