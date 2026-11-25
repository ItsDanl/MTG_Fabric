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
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace MTGFabric.UI
{
    /// <summary>
    /// Deck editor: the deck grouped by type (with counts, +/−, make commander), a large preview of the hovered
    /// card, and a Scryfall search to add cards (limited to the commander's colours). "Check with Forge" runs
    /// Forge's own Commander rules (mtgbridge.DeckCheck). Decks are Moxfield-format text files.
    /// </summary>
    public sealed class DeckEditor
    {
        readonly RectTransform root;
        readonly Func<ForgeServerSettings> settings;
        readonly Action onClose;
        DeckModel deck;
        string path;
        RectTransform list, results;
        TMP_InputField nameInput, searchInput;
        TextMeshProUGUI countText, statusText, busyText;
        RectTransform busy, checkSpinner;
        RawImage preview;
        string note; // kept in front of the status (e.g. which card became the commander)

        public DeckEditor(Transform parent, Func<ForgeServerSettings> settings, Action onClose)
        {
            this.settings = settings;
            this.onClose = onClose;
            root = Ui.Stretch(Ui.Panel(parent, "Deck Editor", Theme.Background).rectTransform);
            Build();
            root.gameObject.SetActive(false);
        }

        /// <summary>Shows a deck. <paramref name="check"/>: also run Forge's check once the cards are looked up.</summary>
        public void Open(string file, bool check = false, string note = null)
        {
            path = file;
            this.note = note;
            deck = file != null && File.Exists(file) ? DeckModel.Load(file) : new DeckModel { Name = "New deck" };
            nameInput.text = deck.Name;
            Status("");
            root.gameObject.SetActive(true);
            root.SetAsLastSibling();
            Redraw();
            var names = deck.Commanders.Concat(deck.Main).Select(e => e.Name).ToList();
            // Group by type once Scryfall's card facts are known; the overlay shows only while something is fetched.
            CardData.Instance.Ensure(names, () =>
            {
                busy.gameObject.SetActive(false);
                Redraw();
                Search(); // the commander's colours are known now
                if (check) Check();
            }, (done, total) =>
            {
                busy.gameObject.SetActive(true);
                busyText.text = $"Looking up {total} cards on Scryfall…\n<size=16><color=#8A93A6>{done} / {total}</color></size>";
            });
            Search();
        }

        void Status(string text) =>
            statusText.text = string.IsNullOrEmpty(note) ? text : note + (text.Length > 0 ? "  ·  " + text : "");

        void Build()
        {
            var top = Ui.Panel(root, "Top", Theme.Panel).rectTransform;
            Ui.Anchor(top, 0, 1, 1, 1);
            top.offsetMin = new Vector2(0, -60);
            top.offsetMax = Vector2.zero;
            Ui.HRow(top, 10, 8);
            Ui.Size(Ui.Button(top, "Back", () => { root.gameObject.SetActive(false); onClose(); }, 18), 120);
            nameInput = MenuScreen.Input(top, "Deck name", false);
            Ui.Size(nameInput.GetComponent<RectTransform>(), 320);
            countText = Ui.Text(top, "", 18, Theme.Text, TextAlignmentOptions.MidlineLeft);
            Ui.Size(countText, 260);
            checkSpinner = Ui.Spinner(top, 26);
            checkSpinner.gameObject.SetActive(false);
            statusText = Ui.Text(top, "", 15, Theme.TextDim, TextAlignmentOptions.MidlineLeft);
            Ui.Size(statusText, -1, -1, 1);
            Ui.Size(Ui.Button(top, "Copy text", () => GUIUtility.systemCopyBuffer = deck.ToText(), 16), 120);
            Ui.Size(Ui.Button(top, "Check with Forge", Check, 16), 170);
            var save = Ui.Button(top, "Save", () => Save(), 18);
            save.GetComponent<Image>().color = Theme.Accent;
            Ui.Size(save, 120);

            var left = Ui.Panel(root, "Deck", Theme.Panel).rectTransform;
            Ui.Anchor(left, 0, 0, 0.36f, 1, 6);
            left.offsetMax = new Vector2(-6, -66);
            list = Ui.ScrollList(left, "Cards", out _);
            Ui.Stretch((RectTransform)list.parent, 4, 4, 4, 4);

            var mid = Ui.Rect(root, "Preview");
            Ui.Anchor(mid, 0.36f, 0, 0.56f, 1, 6);
            mid.offsetMax = new Vector2(-6, -66);
            preview = Ui.Rect(mid, "Image").gameObject.AddComponent<RawImage>();
            var fit = preview.gameObject.AddComponent<AspectRatioFitter>();
            fit.aspectMode = AspectRatioFitter.AspectMode.FitInParent;
            fit.aspectRatio = CardWidget.BaseWidth / CardWidget.BaseHeight;
            preview.enabled = false;

            var right = Ui.Panel(root, "Search", Theme.Panel).rectTransform;
            Ui.Anchor(right, 0.56f, 0, 1, 1, 6);
            right.offsetMax = new Vector2(-6, -66);
            var bar = Ui.Rect(right, "Bar");
            Ui.Anchor(bar, 0, 1, 1, 1);
            bar.offsetMin = new Vector2(8, -52);
            bar.offsetMax = new Vector2(-8, -8);
            Ui.HRow(bar, 8, 0);
            searchInput = MenuScreen.Input(bar, "Search cards (name, or Scryfall syntax like t:dragon cmc<=3)", false);
            Ui.Size(searchInput.GetComponent<RectTransform>(), -1, -1, 1);
            searchInput.onSubmit.AddListener(_ => Search());
            Ui.Size(Ui.Button(bar, Icons.Game(Icons.Target) + " Search", Search, 16), 130);
            results = Ui.ScrollList(right, "Results", out _);
            Ui.Stretch((RectTransform)results.parent, 8, 8, 8, 60);
            UnityEngine.Object.DestroyImmediate(results.GetComponent<VerticalLayoutGroup>()); // one layout group per object
            var grid = results.gameObject.AddComponent<GridLayoutGroup>();
            grid.cellSize = new Vector2(CardWidget.BaseWidth * 1.25f + 6, CardWidget.BaseHeight * 1.25f + 6);
            grid.spacing = new Vector2(6, 6);

            // "Working on it" over everything below the top bar (Back stays usable).
            busy = Ui.Panel(root, "Busy", new Color(0.03f, 0.04f, 0.06f, 0.82f)).rectTransform;
            Ui.Stretch(busy, 0, 0, 0, 60);
            var spinner = Ui.Spinner(busy, 64);
            spinner.anchorMin = spinner.anchorMax = new Vector2(0.5f, 0.56f);
            spinner.sizeDelta = new Vector2(64, 64);
            busyText = Ui.Text(busy, "", 22, Theme.Text, TextAlignmentOptions.Top);
            Ui.Anchor(busyText.rectTransform, 0.2f, 0.25f, 0.8f, 0.5f);
            busy.gameObject.SetActive(false);
        }

        void Redraw()
        {
            if (deck == null) return;
            Ui.Clear(list);
            countText.text = $"{Icons.Game(Icons.Cards)} {deck.Total} / 100" + (deck.Commanders.Count == 0 ? "  <color=#F87171>no commander</color>" : "");
            Section("Commander", deck.Commanders, deck.Commanders);
            foreach (var group in deck.Main.GroupBy(e => CardData.Instance.Cached(e.Name)?.MainType() ?? "Cards")
                         .OrderBy(g => TypeOrder(g.Key)))
                Section(group.Key + "  (" + group.Sum(e => e.Count) + ")",
                    group.OrderBy(e => CardData.Instance.Cached(e.Name)?.cmc ?? 0).ThenBy(e => e.Name).ToList(), deck.Main);
        }

        static int TypeOrder(string t) => Array.IndexOf(new[] { "Creature", "Planeswalker", "Battle", "Instant", "Sorcery", "Artifact", "Enchantment", "Land", "Other", "Cards" }, t);

        void Section(string title, List<DeckModel.Entry> entries, List<DeckModel.Entry> owner)
        {
            if (entries.Count == 0) return;
            var header = Ui.Text(list, title, 15, Theme.TextDim);
            Ui.Size(header, -1, 26, -1, 0);
            foreach (var e in entries)
            {
                var entry = e;
                var info = CardData.Instance.Cached(e.Name);
                var row = Ui.Panel(list, "Row " + e.Name, Theme.PanelLight);
                Ui.Size(row, -1, 34, -1, 0);
                Ui.HRow(row.rectTransform, 6, 3);
                var count = Ui.Text(row.transform, e.Count.ToString(), 16, Theme.Text, TextAlignmentOptions.MidlineRight);
                Ui.Size(count, 30);
                var cardName = Ui.Text(row.transform, e.Name, 16, Theme.Text, TextAlignmentOptions.MidlineLeft);
                Ui.Size(cardName, -1, -1, 1);
                var cost = Ui.Text(row.transform, Icons.ManaCost(info?.mana_cost), 15, Theme.Text, TextAlignmentOptions.MidlineRight);
                Ui.Size(cost, 110);
                if (owner == deck.Main && (info == null || (info.type_line ?? "").Contains("Legendary")))
                    Ui.Size(Ui.Button(row.transform, Icons.Game(Icons.Crown, "#E2C275"), () => { deck.MakeCommander(entry); Redraw(); }, 16), 34);
                Ui.Size(Ui.Button(row.transform, "-", () => { deck.Remove(entry, owner); Redraw(); }, 18), 34);
                if (owner == deck.Main)
                    Ui.Size(Ui.Button(row.transform, "+", () => { entry.Count++; Redraw(); }, 18), 34);
                Hover(row.gameObject, e.Name, e.Set);
            }
        }

        void Hover(GameObject go, string cardName, string set)
        {
            var trigger = go.AddComponent<EventTrigger>();
            var enter = new EventTrigger.Entry { eventID = EventTriggerType.PointerEnter };
            enter.callback.AddListener(_ => CardImages.Instance.Get(cardName, set, tex => { preview.texture = tex; preview.enabled = true; }));
            trigger.triggers.Add(enter);
        }

        /// <summary>Searches Scryfall; without text, suggests popular cards in the commander's colours.</summary>
        void Search()
        {
            string text = searchInput.text.Trim();
            var identity = deck.Commanders.SelectMany(c => CardData.Instance.Cached(c.Name)?.color_identity ?? new List<string>()).Distinct().ToList();
            string q = (text.Length == 0 ? "" : text + " ") + "legal:commander" +
                       (deck.Commanders.Count > 0 ? " id<=" + (identity.Count == 0 ? "c" : string.Concat(identity)).ToLowerInvariant() : "");
            CardData.Instance.Search(q, found =>
            {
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
                    Hover(w.gameObject, info.name, info.set);
                }
            });
        }

        /// <summary>Saves to your decks folder (a repo test deck is saved as your own copy).</summary>
        string Save()
        {
            deck.Name = nameInput.text.Trim().Length > 0 ? nameInput.text.Trim() : "New deck";
            string target = DeckLibrary.Save(deck.Name, deck.ToText(), out string error);
            if (target == null) { Status("<color=#F87171>" + error + "</color>"); return null; }
            if (path != null && path != target && Path.GetDirectoryName(path) == Path.GetDirectoryName(target) && File.Exists(path))
                File.Delete(path); // renamed: the old file of this same deck goes
            path = target;
            Status("Saved.");
            return target;
        }

        void Check()
        {
            string file = Save();
            if (file == null) return;
            Status("Forge is checking the deck…");
            checkSpinner.gameObject.SetActive(true);
            var s = settings();
            ForgeTool.Run(s, "mtgbridge.DeckCheck", new[] { s.ForgeGuiDirectory + Path.DirectorySeparatorChar + "res", file }, line => MainThread.Post(() =>
            {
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
            }));
        }
    }
}
