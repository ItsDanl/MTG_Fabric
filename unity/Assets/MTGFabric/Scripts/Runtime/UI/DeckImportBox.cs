using System;
using System.Linq;
using MTGFabric.Cards;
using MTGFabric.Game;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace MTGFabric.UI
{
    /// <summary>
    /// The box you paste a deck list into, for a new deck or for the one you are editing. While you paste, the deck's
    /// commander and card count appear beside the list, so you see that it was understood before you use it.
    /// </summary>
    sealed class DeckImportBox
    {
        const float Preview = 300, Between = 40;
        public readonly RectTransform Root;
        /// <summary>The new deck's name; null when cards go into an open deck.</summary>
        public readonly TMP_InputField Name;
        public readonly TMP_InputField List;
        public readonly Button Cancel;
        readonly TextMeshProUGUI feedback, commander, count;
        readonly RawImage card;
        readonly Button[] actions;
        string shown = "?", offered = "";
        readonly Func<string, string> freeName;
        /// <summary>The name is still the one we offered: the commander's.</summary>
        bool OwnName => Name.text.Length == 0 || Name.text == offered;

        public DeckImportBox(Transform parent, Func<string, string> freeName, Action close, params (string label, string name, bool main, Action act)[] choices)
        {
            Root = DeckEditor.BuildTransferPopup(parent, "Import", 760, close, out var box, out var buttons, 1180);
            var body = Ui.Rect(box, "Body");
            Ui.Size(body, -1, -1, -1, 1);
            var left = Ui.Stretch(Ui.Rect(body, "List side"), 0, 0, Preview + Between, 0);
            Ui.VCol(left, 12, 0);
            this.freeName = freeName;
            if (freeName != null)
            {
                Name = Flat.Input(left, "Deck name", 60);
                Name.name = "Import deck name";
                Ui.Size(Name, -1, 56, -1, 0);
            }
            List = DeckPasteControl.Build(left, "Paste or type a deck list", out feedback);

            var right = Ui.Rect(body, "Preview");
            right.anchorMin = new Vector2(1, 0);
            right.anchorMax = right.pivot = Vector2.one;
            right.sizeDelta = new Vector2(Preview, 0);
            float height = DeckParts.CardHeight(Preview);
            card = DeckParts.CardFace(right, "Commander", Preview);
            Flat.At(card.transform.parent, 0, 0, Preview, height);
            commander = DeckParts.Words(right, "", 24, Flat.Ivory, TextAlignmentOptions.Center, true, "Commander name");
            Flat.At(commander, 0, height + 16, Preview, 34);
            count = DeckParts.Words(right, "", 24, Flat.Dim, TextAlignmentOptions.Center, name: "Card count");
            Flat.At(count, 0, height + 52, Preview, 34);

            buttons.SetAsLastSibling();
            Ui.Size(buttons, -1, 72, -1, 0);
            Ui.HRow(buttons, 16, 0, TextAnchor.MiddleRight);
            Cancel = Flat.Quiet(buttons, "Cancel", () => close(), "Button Cancel");
            Ui.Size(Cancel, 160, 72);
            Ui.Size(Ui.Rect(buttons, "Space"), 0, -1, 1, 0);
            actions = new Button[choices.Length];
            for (int i = 0; i < choices.Length; i++)
            {
                var (label, name, main, act) = choices[i];
                actions[i] = main ? Flat.Main(buttons, label, () => act(), name) : Flat.Quiet(buttons, label, () => act(), name);
                if (main) actions[i].GetComponentInChildren<TextMeshProUGUI>().fontSize = 30;
                Ui.Size(actions[i], main ? Preview : 220, 72);
            }
            List.onValueChanged.AddListener(_ => Understand());
            Understand();
            List.ActivateInputField();
        }

        /// <summary>The list as cards. The first card leads the deck if the list names no commander.</summary>
        public DeckModel Read(string name, out bool guessed)
        {
            var parsed = DeckModel.Parse(name ?? "", List.text ?? "");
            guessed = parsed.ApplyCommanderImportFallback();
            return parsed;
        }

        public void Problem(string words) => feedback.text = "<color=#FF9A8F>" + words + "</color>";

        void Understand()
        {
            var deck = Read(null, out _);
            int cards = deck.Total + deck.Sideboard.Sum(e => e.Count);
            count.text = cards == 0 ? "" : cards == 1 ? "1 card" : cards + " cards";
            foreach (var b in actions)
                if (b.interactable != cards > 0 || shown == "?")
                    if (b.name.EndsWith("replace")) b.interactable = cards > 0; else Flat.SetUsable(b, cards > 0);
            var leader = deck.Commanders.FirstOrDefault();
            string lead = leader == null ? "" : CardData.Front(leader.Name);
            commander.text = lead;
            if (Name != null && OwnName)
            {
                offered = lead.Length > 0 ? freeName(lead) : "";
                Name.text = offered;
            }
            if (lead == shown) return;
            shown = lead;
            card.texture = CommanderSleeveArt.For(Preferences.SleeveProfile.Selected)?.texture; // face down until we know it
            card.enabled = card.texture != null;
            if (leader == null) return;
            CardImages.Instance.Get(leader.Name, PreferredPrintings.Resolve(leader.Name, leader.Printing), tex =>
            {
                if (card != null && shown == lead) card.texture = tex;
            });
        }
    }
}
