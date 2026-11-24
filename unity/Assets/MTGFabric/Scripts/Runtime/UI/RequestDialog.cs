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
            var backdrop = Ui.Panel(parent, "Request Dialog", new Color(0, 0, 0, 0.55f));
            root = Ui.Stretch(backdrop.rectTransform);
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
            var box = Ui.Panel(root, "Box", Theme.Panel);
            box.rectTransform.anchorMin = new Vector2(0.3f, 0.15f);
            box.rectTransform.anchorMax = new Vector2(0.7f, 0.85f);
            box.rectTransform.offsetMin = box.rectTransform.offsetMax = Vector2.zero;
            var col = box.rectTransform;
            Ui.VCol(col, 8, 16);

            string title = !string.IsNullOrEmpty(r.title) ? r.title : DefaultTitle(r.kind);
            var titleText = Ui.Text(col, title, 24, Theme.Text);
            titleText.fontStyle = FontStyles.Bold;
            if (!string.IsNullOrEmpty(r.message) && r.message != r.title)
                Ui.Text(col, r.message, 18, Theme.TextDim);
            if (r.cardId.HasValue)
            {
                var c = session.FindCard(r.cardId.Value);
                if (c != null) { Ui.Text(col, "About: " + c.name, 16, Theme.Accent); inspect(c); }
            }

            switch (r.kind)
            {
                case "confirm":
                case "option":
                    BuildOptions(col, r);
                    break;
                case "choose":
                case "chooseEntity":
                case "chooseAbility":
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
                default: return "Choose";
            }
        }

        // confirm / option: one button per option.
        void BuildOptions(RectTransform col, RequestMessage r)
        {
            var row = Ui.Rect(col, "Options");
            Ui.HRow(row, 10, 4, TextAnchor.MiddleCenter, true);
            Ui.Size(row, -1, 56);
            foreach (var o in r.options)
            {
                int index = o.index;
                var b = Ui.Button(row, o.label, () => session.Reply(ProtocolParser.ReplyIndex(r.requestId, index)), 18);
                if (index == r.@default) b.GetComponent<Image>().color = Theme.PanelActive;
            }
        }

        // choose / chooseEntity / chooseAbility: toggle rows, Done when min <= picked <= max.
        void BuildChoose(RectTransform col, RequestMessage r)
        {
            var picked = new List<int>();
            // Forge uses -1 for "no limit" (e.g. informational lists: min -1, max -1).
            int min = Math.Max(0, r.min);
            int max = r.max < 0 ? r.options.Count : r.max;
            var hint = Ui.Text(col, "", 15, Theme.TextDim);
            var list = Ui.ScrollList(col, "Choices", out _);
            Ui.Size(list.parent.GetComponent<Image>(), -1, -1, -1, 1);
            Button done = null;
            var rows = new Dictionary<int, Image>();

            void Update()
            {
                hint.text = min == max ? $"Pick {max}. Selected {picked.Count}." : $"Pick {min} to {max}. Selected {picked.Count}.";
                foreach (var kv in rows) kv.Value.color = picked.Contains(kv.Key) ? Theme.PanelActive : Theme.PanelLight;
                if (done != null) done.interactable = picked.Count >= min && picked.Count <= max;
            }

            foreach (var o in r.options)
            {
                int index = o.index;
                var row = Ui.Panel(list, "Option " + index, Theme.PanelLight);
                Ui.Size(row, -1, 40);
                var t = Ui.Text(row.transform, OptionLabel(o), 17, Theme.Text, TextAlignmentOptions.MidlineLeft);
                Ui.Stretch(t.rectTransform, 10, 0, 10, 0);
                rows[index] = row;
                Ui.Clickable(row.gameObject, () =>
                {
                    if (picked.Contains(index)) picked.Remove(index);
                    else if (max == 1) { picked.Clear(); picked.Add(index); }
                    else if (picked.Count < max) picked.Add(index);
                    Update();
                });
                AddHoverInspect(row.gameObject, o);
            }

            done = AddFooter(col, "Done", () => session.Reply(ProtocolParser.ReplyIndices(r.requestId, picked)), () => true);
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
                    var row = Ui.Panel(list, "Row", Theme.PanelLight);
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
                var row = Ui.Panel(col, "Row", Theme.PanelLight);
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

        // assignCombatDamage: the full damage-assignment UI (with lethal-damage ordering rules) is a Phase 2 task.
        // For now the player explicitly accepts Forge's standard assignment (lethal damage to each blocker in order).
        void BuildCombatDamage(RectTransform col, RequestMessage r)
        {
            var attacker = session.FindCard(r.attackerId);
            string blockers = string.Join(", ", r.blockerIds.Select(id => session.FindCard(id)?.name ?? ("#" + id)));
            Ui.Text(col, $"{attacker?.name ?? "Attacker"} deals {r.damage} damage. Blocked by: {blockers}.", 17, Theme.Text);
            Ui.Text(col, "Forge will assign lethal damage to each blocker in order, and any rest to the last one " +
                         "(or the player, if allowed). Choosing your own split comes in a later version.", 15, Theme.TextDim);
            AddFooter(col, "Assign automatically", () => session.Reply(ProtocolParser.ReplyDefault(r.requestId)), () => true);
        }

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
            var trigger = go.AddComponent<UnityEngine.EventSystems.EventTrigger>();
            var entry = new UnityEngine.EventSystems.EventTrigger.Entry { eventID = UnityEngine.EventSystems.EventTriggerType.PointerEnter };
            int id = o.cardId.Value;
            entry.callback.AddListener(_ => { var c = session.FindCard(id); if (c != null) inspect(c); });
            trigger.triggers.Add(entry);
        }

        Button AddFooter(RectTransform col, string label, Action onClick, Func<bool> valid, TMP_InputField watch = null)
        {
            var row = Ui.Rect(col, "Footer");
            Ui.HRow(row, 10, 4, TextAnchor.MiddleRight);
            Ui.Size(row, -1, 52, -1, 0); // fixed height: no share of leftover space
            var b = Ui.Button(row, label, () => { if (valid()) onClick(); }, 18);
            Ui.Size(b, 220);
            b.GetComponent<Image>().color = Theme.Accent;
            if (watch != null) watch.onValueChanged.AddListener(_ => b.interactable = valid());
            return b;
        }

        static void AddFooterButton(Transform row, string label, Action onClick)
        {
            var b = Ui.Button(row, label, () => onClick(), 18);
            Ui.Size(b, 180);
            b.transform.SetAsFirstSibling();
        }
    }
}
