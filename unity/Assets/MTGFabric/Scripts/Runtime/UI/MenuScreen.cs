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
    /// Start screen: pick your deck, 1–3 AI opponents and their decks, or import a deck pasted from Moxfield.
    /// Forge validates the decks when the game starts and reports unknown cards in the game.
    /// </summary>
    public sealed class MenuScreen
    {
        readonly RectTransform root;
        readonly string repoRoot;
        readonly Action<List<string>> onStart;
        List<string> decks = new List<string>();
        string myDeck;
        readonly List<string> aiDecks = new List<string>();
        RectTransform deckList, opponents;
        TMP_InputField importName, importText;
        TextMeshProUGUI importStatus;

        public MenuScreen(Transform canvas, string repoRoot, Action<List<string>> onStart)
        {
            this.repoRoot = repoRoot;
            this.onStart = onStart;
            root = Ui.Stretch(Ui.Panel(canvas, "Menu", Theme.Background).rectTransform);
            Build();
        }

        public void Show()
        {
            root.gameObject.SetActive(true);
            root.SetAsLastSibling();
            Reload();
        }

        public void Hide() => root.gameObject.SetActive(false);

        void Build()
        {
            var title = Ui.Text(root, "MTG Fabric", 48, Theme.Text, TextAlignmentOptions.Center);
            Ui.Anchor(title.rectTransform, 0, 0.88f, 1, 0.98f);
            title.fontStyle = FontStyles.Bold;

            var yourDeck = Column("Your deck", 0.04f, 0.36f);
            deckList = Ui.ScrollList(yourDeck, "Decks", out _);
            Ui.Stretch((RectTransform)deckList.parent, 8, 8, 8, 44);

            var opp = Column("AI opponents", 0.38f, 0.62f);
            var counts = Ui.Rect(opp, "Count");
            Ui.Anchor(counts, 0, 1, 1, 1);
            counts.offsetMin = new Vector2(8, -96);
            counts.offsetMax = new Vector2(-8, -48);
            Ui.HRow(counts, 8, 0, TextAnchor.MiddleLeft, true);
            for (int n = 1; n <= 3; n++)
            {
                int count = n;
                Ui.Button(counts, n + (n == 1 ? " opponent" : " opponents"), () => SetOpponents(count), 16);
            }
            opponents = Ui.Rect(opp, "Opponent decks");
            Ui.Stretch(opponents, 8, 8, 8, 104);
            Ui.VCol(opponents, 8, 0);
            var hint = Ui.Text(opp, "Click an opponent's deck to change it.", 14, Theme.TextDim, TextAlignmentOptions.BottomLeft);
            Ui.Stretch(hint.rectTransform, 10, 8, 10, 0);
            hint.rectTransform.anchorMax = new Vector2(1, 0.1f);

            var import = Column("Import from Moxfield", 0.64f, 0.96f);
            var col = Ui.Rect(import, "Fields");
            Ui.Stretch(col, 8, 8, 8, 44);
            Ui.VCol(col, 6, 0);
            Ui.Size(Ui.Text(col, "In Moxfield: Export → \"Export for MTG Arena\", copy, paste below.", 14, Theme.TextDim), -1, 40);
            importName = Input(col, "Deck name", false);
            Ui.Size(importName.GetComponent<RectTransform>(), -1, 40);
            importText = Input(col, "Paste the deck list here", true);
            Ui.Size(importText.GetComponent<RectTransform>(), -1, -1, -1, 1);
            var save = Ui.Button(col, "Save deck", SaveImport, 18);
            Ui.Size(save, -1, 44, -1, 0);
            importStatus = Ui.Text(col, "", 14, Theme.TextDim);
            Ui.Size(importStatus, -1, 40, -1, 0);

            var start = Ui.Button(root, "Start game", Start, 24, "Start game");
            start.GetComponent<Image>().color = Theme.Accent;
            Ui.Anchor((RectTransform)start.transform, 0.4f, 0.03f, 0.6f, 0.1f);
        }

        RectTransform Column(string title, float x0, float x1)
        {
            var panel = Ui.Panel(root, title, Theme.Panel).rectTransform;
            Ui.Anchor(panel, x0, 0.13f, x1, 0.86f);
            var t = Ui.Text(panel, title, 20, Theme.Text);
            t.rectTransform.anchorMin = new Vector2(0, 1);
            t.rectTransform.anchorMax = new Vector2(1, 1);
            t.rectTransform.offsetMin = new Vector2(12, -40);
            t.rectTransform.offsetMax = new Vector2(-12, -8);
            t.fontStyle = FontStyles.Bold;
            return panel;
        }

        static TMP_InputField Input(Transform parent, string placeholder, bool multiline)
        {
            var go = TMP_DefaultControls.CreateInputField(new TMP_DefaultControls.Resources());
            go.transform.SetParent(parent, false);
            var input = go.GetComponent<TMP_InputField>();
            input.lineType = multiline ? TMP_InputField.LineType.MultiLineNewline : TMP_InputField.LineType.SingleLine;
            input.textComponent.alignment = multiline ? TextAlignmentOptions.TopLeft : TextAlignmentOptions.MidlineLeft;
            input.textComponent.fontSize = 14;
            var ph = (TextMeshProUGUI)input.placeholder;
            ph.text = placeholder;
            ph.fontSize = 14;
            ph.alignment = input.textComponent.alignment;
            return input;
        }

        void Reload()
        {
            decks = DeckLibrary.List(repoRoot);
            if (myDeck == null || !decks.Contains(myDeck)) myDeck = decks.FirstOrDefault();
            if (aiDecks.Count == 0) SetOpponents(1);
            for (int i = 0; i < aiDecks.Count; i++) if (!decks.Contains(aiDecks[i])) aiDecks[i] = Pick(i + 1);
            Redraw();
        }

        string Pick(int offset) => decks.Count == 0 ? null : decks[(decks.IndexOf(myDeck) + offset + decks.Count) % decks.Count];

        void SetOpponents(int n)
        {
            while (aiDecks.Count > n) aiDecks.RemoveAt(aiDecks.Count - 1);
            while (aiDecks.Count < n) aiDecks.Add(Pick(aiDecks.Count + 1));
            Redraw();
        }

        void Redraw()
        {
            if (deckList == null) return;
            Ui.Clear(deckList);
            foreach (string d in decks)
            {
                string deck = d;
                var row = Ui.Panel(deckList, "Deck " + DeckLibrary.DisplayName(d), d == myDeck ? Theme.PanelActive : Theme.PanelLight);
                Ui.Size(row, -1, 40);
                var t = Ui.Text(row.transform, DeckLibrary.DisplayName(d), 17, d == myDeck ? Color.white : Theme.Text, TextAlignmentOptions.MidlineLeft);
                Ui.Stretch(t.rectTransform, 10, 0, 10, 0);
                Ui.Clickable(row.gameObject, () => { myDeck = deck; Redraw(); });
            }
            Ui.Clear(opponents);
            for (int i = 0; i < aiDecks.Count; i++)
            {
                int index = i;
                var b = Ui.Button(opponents, "AI " + (i + 1) + ":  " + DeckLibrary.DisplayName(aiDecks[i] ?? "-"), () =>
                {
                    aiDecks[index] = decks[(decks.IndexOf(aiDecks[index]) + 1) % decks.Count];
                    Redraw();
                }, 17);
                Ui.Size(b, -1, 48);
            }
        }

        void SaveImport()
        {
            string path = DeckLibrary.Save(importName.text, importText.text, out string error);
            if (path == null) { importStatus.text = "<color=#F87171>" + error + "</color>"; return; }
            importStatus.text = "Saved. Forge checks every card when the game starts.";
            myDeck = path;
            importText.text = "";
            Reload();
        }

        void Start()
        {
            if (myDeck == null || aiDecks.Any(d => d == null)) return;
            onStart(new List<string> { myDeck }.Concat(aiDecks).ToList());
        }
    }
}
