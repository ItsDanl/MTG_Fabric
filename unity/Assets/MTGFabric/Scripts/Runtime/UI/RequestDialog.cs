using System;
using System.Collections.Generic;
using System.Linq;
using MTGFabric.Cards;
using MTGFabric.Game;
using MTGFabric.Protocol;
using Newtonsoft.Json.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace MTGFabric.UI
{
    /// <summary>
    /// Shows a Forge "request" (a question the game is waiting on) and sends the reply.
    /// Handles every kind in docs/PROTOCOL.md: confirm, option, choose, chooseEntity, chooseAbility, order,
    /// number, text, assignAmount, assignCombatDamage. Unknown kinds get an explicit "use Forge's default" answer.
    ///
    /// Validation mirrors what Forge will accept (min/max, totals): Done stays disabled until the answer is valid.
    /// </summary>
    public sealed class RequestDialog
    {
        readonly RectTransform root;
        readonly GameSession session;
        readonly Action<CardState> inspect;
        /// <summary>Preview beside a row (clear of the options); null = at the pointer.</summary>
        readonly Action<CardState, RectTransform> inspectBeside;
        readonly Func<bool> commanderFocus, requestOnTop;
        int shownRequestId = -1;
        RequestMessage shownAbilityOrder;
        AbilityOrderDrag activeOrder;
        internal bool DraggingAbility => activeOrder != null && activeOrder.Dragging;
        internal PopupNavigation Keyboard { get; set; }

        public RequestDialog(Transform parent, GameSession session, Action<CardState> inspect,
            Action<CardState, RectTransform> inspectBeside = null, Func<bool> commanderFocus = null, Func<bool> requestOnTop = null)
        {
            this.session = session;
            this.inspect = inspect;
            this.inspectBeside = inspectBeside;
            this.commanderFocus = commanderFocus;
            this.requestOnTop = requestOnTop;
            // Dimmed backdrop: blocks clicks on the board while Forge waits for this answer.
            var backdrop = Ui.Panel(parent, "Request Dialog", new Color(0, 0, 0, 0.78f));
            root = Stage.Layer(Ui.Stretch(backdrop.rectTransform));
            Juice.Appear(root.gameObject);
            root.gameObject.SetActive(false);
        }

        public bool IsOpen => root.gameObject.activeSelf;
        public RectTransform Root => root;

        /// <summary>Call whenever the session changed: opens, keeps or closes the dialog.</summary>
        public void Refresh()
        {
            var r = session.PendingRequest;
            if (r == null)
            {
                root.gameObject.SetActive(false);
                shownRequestId = -1;
                shownAbilityOrder = null;
                activeOrder = null;
                return;
            }
            // Keep a live draft only for the same challenge. A reconnect can reuse a request number.
            if (r.requestId == shownRequestId && (ReferenceEquals(r, shownAbilityOrder) ||
                (shownAbilityOrder == null && !AbilityOrderDrag.IsAbilityOrder(r)))) return;
            shownRequestId = r.requestId;
            activeOrder = null;
            shownAbilityOrder = AbilityOrderDrag.IsAbilityOrder(r) ? r : null;
            Ui.Clear(root);
            root.gameObject.SetActive(true);
            Sfx.Play("open");
            Build(r);
        }

        void Build(RequestMessage r)
        {
            // Centre stage, like the opening-hand decision: the card it is about on the left, the question and the
            // choices in the middle, the answer buttons at the bottom.
            var about = r.cardId.HasValue ? session.FindCard(r.cardId.Value) : null;
            // Abilities of one card (Forge's "choose an ability"): that card is what the question is about.
            var abilityCards = r.options.Where(o => o.kind == "ability" && o.cardId.HasValue).Select(o => o.cardId.Value).Distinct().ToList();
            if (about == null && abilityCards.Count == 1) about = session.FindCard(abilityCards[0]);
            if (about == null && r.kind == "assignCombatDamage") about = session.FindCard(r.attackerId);
            root.GetComponent<Image>().color = new Color(0, 0, 0, Stage.DimAlpha);
            string title = !string.IsNullOrEmpty(r.title) ? r.title : DefaultTitle(r.kind), message = r.message;
            string commanderSubject = null;
            if (r.kind == "confirm" && r.options.Count == 2 && !string.IsNullOrEmpty(message))
            {
                var q = QuestionText.Describe(message, r.options[0].label, r.options[1].label, about?.name);
                commanderSubject = q.CommanderSubject;
                title = q.Title;
                message = q.Detail;
                r.options[0].label = q.Yes;
                r.options[1].label = q.No;
            }
            if ((r.kind == "confirm" || r.kind == "option") && r.options.Count <= 3 && r.options.Count > 0)
            {
                var row = Stage.Question(root, title, message, commanderSubject);
                row.name = "Options";
                foreach (var option in r.options)
                {
                    int index = option.index;
                    var button = Ui.Button(row, Icons.Symbols(option.label), () => session.Reply(ProtocolParser.ReplyIndex(r.requestId, index)), 20);
                    Stage.Answer(button, index == r.@default || r.options.Count == 1);
                }
                return;
            }
            bool compactOptions = (r.kind == "confirm" || r.kind == "option") && r.options.Count > 3;
            bool compactOrder = AbilityOrderDrag.IsAbilityOrder(r);
            bool compactStage = compactOptions || compactOrder;
            bool open = r.kind == "arrange" || (r.kind.StartsWith("choose") || r.kind == "reveal") && r.options.Count > 0
                && r.options.All(o => o.kind == "card" && o.cardId >= 0);
            if (open) (title, message) = Stage.Ask(title, message, about);
            var col = Stage.Column(root, about, compactStage, open);
            var detail = compactOptions && string.Equals(title?.Trim(), message?.Trim(), StringComparison.Ordinal)
                ? null : message;
            if (compactOptions && r.kind == "option" && string.IsNullOrWhiteSpace(detail))
                detail = "Select an option.";
            Stage.Title(col, title, detail, compactStage ? root : null);

            switch (r.kind)
            {
                case "confirm":
                case "option":
                    BuildOptions(col, r);
                    // Peek is excluded from layout; paint and raycast above the header's ScrollRect.
                    if (compactOptions) col.Find("Peek")?.SetAsLastSibling();
                    break;
                case "choose":
                case "chooseEntity":
                case "chooseAbility":
                case "reveal": // Forge shows cards (revealed or looked at); nothing to pick, OK when seen
                    BuildChoose(col, r);
                    break;
                case "order":
                    BuildOrder(col, r);
                    if (compactOrder) col.Find("Peek")?.SetAsLastSibling();
                    break;
                case "number":
                case "text":
                    BuildInput(col, r);
                    break;
                case "assignAmount":
                    BuildAssignAmount(col, r);
                    break;
                case "arrange":
                    BuildArrange(col, r);
                    break;
                case "assignCombatDamage":
                    BuildCombatDamage(col, r);
                    break;
                default:
                    Ui.Text(col, "This client can't show the question type \"" + r.kind + "\" yet.", 16, Theme.Danger);
                    AddFooter(col, "Use Forge's default", () => session.Reply(ProtocolParser.ReplyDefault(r.requestId)), () => true);
                    break;
            }
        }

        static string DefaultTitle(string kind)
        {
            switch (kind)
            {
                case "order": return "Put these in order";
                case "chooseAbility": return "Choose an ability";
                case "assignCombatDamage": return "Assign combat damage";
                case "assignAmount": return "Divide the amount";
                case "arrange": return "Arrange";
                case "reveal": return "Revealed";
                default: return "Choose";
            }
        }

        // confirm / option: one button per option.
        void BuildOptions(RectTransform col, RequestMessage r)
        {
            var row = Ui.ScrollList(col, "Options", out var scroll);
            var layout = row.GetComponent<VerticalLayoutGroup>();
            layout.spacing = 8;
            // Keep the scroll hit surface and RectMask2D; don't paint a second backing panel.
            row.parent.GetComponent<Image>().color = Color.clear;
            var viewportFit = scroll.gameObject.AddComponent<ModeOptionViewportLayout>();
            viewportFit.Content = row;
            viewportFit.Budget = root;
            viewportFit.flexibleWidth = 1;
            viewportFit.flexibleHeight = 0;
            foreach (var o in r.options)
            {
                int index = o.index;
                var b = Ui.Button(row, Icons.Symbols(o.label), () => session.Reply(ProtocolParser.ReplyIndex(r.requestId, index)), 27);
                var surface = b.GetComponent<Image>();
                surface.color = Theme.Hex("#435851");
                CommanderUiMaterial.Apply(surface, inset: 5);
                // Tint only the active choice, never Forge's default answer.
                var tint = b.colors;
                tint.selectedColor = new Color(1.32f, 1.18f, .92f);
                tint.highlightedColor = new Color(1.28f, 1.20f, 1.08f);
                b.colors = tint;
                var label = b.GetComponentInChildren<TextMeshProUGUI>();
                // A mode is often an entire rules sentence. A common left edge lets players
                // compare the first verbs without hunting across centered lines of uneven length.
                label.alignment = TextAlignmentOptions.MidlineLeft;
                label.fontStyle = FontStyles.Normal;
                label.color = Theme.Hex("#F1F5F8");
                label.lineSpacing = 4;
                Ui.Stretch(label.rectTransform, 32, 13, 47, 13);
                var fit = b.gameObject.AddComponent<ModeOptionRowLayout>();
                fit.Label = label;
                fit.flexibleWidth = 1;
                fit.flexibleHeight = 0;
                fit.minHeight = 60;
            }
        }

        // choose / chooseEntity / chooseAbility: toggle rows, Done when min <= picked <= max.
        /// <summary>
        /// Forge's "choose a pile" (Fact or Fiction...): its options are a fake "-- Pile 1 (2 cards) --" card, that
        /// pile's cards, then the same for pile 2; only a pile header is an accepted answer (Forge asks again
        /// otherwise). Each pile is one framed group of its cards; clicking anywhere on it picks the pile.
        /// </summary>
        void BuildPiles(RectTransform col, RequestMessage r)
        {
            var row = PopupChoiceStrip.Create(col, "Piles", -1, 28, 12, flexible:true);
            float cardH = root.rect.height * 0.3f, scale = cardH / CardWidget.BaseHeight;
            RequestOption header = null;
            var piles = new List<(RequestOption header, List<CardState> cards)>();
            foreach (var o in r.options)
            {
                if (o.cardId.HasValue && o.cardId.Value < 0) { header = o; piles.Add((o, new List<CardState>())); continue; }
                if (header == null || !o.cardId.HasValue) continue;
                piles[piles.Count - 1].cards.Add(session.FindCard(o.cardId.Value) ?? new CardState { id = o.cardId.Value, name = o.label });
            }
            for (int p = 0; p < piles.Count; p++)
            {
                var (head, cards) = piles[p];
                var frame = Ui.Round(Ui.Panel(row, "Pile " + (p + 1), new Color(0.072f, 0.082f, 0.077f, 0.92f)));
                var edge = frame.gameObject.AddComponent<Outline>();
                edge.effectColor = new Color(Theme.Gold.r, Theme.Gold.g, Theme.Gold.b, 0.6f);
                edge.effectDistance = new Vector2(1, -1);
                var v = Ui.VCol(frame.rectTransform, 10, 16);
                v.childAlignment = TextAnchor.UpperCenter;
                v.childForceExpandHeight = false;
                var label = Ui.Text(frame.transform, $"PILE {p + 1}  ·  {cards.Count} {(cards.Count == 1 ? "card" : "cards")}", 20, Theme.Gold, TextAlignmentOptions.Center);
                if (Theme.Display != null) label.font = Theme.Display;
                label.characterSpacing = 6;
                label.raycastTarget = false;
                Ui.Size(label, -1, 32);
                var cardsRow = Ui.Rect(frame.transform, "Cards");
                Ui.HRow(cardsRow, -CardWidget.BaseHeight * scale * 0.45f, 0, TextAnchor.MiddleCenter).childForceExpandHeight = false;
                Ui.Size(cardsRow, -1, CardWidget.BaseHeight * scale);
                foreach (var c in cards)
                {
                    var w = CardWidget.Create(cardsRow, c, CardHighlight.None, scale, _ => { }, _ => session.Reply(ProtocolParser.ReplyIndices(r.requestId, new[] { head.index })));
                    w.gameObject.AddComponent<HoverLift>();
                }
                if (cards.Count == 0) Ui.Text(cardsRow, "Face down", 18, Theme.TextDim, TextAlignmentOptions.Center);
                float width = Mathf.Max(260, CardWidget.BaseHeight * scale * (0.55f * Mathf.Max(0, cards.Count - 1) + 1) + 40);
                Ui.Size(frame, width, CardWidget.BaseHeight * scale + 90);
                int pick = head.index;
                Ui.Clickable(frame.gameObject, () => session.Reply(ProtocolParser.ReplyIndices(r.requestId, new[] { pick })));
                Juice.HoverGrow(frame.gameObject, 1.03f);
            }
        }

        void BuildChoose(RectTransform col, RequestMessage r)
        {
            if (r.options.Any(o => o.cardId.HasValue && o.cardId.Value < 0 && (o.label ?? "").StartsWith("-- Pile"))) { BuildPiles(col, r); return; }
            var picked = new List<int>();
            // Forge uses -1 for "no limit" (e.g. informational lists: min -1, max -1).
            int min = Math.Max(0, r.min);
            int max = r.max < 0 ? r.options.Count : r.max;
            var hint = Ui.Text(col, "", 17, Theme.TextDim, TextAlignmentOptions.Center);
            Button done = null;
            var rows = new Dictionary<int, Image>();
            var cards = new Dictionary<int, (CardWidget w, CardState c, float scale)>();

            bool infoOnly = r.kind == "reveal" || (r.min < 0 && r.max < 0); // Forge: a list to read, nothing to pick
            // Pick one (an ability, a mode, one card): the click is the answer, as in Arena. A "Done" with nothing
            // picked used to cancel silently (e.g. casting Mulldrifter): cancelling is an explicit button instead.
            bool singlePick = !infoOnly && max == 1;

            void Update()
            {
                hint.text = infoOnly || singlePick ? "" : min == max ? $"Choose {max}  ·  {picked.Count} chosen" : $"Choose {min} to {max}  ·  {picked.Count} chosen";
                hint.gameObject.SetActive(hint.text.Length > 0);
                foreach (var kv in rows) kv.Value.color = picked.Contains(kv.Key) ? PickedColor : RowColor;
                foreach (var kv in cards)
                {
                    kv.Value.w.Bind(kv.Value.c, picked.Contains(kv.Key) ? CardHighlight.Chosen : CardHighlight.None, kv.Value.scale);
                    Stage.PickMark(kv.Value.w, kv.Value.scale, picked.IndexOf(kv.Key) + 1);
                }
                if (done != null)
                {
                    done.interactable = picked.Count >= min && picked.Count <= max;
                    if (!infoOnly) Ui.SetLabel(done, picked.Count == 0 && min == 0 ? "Choose none" : "Done");
                }
            }

            // The answer row: Done (several picks) or OK (a list to read); a single pick needs only Cancel, if allowed.
            void Footer()
            {
                if (singlePick)
                {
                    if (min == 0)
                        Stage.Secondary(Stage.Footer(col), r.kind == "chooseAbility" ? "Cancel" : "Choose none",
                            () => session.Reply(ProtocolParser.ReplyIndices(r.requestId, new int[0])));
                    return;
                }
                done = AddFooter(col, infoOnly ? "OK" : "Done", () => session.Reply(ProtocolParser.ReplyIndices(r.requestId, picked)), () => true);
            }

            void Toggle(int index)
            {
                if (infoOnly) return;
                if (singlePick) { session.Reply(ProtocolParser.ReplyIndices(r.requestId, new[] { index })); return; }
                if (picked.Contains(index)) picked.Remove(index);
                else if (max == 1) { picked.Clear(); picked.Add(index); }
                else if (picked.Count < max) picked.Add(index);
                Update();
            }

            // Only card options are drawn as cards. Abilities carry their card's id too, but drawing them as cards showed
            // the same card once per ability with no way to tell them apart: they are rows with the ability's text.
            if (r.options.Count > 0 && r.options.All(o => o.kind == "card" && o.cardId.HasValue))
            {
                var found = new List<(GameObject go, string text)>();
                if (r.options.Count > SearchFrom) SearchBox(col, r, found, singlePick ? (Action<int>)Toggle : null);
                CardChoices(col, r.options, (index, w, c, scale) =>
                {
                    cards[index] = (w, c, scale);
                    w.SetHandlers(_ => { }, _ => Toggle(index));
                    if (!infoOnly) PopupCardControl.Bind(w);
                    found.Add((w.gameObject, CardWords(c) + "\u0001" + index));
                });
                Footer();
                Update();
                return;
            }

            // Text choices: a readable column in the middle, not the full width.
            Stage.Narrow(col, 1000);
            var words = new List<(GameObject go, string text)>();
            if (r.options.Count > SearchFrom) SearchBox(col, r, words, singlePick ? (Action<int>)Toggle : null);
            var list = Ui.ScrollList(col, "Choices", out _);
            Ui.Size(list.parent.GetComponent<Image>(), -1, -1, -1, 1);
            list.parent.GetComponent<Image>().color = Color.clear;
            ((VerticalLayoutGroup)list.GetComponent<VerticalLayoutGroup>()).spacing = 6;
            var canReadClipped = infoOnly ? null : CurrentChoiceDescription(r);

            foreach (var o in r.options)
            {
                int index = o.index;
                var row = Ui.Round(Ui.Panel(list, "Option " + index, RowColor));
                Ui.Size(row, -1, 52);
                string option = OptionLabel(o);
                var t = Ui.Text(row.transform, Icons.Symbols(option), 20, Theme.Text, TextAlignmentOptions.MidlineLeft);
                Ui.Stretch(t.rectTransform, 18, 7, 18, 7);
                row.gameObject.AddComponent<PopupRowFit>().Setup(t);
                if (canReadClipped != null && (o.kind == "ability" || o.kind == "text"))
                {
                    // Keep the existing row and a readable floor (12 screen units at 720p).
                    t.enableAutoSizing = true;
                    t.fontSizeMin = 18;
                    t.fontSizeMax = 20;
                    Tooltip.AttachClippedLabel(row, t, canReadClipped);
                }
                rows[index] = row;
                words.Add((row.gameObject, option + "\u0001" + index));
                Ui.Clickable(row.gameObject, () => Toggle(index));
                AddHoverInspect(row.gameObject, o);
            }

            Footer();
            Update();
        }

        // Request options come to this seat only. Stay on the same live question and phase; a replay
        // can have the same request id, so use object identity without reading any rejoin data.
        Func<bool> CurrentChoiceDescription(RequestMessage built)
        {
            var opening = session.Hello;
            var state = session.State;
            int? owner = LiveCommanderChoiceOwner();
            if (opening == null || opening.seat <= 0 || state == null || state.gameOver || !owner.HasValue) return null;
            var hello = new WeakReference<HelloMessage>(opening);
            int seat = opening.seat, turn = state.turn;
            string phase = state.phase;
            return () => hello.TryGetTarget(out var original) &&
                SameChoiceDescription(built, session.PendingRequest, original, session.Hello,
                    seat, owner, LiveCommanderChoiceOwner(), turn, phase, session.State) &&
                requestOnTop?.Invoke() == true && root.gameObject.activeInHierarchy &&
                (!root.TryGetComponent<CanvasGroup>(out var group) || group.alpha > 0);
        }

        int? LiveCommanderChoiceOwner()
        {
            if (commanderFocus?.Invoke() != true || !session.HasLivePublicSeatView || session.GameOver != null) return null;
            var local = session.Me;
            return local != null && !local.lost && local.id >= 0 ? local.id : (int?)null;
        }

        static bool SameChoiceDescription(RequestMessage built, RequestMessage current, HelloMessage opening,
            HelloMessage live, int seat, int? owner, int? currentOwner, int turn, string phase, StateMessage state) =>
            built != null && ReferenceEquals(built, current) && opening != null && ReferenceEquals(opening, live) &&
            seat > 0 && live.seat == seat && owner >= 0 && currentOwner == owner &&
            state?.gameOver == false && state.turn == turn && state.phase == phase;

        // This is an immediate, focus-only handoff within one local rebuild, never cached by card
        // name, position, or request number. A private/synthetic card option never supplies an anchor.
        CardState PublicFocusFace(RequestMessage request, RequestOption option)
        {
            if (Keyboard == null || option?.cardId == null || !ReferenceEquals(request, session.PendingRequest) ||
                requestOnTop?.Invoke() != true || !session.HasLivePublicSeatView || session.GameOver != null || HandCard.Held ||
                request.options.Count(o => o.index == option.index) != 1 ||
                (root.TryGetComponent<CanvasGroup>(out var group) && group.alpha <= .001f)) return null;
            var face = session.FindCard(option.cardId.Value);
            return CardComparison.CanPin(session.Hello, session.State, face) ? face : null;
        }

        static bool SamePublicFocusRow(RequestOption oldOption, RequestOption newOption, CardState before, CardState after) =>
            oldOption != null && ReferenceEquals(oldOption, newOption) && before != null && !before.faceDown && !before.peek &&
            ReferenceEquals(before, after) && before.id == oldOption.cardId;

        void RestorePublicFocus(RectTransform col, RequestMessage request, RequestOption option, RequestOption replacementOption,
            CardState formerFace, GameObject former, Selectable replacement)
        {
            if (formerFace != null && replacement != null &&
                SamePublicFocusRow(option, replacementOption, formerFace, PublicFocusFace(request, option)))
                Keyboard?.RestoreExactFocus(col, former, replacement);
        }

        // order: rows with up/down buttons. First = top (as Forge lists it).
        void BuildOrder(RectTransform col, RequestMessage r)
        {
            if (r.options.Count > 0 && r.options.All(o => o.kind == "card" && o.cardId.HasValue)) { BuildCardOrder(col, r); return; }
            var order = r.options.Select(o => o.index).ToList();
            bool triggers = r.options.All(o => o.kind == "ability");
            bool canDrag = AbilityOrderDrag.IsAbilityOrder(r);
            var hint = Ui.Text(col, canDrag ? "Top ability resolves first. Drag or use Up / Down."
                : triggers ? "The top ability resolves first. Move abilities up or down to change the order."
                : "Move items up or down. The top item goes first.", canDrag ? 22 : 17,
                canDrag ? Theme.Text : Theme.TextDim,
                canDrag ? TextAlignmentOptions.MidlineLeft : TextAlignmentOptions.Center);
            Ui.Size(hint, -1, canDrag ? 42 : 32);
            var list = Ui.ScrollList(col, "Order", out var scroll);
            AbilityOrderViewportLayout viewportFit = null;
            if (canDrag)
            {
                list.GetComponent<VerticalLayoutGroup>().spacing = 6;
                scroll.GetComponent<Image>().color = Color.clear;
                viewportFit = scroll.gameObject.AddComponent<AbilityOrderViewportLayout>();
                viewportFit.Content = list;
                viewportFit.Budget = root;
                viewportFit.Column = col.GetComponent<VerticalLayoutGroup>();
                viewportFit.Header = col.Find("Heading") as RectTransform;
                viewportFit.Hint = hint.rectTransform;
                viewportFit.HintLabel = hint;
                viewportFit.BaseHint = hint.text;
                viewportFit.OverflowHint = $"Top resolves first · {order.Count} abilities · Scroll for more";
                viewportFit.flexibleWidth = 1;
                viewportFit.flexibleHeight = 0;
            }
            else Ui.Size(list.parent.GetComponent<Image>(), -1, -1, -1, 1);
            AbilityOrderDrag drag = null;
            bool Current() => ReferenceEquals(session.PendingRequest, r) && session.IsConnected && session.GameOver == null &&
                root.gameObject.activeInHierarchy && !HandCard.Held && (requestOnTop == null || requestOnTop()) &&
                (!root.TryGetComponent<CanvasGroup>(out var group) || (group.alpha > .001f && group.interactable && group.blocksRaycasts));
            bool CanChange() => !canDrag || (drag != null && !drag.Dragging && Current());
            if (canDrag)
            {
                activeOrder = drag = scroll.gameObject.AddComponent<AbilityOrderDrag>();
                drag.Init(scroll, order, Current);
            }

            void Rebuild(RequestOption moved = null, GameObject former = null, CardState formerFace = null, bool wasUp = false)
            {
                drag?.ResetRows();
                Ui.Clear(list);
                Selectable replacement = null;
                RequestOption replacementOption = null;
                for (int pos = 0; pos < order.Count; pos++)
                {
                    int p = pos;
                    var o = r.options.First(x => x.index == order[p]);
                    var row = Ui.Panel(list, "Row", canDrag ? Theme.Hex("#2F423C") : RowColor);
                    if (canDrag) Ui.Round(row);
                    Ui.Size(row, -1, triggers ? 98 : 60);
                    Ui.HRow(row.rectTransform, 6, 4);
                    var sourceCard = o.cardId.HasValue ? session.FindCard(o.cardId.Value) : null;
                    bool hasVisibleSource = sourceCard != null && !sourceCard.faceDown;
                    string source = hasVisibleSource ? sourceCard.name : null;
                    // The source's art leads the row: which creature's trigger this is reads at a glance.
                    if (hasVisibleSource)
                    {
                        var thumb = Ui.Round(Ui.Panel(row.transform, "Source", Theme.Background, false));
                        Ui.Size(thumb, triggers ? 120 : 72, -1);
                        thumb.gameObject.AddComponent<Mask>();
                        var art = Ui.Rect(thumb.transform, "Art").gameObject.AddComponent<RawImage>();
                        Ui.Stretch(art.rectTransform, 1, 1, 1, 1);
                        art.raycastTarget = false;
                        art.enabled = false;
                        CardImages.Instance.Get(sourceCard.name, sourceCard.Printing, tex =>
                        {
                            if (art == null) return; // the list was rebuilt meanwhile
                            art.texture = tex;
                            art.enabled = tex != null;
                        }, art: true);
                    }
                    string description = StackText.Clean(o.label);
                    if (!string.IsNullOrEmpty(source) && !Names(description, source))
                        description = source + "  ·  " + description;
                    string symbols = Icons.Symbols(description);
                    var t = Ui.Text(row.transform, (p + 1) + ".  " + symbols, canDrag ? 24 : 17, Theme.Text, TextAlignmentOptions.MidlineLeft);
                    t.overflowMode = TextOverflowModes.Overflow;
                    Ui.Size(t, 0, -1, 1);
                    // The order list already scrolls. Grow an individual row for its full protocol-supplied
                    // text rather than clipping it or forcing players to discover the tooltip.
                    float used = hasVisibleSource ? 146 + (triggers ? 120 : 72) : 140;
                    if (canDrag) used += AbilityOrderDrag.GripWidth + 6 + 32;
                    row.gameObject.AddComponent<PopupRowFit>().Setup(t, used, triggers ? 98 : 60, canDrag ? 20 : 12, setChildHeights: true);
                    Tooltip.Attach(row, description);
                    Button up = null, down = null;
                    up = Ui.Button(row.transform, "Up", () => Move(-1, up), canDrag ? 20 : 14);
                    Ui.Size(up, canDrag ? 76 : 60);
                    up.interactable = p > 0;
                    down = Ui.Button(row.transform, "Down", () => Move(1, down), canDrag ? 20 : 14);
                    Ui.Size(down, canDrag ? 76 : 60);
                    down.interactable = p < order.Count - 1;
                    if (canDrag)
                    {
                        DressOrderMove(up);
                        DressOrderMove(down);
                    }
                    drag?.Register(o.index, row.rectTransform, at =>
                    {
                        t.text = (at + 1) + ".  " + symbols;
                        up.interactable = at > 0;
                        down.interactable = at < order.Count - 1;
                    });
                    if (ReferenceEquals(o, moved)) { replacement = wasUp ? up : down; replacementOption = o; }
                    AddHoverInspect(row.gameObject, o, canDrag ? face => Current() && !face.faceDown && !face.peek : (Func<CardState, bool>)null);

                    void Move(int delta, Button button)
                    {
                        if (!CanChange()) return;
                        int at = canDrag ? order.IndexOf(o.index) : p;
                        if (at < 0 || at + delta < 0 || at + delta >= order.Count) return;
                        var selected = EventSystem.current?.currentSelectedGameObject;
                        var face = selected == button.gameObject && PopupNavigation.Eligible(button, col) ? PublicFocusFace(r, o) : null;
                        Swap(order, at, at + delta);
                        Rebuild(o, selected, face, delta < 0);
                    }
                }
                RestorePublicFocus(col, r, moved, replacementOption, formerFace, former, replacement);
            }
            Rebuild();
            var done = AddFooter(col, "Done", () => session.Reply(ProtocolParser.ReplyIndices(r.requestId, order)), CanChange);
            if (viewportFit != null) viewportFit.Footer = done.transform.parent as RectTransform;
            if (r.canRemember)
                AddFooterButton(done.transform.parent, "Done and remember", () =>
                {
                    if (CanChange()) session.Reply(ProtocolParser.Reply(r.requestId,
                        new JObject { ["indices"] = new JArray(order), ["remember"] = true }));
                });
        }

        static void DressOrderMove(Button button)
        {
            button.image.color = Theme.Hex("#476058");
            var tint = button.colors;
            tint.disabledColor = new Color(.52f, .60f, .66f, .48f);
            button.colors = tint;
        }

        /// <summary>
        /// Ordering cards (e.g. which goes on top of the library): the cards in a row like every card choice; click them
        /// in the order you want and each gets its number. Cards not clicked keep their order after the clicked ones.
        /// </summary>
        void BuildCardOrder(RectTransform col, RequestMessage r)
        {
            var picked = new List<int>();
            var badges = new Dictionary<int, TextMeshProUGUI>();
            var hint = Ui.Text(col, "Click the cards in order: the first you click is first (on top).", 17, Theme.TextDim, TextAlignmentOptions.Center);
            void Update()
            {
                foreach (var kv in badges)
                {
                    int n = picked.IndexOf(kv.Key);
                    kv.Value.transform.parent.gameObject.SetActive(n >= 0);
                    kv.Value.text = (n + 1).ToString();
                }
                hint.text = picked.Count == 0 ? "Click the cards in order: the first you click is first (on top)."
                    : picked.Count + " of " + r.options.Count + " in order";
            }
            CardChoices(col, r.options, (index, w, c, scale) =>
            {
                var badge = Ui.Panel(w.transform, "Order", Theme.Gold, false);
                badge.sprite = Theme.Circle;
                var rt = badge.rectTransform;
                rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 1);
                rt.sizeDelta = new Vector2(46, 46);
                rt.anchoredPosition = new Vector2(0, -10);
                var t = Ui.Text(badge.transform, "", 24, Theme.Hex("#06120D"), TextAlignmentOptions.Center);
                t.fontStyle = FontStyles.Bold;
                Ui.Stretch(t.rectTransform);
                badges[index] = t;
                PopupCardControl.Bind(w);
                w.SetHandlers(_ => { }, _ =>
                {
                    if (picked.Contains(index)) picked.Remove(index); else picked.Add(index);
                    Update();
                });
            });
            var done = AddFooter(col, "Done", () =>
                session.Reply(ProtocolParser.ReplyIndices(r.requestId, picked.Concat(r.options.Select(o => o.index).Where(i => !picked.Contains(i))).ToList())), () => true);
            AddFooterButton(done.transform.parent, "Reset", () => { picked.Clear(); Update(); });
            Update();
        }

        static void Swap(List<int> l, int a, int b)
        {
            if (a < 0 || b < 0 || a >= l.Count || b >= l.Count) return;
            (l[a], l[b]) = (l[b], l[a]);
        }

        // number / text: an input field.
        void BuildInput(RectTransform col, RequestMessage r)
        {
            Stage.Narrow(col, 820);
            if (r.kind == "number" && r.stepper) { BuildStepper(col, r); return; }
            var input = MenuScreen.Input(col, "", false);
            input.textComponent.fontSize = 22;
            Ui.Size(input.GetComponent<RectTransform>(), -1, 52);
            input.text = r.initial ?? "";
            if (r.kind == "number") input.contentType = TMP_InputField.ContentType.IntegerNumber;
            input.ActivateInputField();
            AddFooter(col, "OK", () => session.Reply(ProtocolParser.ReplyValue(r.requestId, input.text)),
                () => r.kind != "number" || int.TryParse(input.text, out _), input);
        }

        /// <summary>Forge's number questions (X costs...): a big number with − / +, quick Min / Max, Cancel.</summary>
        void BuildStepper(RectTransform col, RequestMessage r)
        {
            int min = r.min, max = r.max; // max -1 = no upper limit
            bool capped = r.affordable.HasValue; // X: no higher than what you can pay (like Arena)
            if (capped) max = r.affordable.Value;
            int value = int.TryParse(r.initial, out int v) ? v : min;
            Ui.Text(col, capped ? $"You can pay for up to {max}" : max >= 0 ? $"From {min} to {max}" : $"{min} or more",
                18, Theme.TextDim, TextAlignmentOptions.Center);
            var row = Ui.Rect(col, "Stepper");
            Ui.HRow(row, 30, 0, TextAnchor.MiddleCenter).childForceExpandHeight = false; // round buttons, not tall pills
            Ui.Size(row, -1, 150);
            TextMeshProUGUI number = null;
            Button minus = null, plus = null;
            void Set(int x)
            {
                value = Mathf.Max(min, max >= 0 ? Mathf.Min(max, x) : x);
                number.text = value.ToString();
                minus.interactable = value > min;
                plus.interactable = max < 0 || value < max;
                Juice.Punch(number.transform, 0.12f);
            }
            minus = Ui.Button(row, "−", () => Set(value - 1), 48, "Minus");
            Theme.Ghost(minus);
            Ui.Size(minus, 96, 96);
            number = Ui.Text(row, "", 110, Color.white, TextAlignmentOptions.Center);
            if (Theme.Display != null) number.font = Theme.Display;
            Ui.Size(number, 220, 150);
            plus = Ui.Button(row, "+", () => Set(value + 1), 48, "Plus");
            Theme.Ghost(plus);
            Ui.Size(plus, 96, 96);
            var quick = Ui.Rect(col, "Quick");
            Ui.HRow(quick, 10, 0, TextAnchor.MiddleCenter).childForceExpandHeight = false;
            Ui.Size(quick, -1, 44, -1, 0);
            MenuScreen.Choice(quick, "Min (" + min + ")", false, () => Set(min));
            if (max >= 0) MenuScreen.Choice(quick, "Max (" + max + ")", false, () => Set(max));
            foreach (Transform chip in quick) Ui.Size(chip.GetComponent<Image>(), 150, 40); // chips, not slivers
            Set(value);
            var done = AddFooter(col, "OK", () => session.Reply(ProtocolParser.ReplyValue(r.requestId, value.ToString())), () => true);
            AddFooterButton(done.transform.parent, "Cancel", () => session.Reply(ProtocolParser.ReplyValue(r.requestId, null)));
        }

        // assignAmount: split an amount between targets (+/-). Forge's server checks the total too.
        void BuildAssignAmount(RectTransform col, RequestMessage r)
        {
            var amounts = new int[r.options.Count];
            var hint = Ui.Text(col, "", 20, Theme.TextDim, TextAlignmentOptions.Center);
            Button done = null;
            var slots = r.options.Select(o => (o.cardId.HasValue ? session.FindCard(o.cardId.Value) : null, OptionLabel(o))).ToList();
            List<TextMeshProUGUI> labels = null;
            void Update()
            {
                int left = r.amount - amounts.Sum();
                hint.text = left > 0 ? $"<b>{left}</b> {r.label} left to divide" : $"All {r.amount} {r.label} divided";
                for (int i = 0; i < labels.Count; i++) labels[i].text = amounts[i].ToString();
                if (done != null) done.interactable = left == 0;
            }
            labels = AmountSlots(col, slots, k => amounts.Sum() < r.amount, amounts, () => Update());
            done = AddFooter(col, "Done", () => session.Reply(ProtocolParser.Reply(r.requestId, new JObject { ["amounts"] = new JArray(amounts) })), () => true);
            AddFooterButton(done.transform.parent, "Split evenly", () => session.Reply(ProtocolParser.ReplyDefault(r.requestId)));
            Update();
        }

        /// <summary>
        /// Dividing an amount (damage, counters) between targets: each target as a card (or a nameplate for a player)
        /// with a large − / amount / + under it, in one centred row. Returns the amount labels (one per slot).
        /// </summary>
        List<TextMeshProUGUI> AmountSlots(RectTransform col, IList<(CardState card, string name)> slots, Func<int, bool> canAdd,
            int[] amounts, Action changed)
        {
            var labels = new List<TextMeshProUGUI>();
            var row = PopupChoiceStrip.Create(col, "Targets", -1, 20, 12, flexible:true);
            float cardH = Mathf.Clamp((root.rect.width * .7f / Mathf.Max(1, slots.Count)) * CardWidget.BaseHeight / CardWidget.BaseWidth, 156f, Mathf.Max(156f,root.rect.height * .32f));
            float scale = cardH / CardWidget.BaseHeight, cardW = CardWidget.BaseWidth * scale;
            for (int i = 0; i < slots.Count; i++)
            {
                int k = i;
                var slot = Ui.Rect(row, "Slot " + k);
                var v = Ui.VCol(slot, 12, 0);
                v.childAlignment = TextAnchor.UpperCenter;
                v.childForceExpandHeight = v.childForceExpandWidth = false;
                Ui.Size(slot, Mathf.Max(cardW, 220), cardH + 90);
                var (card, name) = slots[k];
                if (card != null)
                {
                    var w = CardWidget.Create(slot, card.Face(), CardHighlight.None, scale, _ => { }, _ => { });
                    w.gameObject.AddComponent<HoverLift>();
                }
                else
                {
                    var plate = Ui.Round(Ui.Panel(slot, "Plate", new Color(0.072f, 0.082f, 0.077f, 0.95f)));
                    Ui.Size(plate, cardW, cardH);
                    // A player: a nameplate the size of a card, "You" for yourself, no deck name.
                    string who = name == session.Me?.name ? "You" : System.Text.RegularExpressions.Regex.Replace(name ?? "", @" \(.*\)$", "");
                    var t = Ui.Text(plate.transform, "<size=48>" + Icons.Game(Icons.Player) + "</size>\n" + who, 26, Theme.Text, TextAlignmentOptions.Center);
                    Ui.Stretch(t.rectTransform, 10, 10, 10, 10);
                }
                var controls = Ui.Rect(slot, "Amount");
                Ui.HRow(controls, 10, 0, TextAnchor.MiddleCenter).childForceExpandHeight = false;
                Ui.Size(controls, -1, 60);
                var minus = Ui.Button(controls, "−", () => { if (amounts[k] > 0) amounts[k]--; changed(); }, 30, "Minus " + k);
                Theme.Ghost(minus);
                Ui.Size(minus, 52, 52);
                var amount = Ui.Text(controls, "0", 40, Color.white, TextAlignmentOptions.Center);
                if (Theme.Display != null) amount.font = Theme.Display;
                Ui.Size(amount, 96, 56);
                labels.Add(amount);
                var plus = Ui.Button(controls, "+", () => { if (canAdd(k)) { amounts[k]++; Juice.Punch(amount.transform, 0.15f); } changed(); }, 30, "Plus " + k);
                Theme.Ghost(plus);
                Ui.Size(plus, 52, 52);
            }
            return labels;
        }

        // arrange (Scry and similar): two named zones; click a card to move it to the end of the other zone.
        const float ArrangeScale = 1.75f;
        void BuildArrange(RectTransform col, RequestMessage r)
        {
            var top = r.options.Select(o => o.index).ToList();
            var bottom = new List<int>();
            if (!r.topOK) { bottom.AddRange(top); top.Clear(); }
            RectTransform topRow = Tray("Top of library"), bottomRow = Tray("Bottom of library");
            // A place on the table for each end of the library.
            RectTransform Tray(string title)
            {
                Ui.Size(Ui.Text(col, title, 20, Theme.Text, TextAlignmentOptions.Center), -1, 26, -1, 0);
                var row = PopupChoiceStrip.Create(col, title, CardWidget.BaseHeight * ArrangeScale + 56, 0, 4);
                Inlay.On(row.parent.GetComponent<Image>(), Inlay.Floor, 14, 5);
                return row;
            }

            void Redraw(RequestOption moved = null, GameObject former = null, CardState formerFace = null)
            {
                Ui.Clear(topRow);
                Ui.Clear(bottomRow);
                Selectable replacement = null;
                RequestOption replacementOption = null;
                Fill(topRow, top, bottom, r.bottomOK);
                Fill(bottomRow, bottom, top, r.topOK);
                // An empty place says how cards get there.
                foreach (var (row, cards, open) in new[] { (topRow, top, r.topOK), (bottomRow, bottom, r.bottomOK) })
                    if (cards.Count == 0 && open) Ui.Text(row, "Click a card to move it here", 20, Theme.TextDim, TextAlignmentOptions.Center, "Empty");
                RestorePublicFocus(col, r, moved, replacementOption, formerFace, former, replacement);

                void Fill(RectTransform row, List<int> from, List<int> to, bool canMove)
                {
                    for (int pos = 0; pos < from.Count; pos++)
                    {
                        int index = from[pos];
                        var o = r.options.First(x => x.index == index);
                        var card = o.cardId.HasValue ? session.FindCard(o.cardId.Value) : null;
                        if (card == null) card = new CardState { id = o.cardId ?? -1, name = o.label };
                        CardWidget w = null;
                        w = CardWidget.Create(row, card, CardHighlight.None, ArrangeScale, _ => { }, _ =>
                        {
                            if (!canMove) return;
                            var selected = EventSystem.current?.currentSelectedGameObject;
                            var control = w.GetComponent<Selectable>();
                            var face = selected == w.gameObject && PopupNavigation.Eligible(control, col) ? PublicFocusFace(r, o) : null;
                            from.Remove(index);
                            to.Add(index);
                            Redraw(o, selected, face);
                        });
                        if (canMove)
                        {
                            PopupCardControl.Bind(w);
                            if (ReferenceEquals(o, moved)) { replacement = w.GetComponent<Selectable>(); replacementOption = o; }
                        }
                        Stage.PickMark(w, ArrangeScale, pos + 1);
                    }
                }
            }

            Redraw();
            var footer = AddFooter(col, "Done", () => session.Reply(ProtocolParser.Reply(r.requestId,
                new JObject { ["top"] = new JArray(top), ["bottom"] = new JArray(bottom) })), () => true);
            AddFooterButton(footer.transform.parent, "Reset", () =>
            {
                top.Clear(); bottom.Clear();
                (r.topOK ? top : bottom).AddRange(r.options.Select(o => o.index));
                Redraw();
            });
        }

        // assignCombatDamage: split the attacker's damage among its blockers (and the defender with trample).
        // The same rules as Forge desktop, which the server checks again: blockers in order unless "ordered" is false,
        // and damage to the defender only once every blocker has lethal damage.
        void BuildCombatDamage(RectTransform col, RequestMessage r)
        {
            var slots = r.targets.Select(t => (id: t.cardId, lethal: t.lethal, label: session.FindCard(t.cardId)?.name ?? "#" + t.cardId)).ToList();
            if (r.defenderId >= 0)
                slots.Add((id: -1, lethal: int.MaxValue, label: r.defenderIsPlayer ? session.FindPlayer(r.defenderId)?.name ?? "Defender" : session.FindCard(r.defenderId)?.name ?? "Defender"));
            var amounts = new int[slots.Count];
            var hint = Ui.Text(col, "", 20, Theme.TextDim, TextAlignmentOptions.Center);
            Button done = null;
            List<TextMeshProUGUI> labels = null;

            bool CanAdd(int k)
            {
                if (amounts.Sum() >= r.damage) return false;
                if (slots[k].id == -1) return Enumerable.Range(0, slots.Count - 1).All(i => amounts[i] >= slots[i].lethal);
                return !r.ordered || Enumerable.Range(0, k).All(i => amounts[i] >= slots[i].lethal);
            }

            void Update()
            {
                int left = r.damage - amounts.Sum();
                hint.text = left > 0 ? $"<b>{left}</b> of {r.damage} damage left to assign" : $"All {r.damage} damage assigned";
                // Each blocker: amount / what's lethal, a skull once it is.
                for (int i = 0; i < slots.Count; i++)
                    labels[i].text = amounts[i] + (slots[i].id == -1 ? ""
                        : amounts[i] >= slots[i].lethal ? "<size=60%> " + Icons.Game(Icons.Skull, "#F87171") + "</size>"
                        : "<size=55%><color=#8A93A6>/" + slots[i].lethal + "</color></size>");
                done.interactable = amounts.Sum() == r.damage;
            }

            labels = AmountSlots(col, slots.Select(sl => (sl.id == -1 ? (r.defenderIsPlayer ? null : session.FindCard(r.defenderId)) : session.FindCard(sl.id), sl.label)).ToList(),
                CanAdd, amounts, () => Update());

            done = AddFooter(col, "Done", () =>
            {
                var assignments = new JObject();
                for (int i = 0; i < slots.Count; i++) if (amounts[i] > 0) assignments[slots[i].id.ToString()] = amounts[i];
                session.Reply(ProtocolParser.Reply(r.requestId, new JObject { ["assignments"] = assignments }));
            }, () => amounts.Sum() == r.damage);
            AddFooterButton(done.transform.parent, "Assign automatically", () => session.Reply(ProtocolParser.ReplyDefault(r.requestId)));
            Update();
        }

        /// <summary>Lists longer than this get a search box (Forge's creature types, card names, big library searches).</summary>
        const int SearchFrom = 10;

        /// <summary>
        /// A search box above a long list of choices: every word typed must appear in an option (cards: name, types,
        /// rules text, keywords), the rest hide. It has the keyboard from the start, so you can just type "goblin".
        /// Enter picks the option when exactly one is left (<paramref name="pickOnly"/> gets its option index).
        /// Each item's text ends with "\u0001" + its option index.
        /// </summary>
        TMP_InputField SearchBox(RectTransform col, RequestMessage built, List<(GameObject go, string text)> items, Action<int> pickOnly)
        {
            // A fixed-height slot in the column; the box and the count are placed by hand inside it (no layout group:
            // the input field's own children made a layout row stretch it into a tall square).
            var row = Ui.Rect(col, "Search");
            Ui.Size(row, -1, 48, -1, 0);
            var input = MenuScreen.Input(row, "Search", false);
            input.textComponent.fontSize = 20;
            ((TextMeshProUGUI)input.placeholder).fontSize = 20;
            var box = (RectTransform)input.transform;
            box.anchorMin = box.anchorMax = box.pivot = new Vector2(0.5f, 0.5f);
            box.sizeDelta = new Vector2(460, 46);
            box.anchoredPosition = Vector2.zero;
            var count = Ui.Text(row, "", 16, Theme.TextDim, TextAlignmentOptions.MidlineLeft);
            var countRt = count.rectTransform;
            countRt.anchorMin = countRt.anchorMax = new Vector2(0.5f, 0.5f);
            countRt.pivot = new Vector2(0, 0.5f);
            countRt.sizeDelta = new Vector2(120, 46);
            countRt.anchoredPosition = new Vector2(230 + 14, 0);

            void Filter(string query)
            {
                var terms = (query ?? "").ToLowerInvariant().Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                int shown = 0;
                foreach (var (go, text) in items)
                {
                    if (go == null) continue;
                    string hay = text.Substring(0, Math.Max(0, text.LastIndexOf('\u0001'))).ToLowerInvariant();
                    bool on = terms.All(t => hay.IndexOf(t, StringComparison.Ordinal) >= 0);
                    if (go.activeSelf != on) go.SetActive(on);
                    if (on) shown++;
                }
                count.text = terms.Length == 0 ? "" : shown + " / " + items.Count;
            }

            input.onValueChanged.AddListener(Filter);
            input.onSubmit.AddListener(_ =>
            {
                // TMP also submits from its own editor loop, separate from the desktop popup input router.
                if (pickOnly == null || PopupNavigation.ClaimedThisFrame || Input.GetKeyDown(KeyCode.Escape) ||
                    !SearchOwner(built, input) || EventSystem.current?.currentSelectedGameObject != input.gameObject) return;
                var left = items.Where(i => i.go != null && i.go.activeInHierarchy && i.go.transform.IsChildOf(col)).ToList();
                if (left.Count != 1) return;
                var only = left[0];
                if (!SearchRowVisible(only.go)) return;
                int split = only.text.LastIndexOf('\u0001');
                if (split < 0 || !int.TryParse(only.text.Substring(split + 1), out int index) ||
                    built.options.Count(o => o.index == index) != 1) return;
                // Reply closes and redraws the request synchronously. FabricApp may run later on
                // this same key frame; it must not turn the field's Submit into a game pass.
                PopupNavigation.ClaimFrame();
                pickOnly(index);
            });
            MainThread.After(0.05f, () => TryFocusSearch(built, col, input));
            return input;
        }

        internal static bool OwnsSearch(RequestMessage built, RequestMessage current, bool live, bool top, bool eligible) =>
            built != null && ReferenceEquals(built, current) && live && top && eligible;

        bool SearchOwner(RequestMessage built, TMP_InputField input)
        {
            if (input == null || root == null || !root.gameObject.activeInHierarchy ||
                (root.TryGetComponent<CanvasGroup>(out var group) && group.alpha <= .001f)) return false;
            return OwnsSearch(built, session.PendingRequest, session.IsConnected && session.GameOver == null,
                requestOnTop?.Invoke() == true, PopupNavigation.Eligible(input, root) && !HandCard.Held);
        }

        bool SearchRowVisible(GameObject row)
        {
            if (!PopupNavigation.Eligible(row.GetComponent<Selectable>(), root)) return false;
            // The filtered set can be one while its row is still offscreen in a scrolled grid.
            // Do not answer for a clipped tile. Use any visible portion, not a preferred size.
            for (var t = row.transform.parent; t != null && t != root; t = t.parent)
            {
                if (!t.TryGetComponent<RectMask2D>(out var mask) || !mask.isActiveAndEnabled) continue;
                var bounds = RectTransformUtility.CalculateRelativeRectTransformBounds(mask.rectTransform, row.transform);
                var r = mask.rectTransform.rect;
                if (bounds.min.x >= r.xMax || bounds.max.x <= r.xMin ||
                    bounds.min.y >= r.yMax || bounds.max.y <= r.yMin) return false;
            }
            return true;
        }

        bool TryFocusSearch(RequestMessage built, RectTransform col, TMP_InputField input)
        {
            if (!SearchOwner(built, input) || col == null) return false;
            var selected = EventSystem.current?.currentSelectedGameObject;
            // The delayed autofocus must not undo a choice the player already focused in this sheet.
            if (selected != null && selected != input.gameObject && selected.transform.IsChildOf(col)) return false;
            input.ActivateInputField();
            return true;
        }

        /// <summary>What a card option can be found by: name, both faces' types, rules text, keywords.</summary>
        static string CardWords(CardState c)
        {
            if (c == null) return "";
            var parts = new List<string> { c.name, c.typeLine, c.text };
            if (c.keywords != null) parts.AddRange(c.keywords);
            if (c.back != null) parts.AddRange(new[] { c.back.name, c.back.typeLine, c.back.text });
            return string.Join(" ", parts.Where(x => !string.IsNullOrEmpty(x)));
        }

        static readonly Color RowColor = new Color(0.072f, 0.082f, 0.077f, 0.92f);
        static readonly Color PickedColor = new Color(0.08f, 0.3f, 0.21f, 0.95f); // ECLIPSE: jade

        /// <summary>
        /// Options that are cards, shown as cards: one overlapping row (hover lifts a card and previews it) while they
        /// fit, a scrolling grid for big searches. Each card is handed to <paramref name="made"/> for its click.
        /// </summary>
        void CardChoices(RectTransform col, List<RequestOption> options, Action<int, CardWidget, CardState, float> made)
        {
            var cards = options.Select(o => session.FindCard(o.cardId.Value) ?? new CardState { id = o.cardId.Value, name = o.label }).ToList();
            Stage.Cards(root, col, cards, null, (i, w, scale) => made(options[i].index, w, cards[i], scale));
        }

        string OptionLabel(RequestOption o)
        {
            if (o.cardId.HasValue)
            {
                var c = session.FindCard(o.cardId.Value);
                if (c != null && o.kind == "card" && o.label != c.name) return o.label + "  (" + c.name + ")";
                // Forge names the plain spell "Mulldrifter - Creature 2 / 2" next to "Evoke {2}{U}…": say what it does
                // (keeping what another card's way of casting it changes, e.g. Dracogenesis: without paying its cost).
                if (c != null && o.kind == "ability" && StackText.CastLabel(o.label, c.name) is string cast) return cast;
            }
            return o.label;
        }

        void AddHoverInspect(GameObject go, RequestOption o, Func<CardState, bool> allow = null)
        {
            if (!o.cardId.HasValue) return;
            int id = o.cardId.Value;
            Hover.Attach(go, () =>
            {
                var c = session.FindCard(id);
                if (c == null || (allow != null && !allow(c))) return;
                // "Cast Esika" / "The Prismatic Bridge": the option that names the other side previews that side.
                if (c.back != null && Names(o.label, c.back.name) && !Names(o.label, c.name)) c = c.Flipped();
                if (inspectBeside != null) inspectBeside(c, (RectTransform)go.transform);
                else inspect(c);
            }, () => inspect(null));
        }

        static bool Names(string label, string cardName) =>
            !string.IsNullOrEmpty(label) && !string.IsNullOrEmpty(cardName) &&
            label.IndexOf(cardName, StringComparison.OrdinalIgnoreCase) >= 0;


        Button AddFooter(RectTransform col, string label, Action onClick, Func<bool> valid, TMP_InputField watch = null)
        {
            var b = Stage.Primary(Stage.Footer(col), label, () => { if (valid()) onClick(); });
            if (watch != null) watch.onValueChanged.AddListener(_ => b.interactable = valid());
            return b;
        }

        static void AddFooterButton(Transform row, string label, Action onClick) => Stage.Secondary(row, label, onClick);
    }
    // Unity allocates horizontal layout before querying vertical layout. Measure against the
    // allocated row rather than a guessed 620-unit text column; no Update loop or forced rebuild.
    // Measure the actual list, but let long choices scroll rather than growing beyond the view.
    // The existing order scroll viewport still owns the drop marker and edge autoscroll.
    internal sealed class AbilityOrderViewportLayout : LayoutElement
    {
        internal RectTransform Content, Budget, Header, Hint, Footer;
        internal VerticalLayoutGroup Column;
        internal TextMeshProUGUI HintLabel;
        internal string BaseHint, OverflowHint;

        void LateUpdate()
        {
            if (Content == null || HintLabel == null) return;
            // Read the settled, actual rects. Keep the existing hint geometry and
            // scroll ownership; this only updates the copy on overflow transitions.
            float viewport = ((RectTransform)transform).rect.height;
            if (!(viewport > 0)) return;
            string next = Content.rect.height > viewport + 1 ? OverflowHint : BaseHint;
            if (HintLabel.text != next) HintLabel.text = next;
        }

        public override float preferredHeight
        {
            get
            {
                if (Content == null || Budget == null || Column == null || Footer == null) return 0;
                float height = Budget.rect.height;
                float chrome = Column.padding.vertical + Column.spacing * 3 +
                    Preferred(Header) + Preferred(Hint) + Preferred(Footer);
                // The about-card variant is top-docked at .87H. Keep the whole
                // panel above .04H even with a tall header and a full order list.
                // Using the same budget for the centered variant also avoids a
                // height jump when a public source card is shown.
                float room = Mathf.Max(0, height * .83f - chrome);
                return Mathf.Min(Preferred(Content), height * .47f, room);
            }
            set { base.preferredHeight = value; }
        }
        static float Preferred(RectTransform item) =>
            item == null ? 0 : LayoutUtility.GetPreferredHeight(item);
    }

    internal sealed class ModeOptionViewportLayout : LayoutElement
    {
        internal RectTransform Content, Budget;
        public override float preferredHeight
        {
            get
            {
                if (Content == null || Budget == null) return 180;
                return Mathf.Min(LayoutUtility.GetPreferredHeight(Content), Budget.rect.height * 0.46f);
            }
            set { base.preferredHeight = value; }
        }
    }

    internal sealed class ModeOptionRowLayout : LayoutElement
    {
        internal TextMeshProUGUI Label;
        public override float preferredHeight
        {
            get
            {
                if (Label == null) return 60;
                float width = ((RectTransform)transform).rect.width - 79;
                return width > 0 ? Mathf.Max(60, Mathf.Ceil(Label.GetPreferredValues(Label.text, width, 0).y) + 26) : 60;
            }
            set { base.preferredHeight = value; }
        }
    }

}
