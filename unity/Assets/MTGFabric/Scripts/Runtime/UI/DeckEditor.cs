using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using MTGFabric.Cards;
using MTGFabric.Engine;
using MTGFabric.Game;
using MTGFabric.Protocol;
using Newtonsoft.Json.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace MTGFabric.UI
{
    /// <summary>
    /// Deck editor: the deck grouped by type (with counts, +/−, make commander), a large preview of the hovered
    /// card, and a Scryfall search to add cards (limited to the commander's colours). "Validate" runs Forge's own
    /// Commander rules (mtgbridge.DeckCheck): yellow = changes not validated yet, green = Forge accepted this exact
    /// deck, red = Forge found problems. Decks are Moxfield-format text files.
    /// </summary>
    public sealed class DeckEditor
    {
        static readonly Color Yellow = Theme.Hex("#C9A227"), Green = Theme.Hex("#2E8B57"), Red = Theme.Hex("#A33A3A");
        static readonly Color Row = new Color(0.07f, 0.09f, 0.12f, 0.9f), RowHover = new Color(0.14f, 0.16f, 0.2f, 0.95f);

        readonly RectTransform root;
        readonly Func<ForgeServerSettings> settings;
        readonly Action onClose;
        DeckModel deck;
        string path, savedText, baseline, shownQuery; // savedText: the file; baseline: the deck as loaded or saved
        bool checking;
        RectTransform list, results;
        TMP_InputField nameInput, searchInput;
        TextMeshProUGUI countText, statusText, busyText;
        RectTransform busy, checkSpinner;
        Button validate;
        RawImage preview;
        string note; // kept in front of the status (e.g. which card became the commander)

        public DeckEditor(Transform parent, Func<ForgeServerSettings> settings, Action onClose)
        {
            this.settings = settings;
            this.onClose = onClose;
            var bg = Ui.Panel(parent, "Deck Editor", Color.white);
            bg.sprite = Theme.TableSurface();
            root = Ui.Stretch(bg.rectTransform);
            Build();
            root.gameObject.SetActive(false);
        }

        /// <summary>Shows a deck. <paramref name="check"/>: also run Forge's check once the cards are looked up.</summary>
        public void Open(string file, bool check = false, string note = null)
        {
            root.gameObject.SetActive(true);
            root.SetAsLastSibling();
            this.note = note;
            string text = file != null && File.Exists(file) ? Normalize(File.ReadAllText(file)) : null;
            // The same deck, unchanged since it was shown: everything on screen is still right.
            if (file != null && file == path && text == savedText && deck != null && deck.ToText() == baseline)
            {
                Status("");
                UpdateValidate();
                if (check) Validate();
                return;
            }
            path = file;
            deck = text != null ? DeckModel.Load(file) : new DeckModel { Name = "New deck" };
            savedText = text;
            baseline = deck.ToText();
            nameInput.text = deck.Name;
            Status("");
            Ui.Clear(list);
            preview.enabled = false;
            var names = deck.Commanders.Concat(deck.Main).Select(e => e.Name).ToList();
            // Group by type once Scryfall's card facts are known; the overlay shows only while something is fetched.
            CardData.Instance.Ensure(names, () =>
            {
                busy.gameObject.SetActive(false);
                Redraw();
                Search(); // the commander's colours are known now
                if (check) Validate();
            }, (done, total) =>
            {
                busy.gameObject.SetActive(true);
                busyText.text = $"Looking up {total} cards on Scryfall…\n<size=16><color=#8A93A6>{done} / {total}</color></size>";
            });
        }

        static string Normalize(string text) => text.Replace("\r\n", "\n");

        void Status(string text) =>
            statusText.text = string.IsNullOrEmpty(note) ? text : note + (text.Length > 0 ? "  ·  " + text : "");

        void Build()
        {
            var shade = Ui.Panel(root, "Shade", new Color(0, 0, 0, 0.35f), false);
            Ui.Stretch(shade.rectTransform);

            var top = Ui.Panel(root, "Top", new Color(0.02f, 0.03f, 0.04f, 0.8f)).rectTransform;
            Ui.Anchor(top, 0, 1, 1, 1);
            top.offsetMin = new Vector2(0, -68);
            top.offsetMax = Vector2.zero;
            Ui.HRow(top, 12, 12, TextAnchor.MiddleLeft);
            var back = Ui.Button(top, "Back", () => { root.gameObject.SetActive(false); onClose(); }, 18);
            Theme.Ghost(back);
            Ui.Size(back, 110);
            nameInput = MenuScreen.Input(top, "Deck name", false);
            nameInput.textComponent.fontSize = 18;
            nameInput.onValueChanged.AddListener(_ => UpdateValidate());
            Ui.Size(nameInput.GetComponent<RectTransform>(), 320);
            countText = Ui.Text(top, "", 18, Theme.Text, TextAlignmentOptions.MidlineLeft);
            Ui.Size(countText, 230);
            checkSpinner = Ui.Spinner(top, 26);
            checkSpinner.gameObject.SetActive(false);
            statusText = Ui.Text(top, "", 15, Theme.TextDim, TextAlignmentOptions.MidlineLeft);
            Ui.Size(statusText, -1, -1, 1);
            var copy = Ui.Button(top, "Copy text", () => { GUIUtility.systemCopyBuffer = deck.ToText(); Status("Copied."); }, 16);
            Theme.Ghost(copy);
            Ui.Size(copy, 120);
            validate = Ui.Button(top, "Validate", Validate, 18, "Validate");
            Ui.Size(validate, 150);
            var save = Ui.Primary(Ui.Button(top, "Save", () => Save(), 18));
            Ui.Size(save, 120);

            var left = Glass(root, "Deck", 0, 0.36f);
            list = Ui.ScrollList(left, "Cards", out var scroll);
            scroll.scrollSensitivity = 30;
            Ui.Stretch((RectTransform)list.parent, 6, 6, 6, 6);
            list.parent.GetComponent<Image>().color = Color.clear;
            list.GetComponent<VerticalLayoutGroup>().spacing = 3;

            var mid = Ui.Rect(root, "Preview");
            Ui.Anchor(mid, 0.36f, 0, 0.56f, 1, 10);
            mid.offsetMax = new Vector2(-10, -78);
            preview = Ui.Rect(mid, "Image").gameObject.AddComponent<RawImage>();
            var fit = preview.gameObject.AddComponent<AspectRatioFitter>();
            fit.aspectMode = AspectRatioFitter.AspectMode.FitInParent;
            fit.aspectRatio = CardWidget.BaseWidth / CardWidget.BaseHeight;
            preview.raycastTarget = false;
            preview.enabled = false;

            var right = Glass(root, "Search", 0.56f, 1);
            var bar = Ui.Rect(right, "Bar");
            Ui.Anchor(bar, 0, 1, 1, 1);
            bar.offsetMin = new Vector2(10, -56);
            bar.offsetMax = new Vector2(-10, -10);
            Ui.HRow(bar, 8, 0);
            searchInput = MenuScreen.Input(bar, "Search cards (name, or Scryfall syntax like t:dragon cmc<=3)", false);
            searchInput.textComponent.fontSize = 16;
            Ui.Size(searchInput.GetComponent<RectTransform>(), -1, -1, 1);
            searchInput.onSubmit.AddListener(_ => Search());
            var go = Ui.Button(bar, Icons.Game(Icons.Target) + " Search", Search, 16);
            Theme.Ghost(go);
            Ui.Size(go, 130);
            results = Ui.ScrollList(right, "Results", out var rscroll);
            rscroll.scrollSensitivity = 30;
            Ui.Stretch((RectTransform)results.parent, 10, 10, 10, 64);
            results.parent.GetComponent<Image>().color = Color.clear;
            UnityEngine.Object.DestroyImmediate(results.GetComponent<VerticalLayoutGroup>()); // one layout group per object
            var grid = results.gameObject.AddComponent<GridLayoutGroup>();
            grid.cellSize = new Vector2(CardWidget.BaseWidth * 1.25f + 6, CardWidget.BaseHeight * 1.25f + 6);
            grid.spacing = new Vector2(6, 6);

            // "Working on it" over everything below the top bar (Back stays usable).
            busy = Ui.Panel(root, "Busy", new Color(0.03f, 0.04f, 0.06f, 0.82f)).rectTransform;
            Ui.Stretch(busy, 0, 0, 0, 68);
            var spinner = Ui.Spinner(busy, 64);
            spinner.anchorMin = spinner.anchorMax = new Vector2(0.5f, 0.56f);
            spinner.sizeDelta = new Vector2(64, 64);
            busyText = Ui.Text(busy, "", 22, Theme.Text, TextAlignmentOptions.Top);
            Ui.Anchor(busyText.rectTransform, 0.2f, 0.25f, 0.8f, 0.5f);
            busy.gameObject.SetActive(false);
        }

        static RectTransform Glass(RectTransform parent, string name, float x0, float x1)
        {
            var panel = Ui.Round(Ui.Panel(parent, name, new Color(0.03f, 0.04f, 0.06f, 0.72f))).rectTransform;
            Ui.Anchor(panel, x0, 0, x1, 1, 10);
            panel.offsetMax = new Vector2(-10, -78);
            return panel;
        }

        void Redraw()
        {
            if (deck == null) return;
            Ui.Clear(list);
            countText.text = $"{Icons.Game(Icons.Cards)} {deck.Total} / 100" + (deck.Commanders.Count == 0 ? "  <color=#F87171>no commander</color>" : "");
            Section("Commander", deck.Commanders, deck.Commanders);
            foreach (var group in deck.Main.GroupBy(e => CardData.Instance.Cached(e.Name)?.MainType() ?? "Cards")
                         .OrderBy(g => TypeOrder(g.Key)))
                Section(group.Key + "  " + group.Sum(e => e.Count),
                    group.OrderBy(e => CardData.Instance.Cached(e.Name)?.cmc ?? 0).ThenBy(e => e.Name).ToList(), deck.Main);
            UpdateValidate();
        }

        static int TypeOrder(string t) => Array.IndexOf(new[] { "Creature", "Planeswalker", "Battle", "Instant", "Sorcery", "Artifact", "Enchantment", "Land", "Other", "Cards" }, t);

        void Section(string title, List<DeckModel.Entry> entries, List<DeckModel.Entry> owner)
        {
            if (entries.Count == 0) return;
            var header = Ui.Text(list, title.ToUpperInvariant(), 14, Theme.Gold);
            if (Theme.Display != null) header.font = Theme.Display;
            header.characterSpacing = 4;
            Ui.Size(header, -1, 32, -1, 0);
            foreach (var e in entries)
            {
                var entry = e;
                var info = CardData.Instance.Cached(e.Name);
                var row = Ui.Round(Ui.Panel(list, "Row " + e.Name, Row));
                Ui.Size(row, -1, 36, -1, 0);
                Ui.HRow(row.rectTransform, 6, 4);
                row.GetComponent<HorizontalLayoutGroup>().padding = new RectOffset(10, 6, 3, 3);
                var count = Ui.Text(row.transform, e.Count + "×", 16, Theme.TextDim, TextAlignmentOptions.MidlineLeft);
                Ui.Size(count, 30);
                var cardName = Ui.Text(row.transform, e.Name, 16, Theme.Text, TextAlignmentOptions.MidlineLeft);
                cardName.textWrappingMode = TextWrappingModes.NoWrap;
                cardName.overflowMode = TextOverflowModes.Ellipsis;
                Ui.Size(cardName, -1, -1, 1);
                var cost = Ui.Text(row.transform, Icons.ManaCost(info?.mana_cost), 15, Theme.Text, TextAlignmentOptions.MidlineRight);
                Ui.Size(cost, 100);
                if (owner == deck.Main && (info == null || (info.type_line ?? "").Contains("Legendary")))
                    Small(row.transform, Icons.Game(Icons.Crown, "#E2C275"), () => { deck.MakeCommander(entry); Redraw(); });
                Small(row.transform, "−", () => { deck.Remove(entry, owner); Redraw(); });
                if (owner == deck.Main) Small(row.transform, "+", () => { entry.Count++; Redraw(); });
                ShowOnHover(row.gameObject, e.Name, e.Set, row);
            }
        }

        static void Small(Transform row, string label, Action onClick)
        {
            var b = Ui.Button(row, label, () => onClick(), 18);
            Theme.Ghost(b);
            Ui.Size(b, 30);
        }

        /// <summary>The big preview in the middle while the pointer is on a row or a search result.</summary>
        void ShowOnHover(GameObject go, string cardName, string set, Image highlight = null)
        {
            Hover.Attach(go, () =>
            {
                if (highlight != null) highlight.color = RowHover;
                CardImages.Instance.Get(cardName, set, tex => { preview.texture = tex; preview.enabled = true; });
            }, () =>
            {
                if (highlight != null) highlight.color = Row;
                preview.enabled = false;
            });
        }

        /// <summary>Searches Scryfall; without text, suggests popular cards in the commander's colours.</summary>
        void Search()
        {
            string text = searchInput.text.Trim();
            var identity = deck.Commanders.SelectMany(c => CardData.Instance.Cached(c.Name)?.color_identity ?? new List<string>()).Distinct().ToList();
            string q = (text.Length == 0 ? "" : text + " ") + "legal:commander" +
                       (deck.Commanders.Count > 0 ? " id<=" + (identity.Count == 0 ? "c" : string.Concat(identity)).ToLowerInvariant() : "");
            if (q == shownQuery) return; // these results are already on screen
            shownQuery = q;
            CardData.Instance.Search(q, found =>
            {
                if (q != shownQuery) return; // a newer search replaced this one
                Ui.Clear(results);
                foreach (var info in found.Take(60))
                {
                    var card = new CardState { id = -1, name = info.name, setCode = info.set, typeLine = info.type_line, manaCost = info.mana_cost };
                    var c = info;
                    var w = CardWidget.Create(results, card, CardHighlight.None, 1.25f, _ => { }, _ =>
                    {
                        deck.Add(c.name);
                        Redraw();
                        Status("Added " + c.name);
                    });
                    ShowOnHover(w.gameObject, info.name, info.set);
                }
            });
        }

        /// <summary>Saves to your decks folder (a repo test deck is saved as your own copy).</summary>
        string Save()
        {
            deck.Name = nameInput.text.Trim().Length > 0 ? nameInput.text.Trim() : "New deck";
            string text = deck.ToText();
            string target = DeckLibrary.Save(deck.Name, text, out string error);
            if (target == null) { Status("<color=#F87171>" + error + "</color>"); return null; }
            if (path != null && path != target && Path.GetDirectoryName(path) == Path.GetDirectoryName(target) && File.Exists(path))
                File.Delete(path); // renamed: the old file of this same deck goes
            path = target;
            savedText = Normalize(File.ReadAllText(target));
            baseline = deck.ToText();
            Status("Saved.");
            UpdateValidate();
            return target;
        }

        /// <summary>Unsaved edits, or a saved deck Forge hasn't judged in this exact form.</summary>
        bool Changed => deck == null || path == null || deck.ToText() != baseline || nameInput.text.Trim() != deck.Name;

        void UpdateValidate()
        {
            if (validate == null || deck == null) return;
            bool? legal = Changed ? null : DeckLegality.IsLegal(path);
            var img = validate.GetComponent<Image>();
            img.color = checking ? Theme.Steel : legal == true ? Green : legal == false ? Red : Yellow;
            Ui.SetLabel(validate, checking ? "Validating…" : legal == true ? "Valid" : legal == false ? "Not legal" : "Validate");
            validate.interactable = !checking;
        }

        void Validate()
        {
            string file = Save();
            if (file == null) return;
            Status("Forge is validating the deck…");
            checking = true;
            UpdateValidate();
            checkSpinner.gameObject.SetActive(true);
            var s = settings();
            ForgeTool.Run(s, "mtgbridge.DeckCheck", new[] { s.ForgeGuiDirectory + Path.DirectorySeparatorChar + "res", file }, line => MainThread.Post(() =>
            {
                checking = false;
                checkSpinner.gameObject.SetActive(false);
                try
                {
                    var r = JObject.Parse(line ?? "{}");
                    DeckLegality.Record(r); // the play menu offers only decks Forge accepted
                    var problems = r["problems"]?.Select(p => (string)p).ToList() ?? new List<string>();
                    Status((bool?)r["ok"] == true
                        ? "<color=#5CC27A>Forge: legal Commander deck</color>"
                        : "<color=#F87171>" + string.Join(" · ", problems) + "</color>");
                }
                catch (Newtonsoft.Json.JsonException)
                {
                    Status("<color=#F87171>Forge check failed: " + line + "</color>");
                }
                UpdateValidate();
            }));
        }
    }
}
