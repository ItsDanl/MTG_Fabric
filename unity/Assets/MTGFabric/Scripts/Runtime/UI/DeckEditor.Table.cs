using System;
using System.Collections.Generic;
using System.Linq;
using MTGFabric.Cards;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace MTGFabric.UI
{
    /// <summary>The table view: a stone plate with one carved lane per mana value, the commander's first, the lands' last.</summary>
    public sealed partial class DeckEditor
    {
        const float LaneTop = 88, LaneGap = 10, LanePad = 12;

        /// <summary>Which lane a card lies in. Pure, so that it can be tested.</summary>
        public readonly struct LanePlan
        {
            public readonly bool Zero; // the lane for cards that cost nothing, only when there are any
            public readonly int Top;   // the last mana lane: this mana value and up
            public LanePlan(bool zero, int top) { Zero = zero; Top = top; }
            public int Count => 2 + Top + (Zero ? 1 : 0);
            public int Lands => Count - 1;
            public int Of(float manaValue)
            {
                int mv = Mathf.Clamp(Mathf.RoundToInt(manaValue), Zero ? 0 : 1, Top);
                return Zero ? mv + 1 : mv;
            }
            public string Sign(int lane)
            {
                if (lane == 0) return "commander";
                if (lane == Lands) return "lands";
                int mv = Zero ? lane - 1 : lane;
                return "n" + mv + (mv == Top ? "up" : "");
            }
        }

        RectTransform table, plate, tray, laneRoot, cardRoot;
        LanePlan plan;
        float lanePitch, cardWidth;
        readonly List<TextMeshProUGUI> laneCounts = new List<TextMeshProUGUI>();
        readonly Dictionary<DeckModel.Entry, DeckCard> cards = new Dictionary<DeckModel.Entry, DeckCard>();
        CardInfo ghost; // the finder's card under the pointer: the table opens a place for it
        RectTransform ghostSlot;
        TextMeshProUGUI ghostName;
        (string name, Vector3 at, float width) flying; // a card just added travels from where you clicked it

        void BuildTable()
        {
            table = Ui.Rect(root, "Table");
            plate = Ui.Rect(table, "Stone");
            var stone = Ui.Stretch(Ui.Rect(plate, "Texture")).gameObject.AddComponent<RawImage>();
            stone.texture = DeckParts.Stone("stone");
            stone.raycastTarget = false;
            laneRoot = Ui.Stretch(Ui.Rect(plate, "Lanes"));
            cardRoot = Ui.Stretch(Ui.Rect(plate, "Cards"));
            tray = Flat.Textured(Ui.Panel(table, "Tray", Flat.PanelColor), Flat.PanelColor).rectTransform;
            var lip = Ui.Panel(tray, "Shadow", new Color(0, 0, 0, 0.55f), false);
            lip.sprite = Theme.Soft;
            lip.type = Image.Type.Sliced;
            Flat.Across(lip, -14, 28, -20, -20);
            lip.transform.SetParent(plate, true);
        }

        RectTransform welcome;

        /// <summary>On the bare stone of a new deck: what to do first.</summary>
        void Welcome(RectTransform over, float width, float height)
        {
            if (welcome != null) UnityEngine.Object.Destroy(welcome.gameObject);
            welcome = MenuScreen.Slab(over, "First step");
            welcome.anchorMin = welcome.anchorMax = welcome.pivot = new Vector2(.5f, .5f);
            welcome.sizeDelta = new Vector2(width, height);
            Flat.At(Flat.Title(welcome, "Choose a commander", 40, TextAlignmentOptions.Center, "Title"), 32, 34, width - 64, 56);
            Flat.Rule(welcome, 112, width - 140);
            Flat.At(DeckParts.Words(welcome, listView ? "Pick one on the left" : "Pick one below", 24, Flat.Ivory, TextAlignmentOptions.Right, name: "How"), 32, 160, width / 2 - 56, 52);
            Flat.At(DeckParts.Words(welcome, "or", 22, Flat.Dim, TextAlignmentOptions.Center, name: "Or"), width / 2 - 24, 160, 48, 52);
            Flat.At(Small(Flat.Quiet(welcome, "Import a deck", () => { if (!EditorModalOpen) OpenImport(); }, "Import a deck")), width / 2 + 40, 160, 200, 52);
            welcome.gameObject.SetActive(deck != null && deck.Total == 0);
        }

        void LayLanes()
        {
            var size = plate.sizeDelta;
            plate.Find("Texture").GetComponent<RawImage>().uvRect = new Rect(0, 0, size.x / 1024, size.y / 512);
            bool zero = deck != null && deck.Main.Any(e => !IsLand(e) && Mathf.RoundToInt(CardData.Instance.Cached(e.Name)?.cmc ?? 1) == 0)
                || ghost != null && ghost.MainType() != "Land" && Mathf.RoundToInt(ghost.cmc) == 0;
            plan = new LanePlan(zero, Wide ? 7 : 6);
            float edge = Wide ? 31 : 20;
            lanePitch = (size.x - 2 * edge + LaneGap) / plan.Count;
            cardWidth = lanePitch - LaneGap - 16;
            Ui.Clear(laneRoot);
            laneCounts.Clear();
            for (int i = 0; i < plan.Count; i++)
            {
                float x = edge + i * lanePitch, w = lanePitch - LaneGap;
                var pit = NineSlice(laneRoot, "Lane");
                Flat.At(pit, x - LanePad, LaneTop - LanePad, w + 2 * LanePad, size.y - LaneTop - 12 + 2 * LanePad);
                var sign = Ui.Rect(laneRoot, "Sign").gameObject.AddComponent<RawImage>();
                sign.texture = DeckParts.Stone(plan.Sign(i));
                sign.raycastTarget = false;
                Flat.At(sign, x + 2, 8, 96, 72);
                var count = DeckParts.Engraved(laneRoot, 28, TextAlignmentOptions.BottomRight, "Cards in lane");
                Flat.At(count, x + w - 86, 24, 80, 46);
                laneCounts.Add(count);
            }
        }

        static Sprite laneSprite;
        static Image NineSlice(Transform parent, string name)
        {
            var tex = DeckParts.Stone("lane");
            if (laneSprite == null && tex != null)
                laneSprite = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), Vector2.one / 2, 200, 0, SpriteMeshType.FullRect, Vector4.one * 96);
            var img = Ui.Panel(parent, name, Color.white, false);
            img.sprite = laneSprite;
            img.type = Image.Type.Sliced;
            img.pixelsPerUnitMultiplier = 1;
            return img;
        }

        void DrawLanes()
        {
            LayLanes();
            foreach (var gone in cards.Keys.Where(e => !deck.Main.Contains(e) && !deck.Commanders.Contains(e)).ToList())
            {
                if (hoveredEntry == gone) { hoveredEntry = null; ParkToolbar(); }
                UnityEngine.Object.Destroy(cards[gone].gameObject);
                cards.Remove(gone);
            }
            PlaceCards();
        }

        void RefreshLanes() => PlaceCards();

        /// <summary>Every card to its place, with a gap for the finder's card under the pointer. Cards already out glide.</summary>
        void PlaceCards()
        {
            var lanes = new List<DeckModel.Entry>[plan.Count];
            for (int i = 0; i < lanes.Length; i++) lanes[i] = new List<DeckModel.Entry>();
            lanes[0].AddRange(deck.Commanders);
            foreach (var e in Sorted(deck.Main)) lanes[IsLand(e) ? plan.Lands : plan.Of(CardData.Instance.Cached(e.Name)?.cmc ?? 0)].Add(e);
            lanes[plan.Lands] = lanes[plan.Lands].OrderByDescending(e => e.Count).ThenBy(e => e.Name).ToList();

            int ghostLane = -1, ghostAt = 0;
            if (ghost != null && !InDeck(ghost.name))
            {
                bool commander = BecomesCommander(ghost);
                ghostLane = commander ? 0 : ghost.MainType() == "Land" ? plan.Lands : plan.Of(ghost.cmc);
                var lane = lanes[ghostLane];
                ghostAt = commander ? 0 : ghostLane == plan.Lands
                    ? lane.Count(e => e.Count > 1 || string.Compare(e.Name, ghost.name, StringComparison.Ordinal) < 0)
                    : lane.Count(e => (CardData.Instance.Cached(e.Name)?.cmc ?? 0) is var mv && (mv < ghost.cmc
                        || mv == ghost.cmc && string.Compare(e.Name, ghost.name, StringComparison.OrdinalIgnoreCase) < 0));
            }
            float room = plate.sizeDelta.y - LaneTop - 12 - 16 - DeckParts.CardHeight(cardWidth);
            int order = 0;
            for (int i = 0; i < lanes.Length; i++)
            {
                float x = (Wide ? 31 : 20) + i * lanePitch + 8;
                int n = lanes[i].Count + (i == ghostLane ? 1 : 0), slot = 0;
                // Every name stays readable: in a very full lane the last card slips under the tray instead.
                float step = Mathf.Min(cardWidth * 0.2136f, room / Mathf.Max(1, n - 1)), least = cardWidth * 0.16f;
                if (step < least) step = Mathf.Min(least, (room + DeckParts.CardHeight(cardWidth) * 0.45f) / (n - 1));
                for (int k = 0; k < n; k++)
                {
                    float y = LaneTop + 8 + k * step;
                    if (i == ghostLane && k == ghostAt) { ShowGhost(x, y, order++); continue; }
                    var e = lanes[i][slot++];
                    if (!cards.TryGetValue(e, out var card) || !Mathf.Approximately(card.Width, cardWidth))
                    {
                        if (card != null) UnityEngine.Object.Destroy(card.gameObject);
                        card = cards[e] = NewCard(e);
                        card.SetPlace(x, y, true);
                        if (flying.name != null && flying.name == e.Name && !Anim.Reduced)
                        {
                            Vector2 from = cardRoot.InverseTransformPoint(flying.at);
                            card.Rect.anchoredPosition = from - new Vector2(cardRoot.rect.xMin, cardRoot.rect.yMax);
                        }
                    }
                    card.SetPlace(x, y);
                    card.Showing = k < n - 1 ? step : DeckParts.CardHeight(cardWidth);
                    card.transform.SetSiblingIndex(order++);
                    card.SetCount(e.Count, hoveredEntry != e);
                    card.SetProblem(ProblemTip(e.Name));
                    card.Dim = !InRole(e.Name);
                }
                DeckParts.SetEngraved(laneCounts[i], lanes[i].Count == 0 ? "" : lanes[i].Sum(e => e.Count).ToString());
            }
            flying = default;
            if (ghostLane < 0 && ghostSlot != null) ghostSlot.gameObject.SetActive(false);
        }

        DeckCard NewCard(DeckModel.Entry e)
        {
            var card = DeckCard.Create(cardRoot, e.Name, e.Printing, CardData.Instance.Cached(e.Name), cardWidth);
            card.Entered = () =>
            {
                hoveredEntry = e;
                card.Picked = true;
                card.SetCount(e.Count, false);
                // On the art, where name and cost stay readable; on a covered card in the strip that shows, over the cost.
                bool covered = card.Showing < cardWidth * 0.5f;
                ShowTools(card.transform, e, covered ? new Vector2(30, card.Showing - 6) : new Vector2(42, 42), new Vector2(covered ? 7 : 12, covered ? 5 : cardWidth * 0.18f));
                Read(e.Name, e.Printing, e);
            };
            card.Left = () =>
            {
                card.Picked = false;
                card.SetCount(e.Count);
                if (hoveredEntry == e) hoveredEntry = null;
                if (toolbar.parent == card.transform) ParkToolbar();
            };
            return card;
        }

        /// <summary>The place a card from the finder would take: a jade inlay with its name.</summary>
        void ShowGhost(float x, float y, int order)
        {
            if (ghostSlot == null)
            {
                var plate = Ui.Rect(cardRoot, "Place for it").gameObject.AddComponent<RoundPicture>();
                plate.raycastTarget = false;
                plate.color = Theme.Hex("#2F8F66");
                ghostSlot = plate.rectTransform;
                ghostName = DeckParts.Words(ghostSlot, "", 20, Flat.Ivory, TextAlignmentOptions.Left, true, "Name");
            }
            ghostSlot.gameObject.SetActive(true);
            Flat.At(ghostSlot, x, y, cardWidth, DeckParts.CardHeight(cardWidth));
            Flat.At(ghostName, 12, 4, cardWidth - 24, cardWidth * 0.2136f - 6);
            ghostSlot.SetSiblingIndex(order);
            ghostName.text = CardData.Front(ghost.name);
        }

        bool InDeck(string name) => deck.Main.Concat(deck.Commanders).Any(e =>
            string.Equals(CardData.Front(e.Name), CardData.Front(name), StringComparison.OrdinalIgnoreCase));

        /// <summary>The first legendary creature you add to a deck without a commander leads it.</summary>
        bool BecomesCommander(CardInfo c) => deck.Commanders.Count == 0 && (CardIndexFile.Current?.Find(c.name)?.CanBeCommander
            ?? (c.type_line ?? "").StartsWith("Legendary") && c.MainType() == "Creature");

        int ghostTurn;
        void SetGhost(CardInfo card)
        {
            int turn = ++ghostTurn;
            void Now()
            {
                if (turn != ghostTurn || deck == null || listView) return;
                bool lanesChange = card != null && !plan.Zero && card.MainType() != "Land" && Mathf.RoundToInt(card.cmc) == 0;
                ghost = card;
                if (lanesChange) DrawLanes(); else PlaceCards();
            }
            // Leaving waits a moment: going from one card to the next must not close and reopen the gap.
            if (card != null) Now(); else MainThread.After(0.12f, Now);
        }
    }
}
