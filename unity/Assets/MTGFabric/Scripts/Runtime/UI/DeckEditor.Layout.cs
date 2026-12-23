using System;
using System.Collections.Generic;
using System.Linq;
using MTGFabric.Cards;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace MTGFabric.UI
{
    /// <summary>
    /// The editor's one set of controls and where each stands. Two views share them: the table (the deck in carved
    /// lanes by mana value, the card finder in a tray below) and the list (a big finder beside the whole deck as rows).
    /// </summary>
    public sealed partial class DeckEditor
    {
        const string ViewKey = "deckEditorList";
        const float TrayHeight = 280;
        static readonly (string role, string label)[] Roles =
        {
            ("Ramp", "Ramp"), ("Card draw", "Card draw"), ("Removal", "Removal"),
            ("Tokens", "Tokens"), ("Tutor", "Tutors"), ("Protection", "Protection"),
        };

        bool listView;
        float laidWidth, laidHeight;
        bool Wide => laidWidth >= 2300;

        RectTransform side, readerPlace, readerRule, busy, toast;
        RawImage reader;
        TMP_InputField nameInput;
        TextMeshProUGUI countText, ofText, commanderText, toastText, busyText;
        Button verdict, saveButton, importButton, exportButton, viewButton, readerArt;
        TextMeshProUGUI verdictText;
        Image verdictMark;
        RectTransform verdictLine;
        readonly Dictionary<string, (Button button, TextMeshProUGUI count)> roleButtons = new Dictionary<string, (Button, TextMeshProUGUI)>();
        DeckModel.Entry readerEntry;
        int previewGeneration;
        float toastUntil;

        void Build()
        {
            listView = PlayerPrefs.GetInt(ViewKey, 0) == 1;
            BuildTable();
            BuildList();
            side = Flat.Textured(Ui.Panel(root, "Deck column", Flat.PanelColor), Flat.PanelColor).rectTransform;
            finderWall = DeckParts.Wall(root, "Finder wall"); // over the dark column, under the cards
            DeckParts.Shade(finderWall, true);
            BuildFinder();

            nameInput = Flat.Input(root, "Deck name", 60);
            nameInput.name = "Deck name field";
            nameInput.GetComponent<Image>().color = Color.clear;
            Ui.Stretch(nameInput.textViewport, 0, 0, 0, 0);
            if (Theme.Display != null) nameInput.fontAsset = Theme.Display;
            nameInput.textComponent.fontStyle = FontStyles.Bold;
            nameInput.textComponent.color = Flat.Ivory;
            nameInput.onValueChanged.AddListener(_ => UpdateSaved());
            // A name you can click: an ivory line under it while the pointer is there or you type.
            var line = Flat.AcrossBottom(Ui.Panel(nameInput.transform, "Edit line", Flat.Ivory, false), 0, 2).gameObject;
            line.SetActive(false);
            Hover.Attach(nameInput.gameObject, () => line.SetActive(true), () => line.SetActive(nameInput.isFocused));
            nameInput.onSelect.AddListener(_ => line.SetActive(true));
            nameInput.onDeselect.AddListener(_ => line.SetActive(false));

            commanderText = DeckParts.Words(root, "", 24, Flat.Ivory, name: "Commander name");
            reader = DeckParts.CardFace(root, "Reader", 366);
            readerPlace = (RectTransform)reader.transform.parent;
            readerRule = Ui.Rect(root, "Reader separator");
            readerArt = Flat.Quiet(root, "Change art", () => { if (readerEntry != null && !EditorModalOpen) PickArt(readerEntry); }, "Change art");
            Small(readerArt);

            countText = Flat.Title(root, "", 46, TextAlignmentOptions.BottomLeft, "Card count");
            countText.overflowMode = TextOverflowModes.Overflow;
            ofText = DeckParts.Words(root, "of 100", 24, Flat.Dim, TextAlignmentOptions.BottomLeft, name: "Of 100");
            verdict = Ui.Clickable(Ui.Panel(root, "Verdict", new Color(0, 0, 0, 0.001f)).gameObject, ExplainVerdict);
            verdictText = DeckParts.Words(verdict.transform, "", 24, Flat.Jade, TextAlignmentOptions.BottomRight, true, "Words");
            Ui.Stretch(verdictText.rectTransform);
            verdictLine = Flat.AcrossBottom(Ui.Panel(verdict.transform, "Can be clicked", Flat.Problem, false), -4, 2);
            verdictMark = DeckParts.ProblemMark(verdict.transform, 26);
            verdictMark.raycastTarget = false;

            foreach (var (role, label) in Roles)
            {
                string r = role;
                var b = Ui.Button(root, "", () => PickRole(r), 22, "Role " + label);
                b.GetComponent<Image>().sprite = null;
                b.GetComponent<Image>().color = Color.clear;
                b.transition = Selectable.Transition.None;
                var words = b.GetComponentInChildren<TextMeshProUGUI>();
                words.text = label;
                words.fontStyle = FontStyles.Normal;
                words.alignment = TextAlignmentOptions.Left;
                Ui.Stretch(words.rectTransform);
                var count = DeckParts.Words(b.transform, "", 22, Flat.Ivory, TextAlignmentOptions.Right, true, "Count");
                Ui.Stretch(count.rectTransform);
                Hover.Attach(b.gameObject, () => words.color = Flat.Ivory, PaintRoles);
                roleButtons[role] = (b, count);
            }

            importButton = Small(Flat.Quiet(root, "Import", () => { if (!EditorModalOpen) OpenImport(); }, "Import into deck"));
            exportButton = Small(Flat.Quiet(root, "Export", () => { if (!EditorModalOpen) OpenExport(); }, "Export deck"));
            personalEntry = Small(Flat.Quiet(root, "Look", TogglePersonalPage, "Personalize deck"));
            editorBack = Small(Flat.Quiet(root, "Back", () => { if (!EditorModalOpen) TryClose(); }, "Button Back"));
            saveButton = Flat.Main(root, "Save", () => { if (!EditorModalOpen) SaveAndCheck(); }, "Button Save");

            toast = Ui.Panel(root, "Message", Theme.Hex("#0B100E"), false).rectTransform;
            toastText = Ui.Text(toast, "", 22, Flat.Ivory, TextAlignmentOptions.Center, "Words");
            Ui.Stretch(toastText.rectTransform, 20, 8, 20, 8);
            toastText.raycastTarget = false;
            toast.gameObject.SetActive(false);

            busy = Ui.Panel(root, "Busy", new Color(0.03f, 0.04f, 0.035f, 0.86f)).rectTransform;
            Ui.Stretch(busy);
            var spinner = Ui.Spinner(busy, 64);
            Ui.Anchor(spinner, 0.5f, 0.56f, 0.5f, 0.56f);
            spinner.sizeDelta = new Vector2(64, 64);
            busyText = Ui.Text(busy, "", 24, Flat.Ivory, TextAlignmentOptions.Top);
            Ui.Anchor(busyText.rectTransform, 0.2f, 0.25f, 0.8f, 0.5f);
            busy.gameObject.SetActive(false);
            BuildToolbar();
            Arrange();
        }

        int problemShown;

        /// <summary>What the verdict means: one problem card after another, large and with its reason. Without any: Forge's own check.</summary>
        void ExplainVerdict()
        {
            if (EditorModalOpen || checking) return;
            var wrong = ToFix();
            if (wrong.Count == 0) { Validate(); return; }
            var p0 = wrong[problemShown++ % wrong.Count];
            if (p0.Card == null) { Status(Wrong(p0.Reason)); return; }
            var e = deck.Commanders.Concat(deck.Main).FirstOrDefault(c => string.Equals(c.Name, p0.Card, StringComparison.OrdinalIgnoreCase));
            if (e != null) Read(e.Name, e.Printing, e);
            Status(Wrong(CardData.Front(p0.Card) + ": " + p0.Reason));
        }

        /// <summary>What is wrong with the deck. One that still misses cards isn't wrong, only unfinished.</summary>
        List<DeckRules.Problem> ToFix() =>
            problems.Where(p => p.Card != null || deck.Commanders.Count > 0 && (deck.Commanders.Count > 1 || deck.Total > DeckRules.DeckSize))
                .Where(p => p.Card != null || deck.Total >= DeckRules.DeckSize || !p.Reason.StartsWith(deck.Total + " cards")).ToList();

        static Button Small(Button b)
        {
            b.GetComponentInChildren<TextMeshProUGUI>().fontSize = 22;
            return b;
        }

        void ShowListView(bool on)
        {
            if (listView == on) return;
            listView = on;
            PlayerPrefs.SetInt(ViewKey, on ? 1 : 0);
            Arrange();
            Redraw();
        }

        /// <summary>Puts every control in its place for this view and window size.</summary>
        void Arrange()
        {
            ParkToolbar();
            laidWidth = root.rect.width;
            laidHeight = root.rect.height;
            if (laidWidth <= 0) return;
            table.gameObject.SetActive(!listView);
            deckSheet.gameObject.SetActive(listView);
            finderWall.gameObject.SetActive(listView);
            commanderText.gameObject.SetActive(listView);
            readerArt.gameObject.SetActive(listView && readerEntry != null);
            nothingText.color = listView ? DeckParts.Ink : Flat.Ivory;
            CloseFilters();
            Ui.SetLabel(viewButton, listView ? "Table" : "List");
            if (listView) ArrangeList(); else ArrangeTable();
            Ui.Clear(readerRule);
            Flat.Rule(readerRule, readerRule.rect.height / 2, readerRule.rect.width, listView ? ProfileLook.Steel : "jade");
            finderDirty = true;
        }

        void ArrangeTable()
        {
            float w = Wide ? 446 : 384, m = Flat.ScreenEdge, inner = w - m - 24, h = laidHeight;
            Flat.At(side, 0, 0, w, h);
            Flat.At(nameInput, m, 40, inner, 54);
            nameInput.textComponent.enableAutoSizing = true;
            nameInput.textComponent.fontSizeMin = 22;
            nameInput.textComponent.fontSizeMax = Wide ? 36 : 32;
            float card = DeckParts.CardHeight(inner), y = 106 + card;
            Flat.At(readerPlace, m, 106, inner, card);
            Flat.At(readerRule, m, y + 14, inner, inner * 0.08f);
            y += 52;
            PlaceCount(m, y, inner);
            for (int i = 0; i < Roles.Length; i++)
                Flat.At(roleButtons[Roles[i].role].button, m + i % 2 * (inner / 2 + 11), y + 80 + i / 2 * 38, inner / 2 - 11, 34);
            float third = (inner - 24) / 3;
            Flat.At(importButton, m, h - 184, third, 52);
            Flat.At(exportButton, m + third + 12, h - 184, third, 52);
            Flat.At(personalEntry, m + 2 * (third + 12), h - 184, third, 52);
            Flat.At(editorBack, m, h - Flat.ScreenEdge - 72, third, 72);
            Flat.At(saveButton, m + third + 12, h - Flat.ScreenEdge - 72, inner - third - 12, 72);
            Flat.At(table, w, 0, laidWidth - w, h);
            Flat.At(plate, 0, 0, laidWidth - w, h - TrayHeight);
            Flat.At(tray, 0, h - TrayHeight, laidWidth - w, TrayHeight);
            LayLanes();
            Welcome(plate, 640, 250);
            ArrangeFinderInTray(w);
            toastAt = new Vector2(w + (laidWidth - w) / 2, h - TrayHeight - 24);
        }

        void PlaceCount(float x, float y, float width)
        {
            Flat.At(countText, x, y, 160, 52);
            Flat.At(ofText, x + 80, y, 90, 45);
            Flat.At(verdict, x + 160, y, width - 160, 45);
        }

        Vector2 toastAt;

        /// <summary>A short message over the table: gone after a moment, a problem stays a little longer.</summary>
        void Status(string text)
        {
            string words = string.IsNullOrEmpty(note) ? text : note + (string.IsNullOrEmpty(text) ? "" : "  " + text);
            note = null;
            if (string.IsNullOrEmpty(words)) { toastUntil = 0; return; }
            bool wrong = words.Contains("<color=");
            toastText.text = words;
            float width = Mathf.Min(laidWidth * 0.5f, toastText.GetPreferredValues(words, 4000, 0).x + 44);
            toast.anchorMin = toast.anchorMax = new Vector2(0, 1);
            toast.pivot = new Vector2(0.5f, 0);
            toast.sizeDelta = new Vector2(width, toastText.GetPreferredValues(words, width - 40, 0).y + 18);
            toast.anchoredPosition = new Vector2(toastAt.x, -toastAt.y);
            toast.gameObject.SetActive(true);
            toast.SetAsLastSibling();
            toastUntil = Anim.Now + (wrong ? 9 : 3.5f);
        }

        static string Wrong(string text) => "<color=#FF9A8F>" + text + "</color>";

        void TickLayout()
        {
            if (toast.gameObject.activeSelf && Anim.Now > toastUntil) toast.gameObject.SetActive(false);
            if (!Mathf.Approximately(laidWidth, root.rect.width) || !Mathf.Approximately(laidHeight, root.rect.height))
            {
                Arrange();
                Redraw();
            }
        }

        // ---- the reader: the card under the pointer, large ----

        /// <summary>Shows a card large. It stays until you point at another, so you can go on to its buttons.</summary>
        void Read(string cardName, string printing, DeckModel.Entry entry)
        {
            int mine = ++previewGeneration;
            readerEntry = entry;
            readerArt.gameObject.SetActive(listView && entry != null);
            Standin.Load(reader, Standin.Kind.Card, cardName, printing, () => root != null && mine == previewGeneration);
        }

        void ReadCommander()
        {
            var e = deck.Commanders.FirstOrDefault() ?? deck.Main.FirstOrDefault();
            if (e != null) { Read(e.Name, e.Printing, e); return; }
            previewGeneration++;
            readerEntry = null;
            readerArt.gameObject.SetActive(false);
            reader.enabled = false;
            Standin.Behind(reader, Standin.Kind.Card).Missing("No commander"); // a card lies face down until you choose one
        }

        // ---- count, verdict and roles ----

        IEnumerable<string> ProblemsOf(string cardName) =>
            problems.Where(p => p.Card != null && string.Equals(p.Card, cardName, StringComparison.OrdinalIgnoreCase)).Select(p => p.Reason);

        string ProblemTip(string cardName)
        {
            var reasons = ProblemsOf(cardName).ToList();
            return reasons.Count == 0 ? null : string.Join("\n", reasons);
        }

        /// <summary>After any change: the live check, the counts and what they mean. DeckRules is quick enough for every click.</summary>
        void UpdateTotals()
        {
            var index = CardIndexFile.Current;
            problems = index == null ? new List<DeckRules.Problem>() : DeckRules.Check(deck, index.Find, c => index.IsLegal(c, "Commander"));
            countText.text = deck.Total.ToString();
            countText.color = deck.Total > DeckRules.DeckSize ? Flat.Problem : Flat.Ivory;
            ofText.rectTransform.anchoredPosition = new Vector2(countText.rectTransform.anchoredPosition.x + countText.GetPreferredValues(countText.text).x + 12,
                ofText.rectTransform.anchoredPosition.y);
            commanderText.text = string.Join(" and ", deck.Commanders.Select(e => CardData.Front(e.Name)));
            var functions = DeckStats.Of(deck.Commanders.Concat(deck.Main).SelectMany(e => Enumerable.Repeat(e.Name, e.Count)),
                CardData.Instance.Cached).functions;
            foreach (var kv in roleButtons) kv.Value.count.text = functions.Where(f => f.name == kv.Key).Select(f => f.count).FirstOrDefault().ToString();
            welcome.gameObject.SetActive(deck.Total == 0);
            UpdateSaved();
        }

        void UpdateSaved()
        {
            if (deck == null || saveButton == null) return;
            Flat.SetUsable(saveButton, Unsaved || path == null && deck.Total > 0);
            var toFix = ToFix();
            bool? legal = Changed ? null : DeckLegality.IsLegal(path);
            int missing = DeckRules.DeckSize - deck.Total;
            bool red = false;
            string words, tip = null;
            if (checking) words = "Checking";
            else if (deck.Total == 0) words = ""; // the card beside it already says that there is no commander
            else if (deck.Commanders.Count == 0) { words = "No commander"; red = true; }
            else if (toFix.Any(p => p.Card != null) || missing >= 0 && toFix.Count > 0 || legal == false && missing == 0)
            {
                red = true;
                int n = Math.Max(1, toFix.Count);
                words = n == 1 ? "1 problem" : n + " problems";
                tip = toFix.Count > 0 ? string.Join("\n", toFix.Take(12).Select(p => (p.Card == null ? "" : "<b>" + p.Card + "</b>\n") + p.Reason))
                    : string.Join("\n", DeckLegality.Problems(path));
            }
            else if (missing > 0) words = "Add " + missing;
            else if (missing < 0) words = "Remove " + -missing;
            else words = legal == true ? "Legal" : "Ready";
            verdictText.text = words;
            verdictText.color = red || missing < 0 ? Flat.Problem : Flat.Jade;
            verdictLine.gameObject.SetActive(red);
            verdictMark.gameObject.SetActive(red);
            if (red)
            {
                var rt = verdictMark.rectTransform;
                rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(1, 0);
                float underlined = verdictText.GetPreferredValues(words).x;
                verdictLine.anchorMin = new Vector2(1, 0);
                verdictLine.offsetMin = new Vector2(-underlined, verdictLine.offsetMin.y);
                rt.sizeDelta = new Vector2(26, 26);
                rt.anchoredPosition = new Vector2(-verdictText.GetPreferredValues(words).x - 8, 3);
            }
            Tooltip.Attach(verdict.GetComponent<Image>(), tip ?? "");
        }

        /// <summary>A role is a question to the whole game: "show me more ramp". Your deck's other cards step back meanwhile.</summary>
        void PickRole(string name)
        {
            role = role == name ? null : name;
            if (role != null && searchInput.text.Length > 0) searchInput.SetTextWithoutNotify("");
            PaintRoles();
            PaintRoleInDeck();
            Search();
        }

        void PaintRoles()
        {
            foreach (var kv in roleButtons)
            {
                bool on = kv.Key == role;
                kv.Value.button.GetComponentInChildren<TextMeshProUGUI>().color = on ? Flat.Ivory : Flat.Dim;
                var line = kv.Value.button.transform.Find("On");
                if (line == null && on) line = Flat.AcrossBottom(Ui.Panel(kv.Value.button.transform, "On", Flat.Ivory, false), 0, 2);
                if (line != null) line.gameObject.SetActive(on);
            }
        }

        bool InRole(string cardName) => role == null || DeckStats.FunctionsOf(CardData.Instance.Cached(cardName)).Contains(role);

        // ---- the tools on the card or row under the pointer ----

        RectTransform toolbar;
        Button artButton, crownButton, minusButton, plusButton;
        TextMeshProUGUI toolCount;

        void BuildToolbar()
        {
            toolbar = Ui.Panel(root, "Card tools", DeckParts.Well).rectTransform;
            Button Tool(string label, string tip, string name)
            {
                var b = Flat.Quiet(toolbar, label, null, name);
                var text = b.GetComponentInChildren<TextMeshProUGUI>();
                text.overflowMode = TextOverflowModes.Overflow;
                text.textWrappingMode = TextWrappingModes.NoWrap;
                if (tip != null) Tooltip.Attach(b.GetComponent<Image>(), tip);
                return b;
            }
            artButton = Tool(Icons.Game(Icons.Book), "Change art", "Art");
            crownButton = Tool(Icons.Game(Icons.Crown), "Make commander", "Commander");
            minusButton = Tool("−", null, "Minus");
            toolCount = DeckParts.Words(toolbar, "", 20, Flat.Ivory, TextAlignmentOptions.Center, true, "Count");
            plusButton = Tool("+", null, "Plus");
            toolbar.gameObject.SetActive(false);
        }

        Vector2 toolSize, toolCorner;

        /// <summary>
        /// Puts the shared tools on a card or a row, <paramref name="corner"/> from its top right. A tool is as wide as
        /// <paramref name="size"/> says, or narrower when the host has no room for all of them.
        /// </summary>
        void ShowTools(Transform host, DeckModel.Entry e, Vector2 size, Vector2 corner)
        {
            const float gap = 4;
            toolSize = size;
            toolCorner = corner;
            var info = CardData.Instance.Cached(e.Name);
            bool commander = deck.Commanders.Contains(e);
            crownButton.gameObject.SetActive(commander || info == null || (CardIndexFile.Current?.Find(e.Name)?.CanBeCommander
                ?? (info.type_line ?? "").Contains("Legendary")) || (info.type_line ?? "").Contains("Background"));
            Tooltip.Attach(crownButton.GetComponent<Image>(), commander ? "Move to the deck" : "Make commander");
            plusButton.gameObject.SetActive(!commander);
            toolCount.gameObject.SetActive(e.Count > 1);
            toolCount.text = e.Count.ToString();
            toolbar.SetParent(host, false);
            toolbar.gameObject.SetActive(true);
            toolbar.SetAsLastSibling();
            int shown = toolbar.Cast<Transform>().Count(t => t.gameObject.activeSelf);
            float x = 0, w = Mathf.Min(size.x, (((RectTransform)host).rect.width - 2 * corner.x + gap) / shown - gap);
            foreach (Transform t in toolbar)
            {
                if (!t.gameObject.activeSelf) continue;
                Flat.At(t, x, 0, w, size.y);
                var label = t.GetComponent<Button>() != null ? t.GetComponentInChildren<TextMeshProUGUI>() : null;
                if (label != null) label.fontSize = Mathf.Min(w, size.y) * (t == minusButton.transform || t == plusButton.transform ? 0.85f : 0.55f);
                x += w + gap;
            }
            toolbar.anchorMin = toolbar.anchorMax = toolbar.pivot = Vector2.one;
            toolbar.sizeDelta = new Vector2(x - gap, size.y);
            toolbar.anchoredPosition = -corner;
            void Bind(Button b, Action action)
            {
                b.onClick.RemoveAllListeners();
                b.onClick.AddListener(() => { if (!EditorModalOpen) action(); });
            }
            Bind(artButton, () => PickArt(e));
            Bind(crownButton, () => ToggleCommander(e));
            Bind(minusButton, () => Minus(e));
            Bind(plusButton, () => { e.Count++; Changed1(e); });
        }

        /// <summary>Takes the tools off their card before it is destroyed.</summary>
        void ParkToolbar()
        {
            if (toolbar == null) return;
            toolbar.SetParent(root, false);
            toolbar.gameObject.SetActive(false);
        }

        void ToggleCommander(DeckModel.Entry e)
        {
            ParkToolbar();
            if (deck.Commanders.Remove(e)) deck.Main.Add(e);
            else deck.MakeCommander(e);
            Redraw();
            Search(); // the colours you may use changed
        }

        void Minus(DeckModel.Entry e)
        {
            deck.Remove(e, deck.Commanders.Contains(e) ? deck.Commanders : deck.Main);
            if (e.Count > 0) { Changed1(e); return; }
            bool commander = !deck.Main.Contains(e) && deck.Commanders.Count == 0;
            ParkToolbar();
            Redraw();
            if (commander) Search();
        }

        /// <summary>One card has another number of copies; everything stays where it is.</summary>
        void Changed1(DeckModel.Entry e)
        {
            toolCount.text = e.Count.ToString();
            UpdateTotals();
            if (listView) RefreshRow(e); else RefreshLanes();
            if (hoveredEntry == e && toolbar.gameObject.activeSelf) ShowTools(toolbar.parent, e, toolSize, toolCorner);
            finder.RefreshTicks();
        }

        void Redraw()
        {
            if (deck == null || laidWidth <= 0) return;
            UpdateTotals();
            if (listView) DrawList(); else DrawLanes();
            finder.RefreshTicks();
        }

        void PaintRoleInDeck()
        {
            if (listView) DrawList(); else RefreshLanes();
        }

        static IEnumerable<DeckModel.Entry> Sorted(IEnumerable<DeckModel.Entry> entries) =>
            entries.OrderBy(e => CardData.Instance.Cached(e.Name)?.cmc ?? 0).ThenBy(e => e.Name, StringComparer.OrdinalIgnoreCase);

        static bool IsLand(DeckModel.Entry e) => CardData.Instance.Cached(e.Name)?.MainType() == "Land";

        static int TypeOrder(string t) => Array.IndexOf(new[] { "Creature", "Planeswalker", "Battle", "Instant", "Sorcery", "Artifact", "Enchantment", "Land", "Other", "Cards" }, t);

        /// <summary>Art was picked somewhere: this deck's cards show it at once.</summary>
        void RefreshPrinting(string name)
        {
            if (root == null || !root.gameObject.activeSelf || deck == null) return;
            bool Same(string n) => string.Equals(CardData.Front(n), CardData.Front(name), StringComparison.OrdinalIgnoreCase);
            foreach (var kv in cards) if (Same(kv.Key.Name)) kv.Value.Show(kv.Key.Printing);
            finder.RefreshPrinting(Same);
            if (listView) DrawList();
            if (readerEntry != null && Same(readerEntry.Name)) Read(readerEntry.Name, readerEntry.Printing, readerEntry);
        }
    }
}
