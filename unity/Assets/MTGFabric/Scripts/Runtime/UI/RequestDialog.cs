using System;
using System.Collections.Generic;
using System.Linq;
using MTGFabric.Game;
using MTGFabric.Protocol;
using Newtonsoft.Json.Linq;
using TMPro;
using UnityEngine;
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
        int shownRequestId = -1;

        public RequestDialog(Transform parent, GameSession session, Action<CardState> inspect)
        {
            this.session = session;
            this.inspect = inspect;
            // Dimmed backdrop: blocks clicks on the board while Forge waits for this answer.
            var backdrop = Ui.Panel(parent, "Request Dialog", new Color(0, 0, 0, 0.78f));
            root = Ui.Stretch(backdrop.rectTransform);
            Juice.Appear(root.gameObject);
            root.gameObject.SetActive(false);
        }

        public bool IsOpen => root.gameObject.activeSelf;

        /// <summary>Call whenever the session changed: opens, keeps or closes the dialog.</summary>
        public void Refresh()
        {
            var r = session.PendingRequest;
            if (r == null)
            {
                root.gameObject.SetActive(false);
                shownRequestId = -1;
                return;
            }
            if (r.requestId == shownRequestId) return; // already showing; keep the player's in-progress choices
            shownRequestId = r.requestId;
            Ui.Clear(root);
            root.gameObject.SetActive(true);
            Build(r);
        }

        void Build(RequestMessage r)
        {
            // Centre stage, like the opening-hand decision: the card it is about on the left, the question and the
            // choices in the middle, the answer buttons at the bottom.
            var about = r.cardId.HasValue ? session.FindCard(r.cardId.Value)?.Face() : null;
            if (about != null && !about.faceDown)
            {
                var holder = Ui.Rect(root, "About");
                Ui.Anchor(holder, 0.02f, 0.2f, 0.2f, 0.8f);
                float aboutScale = Mathf.Min(root.rect.height * 0.42f / CardWidget.BaseHeight, 2.6f);
                var w = CardWidget.Create(holder, about, CardHighlight.None, aboutScale, _ => { }, _ => { });
                var wr = (RectTransform)w.transform;
                wr.anchorMin = wr.anchorMax = new Vector2(0.5f, 0.5f);
            }
            var col = Ui.Rect(root, "Column");
            Ui.Anchor(col, about != null ? 0.22f : 0.08f, 0.05f, about != null ? 0.96f : 0.92f, 0.92f);
            Ui.VCol(col, 14, 0).childAlignment = TextAnchor.UpperCenter;

            string title = !string.IsNullOrEmpty(r.title) ? r.title : DefaultTitle(r.kind);
            var titleText = Ui.Text(col, title, 34, Color.white, TextAlignmentOptions.Center);
            titleText.fontStyle = FontStyles.Bold;
            if (Theme.Display != null) titleText.font = Theme.Display;
            titleText.enableAutoSizing = true; // long titles shrink, then wrap
            titleText.fontSizeMin = 22;
            titleText.fontSizeMax = 34;
            titleText.overflowMode = TextOverflowModes.Overflow;
            if (!string.IsNullOrEmpty(r.message) && r.message != r.title)
                Ui.Text(col, Icons.Symbols(r.message), 21, Theme.TextDim, TextAlignmentOptions.Center);

            switch (r.kind)
            {
                case "confirm":
                case "option":
                    BuildOptions(col, r);
                    break;
                case "choose":
                case "chooseEntity":
                case "chooseAbility":
                case "reveal": // Forge shows cards (revealed or looked at); nothing to pick, OK when seen
                    BuildChoose(col, r);
                    break;
                case "order":
                    BuildOrder(col, r);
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
            Ui.Size(Ui.Rect(col, "Space"), -1, -1, -1, 1); // push the answers to the bottom
            var row = Ui.Rect(col, "Options");
            Ui.HRow(row, 16, 4, TextAnchor.MiddleCenter);
            Ui.Size(row, -1, 72);
            foreach (var o in r.options)
            {
                int index = o.index;
                var b = Ui.Button(row, Icons.Symbols(o.label), () => session.Reply(ProtocolParser.ReplyIndex(r.requestId, index)), 22);
                Ui.Size(b, Mathf.Max(220, b.GetComponentInChildren<TextMeshProUGUI>().preferredWidth + 60));
                if (index == r.@default || r.options.Count == 1) Ui.Primary(b); else Theme.Ghost(b);
            }
        }

        // choose / chooseEntity / chooseAbility: toggle rows, Done when min <= picked <= max.
        void BuildChoose(RectTransform col, RequestMessage r)
        {
            var picked = new List<int>();
            // Forge uses -1 for "no limit" (e.g. informational lists: min -1, max -1).
            int min = Math.Max(0, r.min);
            int max = r.max < 0 ? r.options.Count : r.max;
            var hint = Ui.Text(col, "", 17, Theme.TextDim, TextAlignmentOptions.Center);
            Button done = null;
            var rows = new Dictionary<int, Image>();
            var cards = new Dictionary<int, (CardWidget w, CardState c, float scale)>();

            bool infoOnly = r.kind == "reveal" || (r.min < 0 && r.max < 0); // Forge: a list to read, nothing to pick

            void Update()
            {
                hint.text = infoOnly ? "" : min == max ? $"Choose {max}  ·  {picked.Count} chosen" : $"Choose {min} to {max}  ·  {picked.Count} chosen";
                hint.gameObject.SetActive(!infoOnly);
                foreach (var kv in rows) kv.Value.color = picked.Contains(kv.Key) ? PickedColor : RowColor;
                foreach (var kv in cards)
                    kv.Value.w.Bind(kv.Value.c, picked.Contains(kv.Key) ? CardHighlight.Chosen : CardHighlight.None, kv.Value.scale);
                if (done != null) done.interactable = picked.Count >= min && picked.Count <= max;
            }

            void Toggle(int index)
            {
                if (infoOnly) return;
                if (picked.Contains(index)) picked.Remove(index);
                else if (max == 1) { picked.Clear(); picked.Add(index); }
                else if (picked.Count < max) picked.Add(index);
                Update();
            }

            if (r.options.Count > 0 && r.options.All(o => o.cardId.HasValue))
            {
                CardChoices(col, r.options, (index, w, c, scale) =>
                {
                    cards[index] = (w, c, scale);
                    w.SetHandlers(_ => { }, _ => Toggle(index));
                });
                done = AddFooter(col, infoOnly ? "OK" : "Done", () => session.Reply(ProtocolParser.ReplyIndices(r.requestId, picked)), () => true);
                Update();
                return;
            }

            // Text choices: a readable column in the middle, not the full width.
            int side = (int)(root.rect.width * 0.18f);
            col.GetComponent<VerticalLayoutGroup>().padding = new RectOffset(side, side, 0, 0);
            var list = Ui.ScrollList(col, "Choices", out _);
            Ui.Size(list.parent.GetComponent<Image>(), -1, -1, -1, 1);
            list.parent.GetComponent<Image>().color = Color.clear;
            ((VerticalLayoutGroup)list.GetComponent<VerticalLayoutGroup>()).spacing = 6;

            foreach (var o in r.options)
            {
                int index = o.index;
                var row = Ui.Round(Ui.Panel(list, "Option " + index, RowColor));
                Ui.Size(row, -1, 52);
                var t = Ui.Text(row.transform, Icons.Symbols(OptionLabel(o)), 20, Theme.Text, TextAlignmentOptions.MidlineLeft);
                Ui.Stretch(t.rectTransform, 18, 0, 18, 0);
                rows[index] = row;
                Ui.Clickable(row.gameObject, () => Toggle(index));
                AddHoverInspect(row.gameObject, o);
            }

            done = AddFooter(col, infoOnly ? "OK" : "Done", () => session.Reply(ProtocolParser.ReplyIndices(r.requestId, picked)), () => true);
            if (min == 0 && r.kind == "chooseAbility")
                AddFooterButton(done.transform.parent, r.kind == "chooseAbility" ? "Cancel" : "Choose none",
                    () => session.Reply(ProtocolParser.ReplyIndices(r.requestId, new int[0])));
            Update();
        }

        // order: rows with up/down buttons. First = top (as Forge lists it).
        void BuildOrder(RectTransform col, RequestMessage r)
        {
            var order = r.options.Select(o => o.index).ToList();
            Ui.Text(col, "First in the list = first / top.", 15, Theme.TextDim);
            var list = Ui.ScrollList(col, "Order", out _);
            Ui.Size(list.parent.GetComponent<Image>(), -1, -1, -1, 1);

            void Rebuild()
            {
                Ui.Clear(list);
                for (int pos = 0; pos < order.Count; pos++)
                {
                    int p = pos;
                    var o = r.options.First(x => x.index == order[p]);
                    var row = Ui.Panel(list, "Row", RowColor);
                    Ui.Size(row, -1, 40);
                    Ui.HRow(row.rectTransform, 6, 4);
                    var t = Ui.Text(row.transform, (p + 1) + ".  " + OptionLabel(o), 17, Theme.Text, TextAlignmentOptions.MidlineLeft);
                    Ui.Size(t, -1, -1, 1);
                    var up = Ui.Button(row.transform, "Up", () => { Swap(order, p, p - 1); Rebuild(); }, 14);
                    Ui.Size(up, 60);
                    up.interactable = p > 0;
                    var down = Ui.Button(row.transform, "Down", () => { Swap(order, p, p + 1); Rebuild(); }, 14);
                    Ui.Size(down, 60);
                    down.interactable = p < order.Count - 1;
                    AddHoverInspect(row.gameObject, o);
                }
            }
            Rebuild();
            AddFooter(col, "Done", () => session.Reply(ProtocolParser.ReplyIndices(r.requestId, order)), () => true);
        }

        static void Swap(List<int> l, int a, int b)
        {
            if (a < 0 || b < 0 || a >= l.Count || b >= l.Count) return;
            (l[a], l[b]) = (l[b], l[a]);
        }

        // number / text: an input field.
        void BuildInput(RectTransform col, RequestMessage r)
        {
            var go = TMP_DefaultControls.CreateInputField(new TMP_DefaultControls.Resources());
            go.transform.SetParent(col, false);
            Ui.Size(go.GetComponent<RectTransform>(), -1, 44);
            var input = go.GetComponent<TMP_InputField>();
            input.text = r.initial ?? "";
            if (r.kind == "number") input.contentType = TMP_InputField.ContentType.IntegerNumber;
            input.ActivateInputField();
            AddFooter(col, "OK", () => session.Reply(ProtocolParser.ReplyValue(r.requestId, input.text)),
                () => r.kind != "number" || int.TryParse(input.text, out _), input);
        }

        // assignAmount: split an amount between targets (+/-). Forge's server checks the total too.
        void BuildAssignAmount(RectTransform col, RequestMessage r)
        {
            var amounts = new int[r.options.Count];
            var hint = Ui.Text(col, "", 16, Theme.TextDim);
            Button done = null;
            var labels = new List<TextMeshProUGUI>();
            void Update()
            {
                int left = r.amount - amounts.Sum();
                hint.text = $"Assign {r.amount} {r.label}. Remaining: {left}";
                for (int i = 0; i < labels.Count; i++) labels[i].text = amounts[i].ToString();
                if (done != null) done.interactable = left == 0;
            }
            for (int i = 0; i < r.options.Count; i++)
            {
                int k = i;
                var row = Ui.Panel(col, "Row", RowColor);
                Ui.Size(row, -1, 40);
                Ui.HRow(row.rectTransform, 6, 4);
                var t = Ui.Text(row.transform, OptionLabel(r.options[i]), 17, Theme.Text, TextAlignmentOptions.MidlineLeft);
                Ui.Size(t, -1, -1, 1);
                Ui.Size(Ui.Button(row.transform, "-", () => { if (amounts[k] > 0) amounts[k]--; Update(); }), 40);
                var v = Ui.Text(row.transform, "0", 18, Theme.Text, TextAlignmentOptions.Center);
                Ui.Size(v, 40);
                labels.Add(v);
                Ui.Size(Ui.Button(row.transform, "+", () => { if (amounts.Sum() < r.amount) amounts[k]++; Update(); }), 40);
            }
            done = AddFooter(col, "Done", () => session.Reply(ProtocolParser.Reply(r.requestId, new JObject { ["amounts"] = new JArray(amounts) })), () => true);
            Update();
        }

        // arrange (Scry and similar): two named zones; click a card to move it to the end of the other zone.
        void BuildArrange(RectTransform col, RequestMessage r)
        {
            var top = r.options.Select(o => o.index).ToList();
            var bottom = new List<int>();
            if (!r.topOK) { bottom.AddRange(top); top.Clear(); }
            RectTransform topRow = Zone(col, "Top of library"), bottomRow = Zone(col, "Bottom of library");

            void Redraw()
            {
                Ui.Clear(topRow);
                Ui.Clear(bottomRow);
                Fill(topRow, top, bottom, r.bottomOK);
                Fill(bottomRow, bottom, top, r.topOK);
            }

            void Fill(RectTransform row, List<int> from, List<int> to, bool canMove)
            {
                for (int pos = 0; pos < from.Count; pos++)
                {
                    int index = from[pos];
                    var o = r.options.First(x => x.index == index);
                    var card = o.cardId.HasValue ? session.FindCard(o.cardId.Value) : null;
                    if (card == null) card = new CardState { id = o.cardId ?? -1, name = o.label };
                    var w = CardWidget.Create(row, card, CardHighlight.None, 1.4f, _ => { }, _ =>
                    {
                        if (!canMove) return;
                        from.Remove(index);
                        to.Add(index);
                        Redraw();
                    });
                    var badge = Ui.Text(w.transform, (pos + 1).ToString(), 18, Color.white, TextAlignmentOptions.TopLeft, "Position");
                    Ui.Stretch(badge.rectTransform, 4, 0, 0, 2);
                    badge.fontStyle = FontStyles.Bold;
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

        static RectTransform Zone(RectTransform col, string title)
        {
            Ui.Size(Ui.Text(col, title, 16, Theme.TextDim), -1, 24, -1, 0);
            var row = Ui.Round(Ui.Panel(col, title, new Color(1, 1, 1, 0.05f))).rectTransform;
            Ui.Size(row, -1, CardWidget.BaseHeight * 1.4f + 10, -1, 0);
            Ui.HRow(row, 4, 4);
            return row;
        }

        // assignCombatDamage: split the attacker's damage among its blockers (and the defender with trample).
        // The same rules as Forge desktop, which the server checks again: blockers in order unless "ordered" is false,
        // and damage to the defender only once every blocker has lethal damage.
        void BuildCombatDamage(RectTransform col, RequestMessage r)
        {
            var attacker = session.FindCard(r.attackerId);
            var slots = r.targets.Select(t => (id: t.cardId, lethal: t.lethal, label: session.FindCard(t.cardId)?.name ?? "#" + t.cardId)).ToList();
            if (r.defenderId >= 0)
                slots.Add((id: -1, lethal: int.MaxValue, label: r.defenderIsPlayer ? session.FindPlayer(r.defenderId)?.name ?? "Defender" : session.FindCard(r.defenderId)?.name ?? "Defender"));
            var amounts = new int[slots.Count];
            var hint = Ui.Text(col, "", 17, Theme.Text);
            Button done = null;
            var labels = new List<TextMeshProUGUI>();

            bool CanAdd(int k)
            {
                if (amounts.Sum() >= r.damage) return false;
                if (slots[k].id == -1) return Enumerable.Range(0, slots.Count - 1).All(i => amounts[i] >= slots[i].lethal);
                return !r.ordered || Enumerable.Range(0, k).All(i => amounts[i] >= slots[i].lethal);
            }

            void Update()
            {
                hint.text = $"{Icons.Game(Icons.Sword)} {attacker?.name ?? "Attacker"}: {r.damage - amounts.Sum()} of {r.damage} left";
                for (int i = 0; i < slots.Count; i++)
                    labels[i].text = amounts[i] + (slots[i].id != -1 && amounts[i] >= slots[i].lethal ? "  " + Icons.Game(Icons.Skull, "#F87171") : "");
                done.interactable = amounts.Sum() == r.damage;
            }

            for (int i = 0; i < slots.Count; i++)
            {
                int k = i;
                var row = Ui.Panel(col, "Slot " + k, RowColor);
                Ui.Size(row, -1, 44, -1, 0);
                Ui.HRow(row.rectTransform, 6, 4);
                string lethalText = slots[k].id == -1 ? "" : $"  <color=#8A93A6>(lethal {slots[k].lethal})</color>";
                var t = Ui.Text(row.transform, slots[k].label + lethalText, 17, Theme.Text, TextAlignmentOptions.MidlineLeft);
                Ui.Size(t, -1, -1, 1);
                Ui.Size(Ui.Button(row.transform, "-", () => { if (amounts[k] > 0) amounts[k]--; Update(); }), 44);
                var v = Ui.Text(row.transform, "0", 18, Theme.Text, TextAlignmentOptions.Center);
                Ui.Size(v, 70);
                labels.Add(v);
                Ui.Size(Ui.Button(row.transform, "+", () => { if (CanAdd(k)) amounts[k]++; Update(); }), 44);
                if (slots[k].id != -1)
                {
                    var c = session.FindCard(slots[k].id);
                    if (c != null) AddHoverInspect(row.gameObject, new RequestOption { cardId = c.id });
                }
            }

            done = AddFooter(col, "Done", () =>
            {
                var assignments = new JObject();
                for (int i = 0; i < slots.Count; i++) if (amounts[i] > 0) assignments[slots[i].id.ToString()] = amounts[i];
                session.Reply(ProtocolParser.Reply(r.requestId, new JObject { ["assignments"] = assignments }));
            }, () => amounts.Sum() == r.damage);
            AddFooterButton(done.transform.parent, "Assign automatically", () => session.Reply(ProtocolParser.ReplyDefault(r.requestId)));
            Update();
        }

        static readonly Color RowColor = new Color(0.06f, 0.08f, 0.11f, 0.92f);
        static readonly Color PickedColor = new Color(0.36f, 0.27f, 0.1f, 0.95f);

        /// <summary>
        /// Options that are cards, shown as cards: one overlapping row (hover lifts a card and previews it) while they
        /// fit, a scrolling grid for big searches. Each card is handed to <paramref name="made"/> for its click.
        /// </summary>
        void CardChoices(RectTransform col, List<RequestOption> options, Action<int, CardWidget, CardState, float> made)
        {
            float areaH = root.rect.height * 0.5f;
            bool grid = options.Count > 10;
            RectTransform holder;
            float scale;
            if (grid)
            {
                holder = Ui.ScrollList(col, "Cards", out _);
                Ui.Size(holder.parent.GetComponent<Image>(), -1, -1, -1, 1);
                holder.parent.GetComponent<Image>().color = Color.clear;
                Destroy(holder.GetComponent<VerticalLayoutGroup>());
                scale = 1.5f;
                var g = holder.gameObject.AddComponent<GridLayoutGroup>();
                g.cellSize = new Vector2(CardWidget.BaseHeight * scale, CardWidget.BaseHeight * scale);
                g.spacing = new Vector2(-CardWidget.BaseHeight * scale * 0.22f, 6);
                g.childAlignment = TextAnchor.UpperCenter;
            }
            else
            {
                holder = Ui.Rect(col, "Cards");
                Ui.Size(holder, -1, areaH, -1, 1);
                scale = areaH * 0.9f / CardWidget.BaseHeight;
                float cell = CardWidget.BaseHeight * scale, width = root.rect.width * 0.8f;
                float step = Mathf.Min(cell * 0.78f, options.Count > 1 ? (width - cell) / (options.Count - 1) : cell);
                Ui.HRow(holder, step - cell, 0, TextAnchor.MiddleCenter).childForceExpandHeight = false;
            }
            foreach (var o in options)
            {
                var c = session.FindCard(o.cardId.Value) ?? new CardState { id = o.cardId.Value, name = o.label };
                var w = CardWidget.Create(holder, c, CardHighlight.None, scale, _ => { }, _ => { });
                w.gameObject.AddComponent<HoverLift>();
                made(o.index, w, c, scale);
            }
        }

        static void Destroy(UnityEngine.Object o) => UnityEngine.Object.DestroyImmediate(o);

        string OptionLabel(RequestOption o)
        {
            if (o.cardId.HasValue)
            {
                var c = session.FindCard(o.cardId.Value);
                if (c != null && o.kind == "card" && o.label != c.name) return o.label + "  (" + c.name + ")";
            }
            return o.label;
        }

        void AddHoverInspect(GameObject go, RequestOption o)
        {
            if (!o.cardId.HasValue) return;
            int id = o.cardId.Value;
            Hover.Attach(go, () => { var c = session.FindCard(id); if (c != null) inspect(c); }, () => inspect(null));
        }

        Button AddFooter(RectTransform col, string label, Action onClick, Func<bool> valid, TMP_InputField watch = null)
        {
            var row = Ui.Rect(col, "Footer");
            Ui.HRow(row, 16, 4, TextAnchor.MiddleCenter);
            Ui.Size(row, -1, 76, -1, 0); // fixed height: no share of leftover space
            var b = Ui.Primary(Ui.Button(row, label, () => { if (valid()) onClick(); }, 24));
            Ui.Size(b, 280);
            if (watch != null) watch.onValueChanged.AddListener(_ => b.interactable = valid());
            return b;
        }

        static void AddFooterButton(Transform row, string label, Action onClick)
        {
            var b = Ui.Button(row, label, () => onClick(), 20);
            Ui.Size(b, 240);
            Theme.Ghost(b);
            b.transform.SetAsFirstSibling();
        }
    }
}
