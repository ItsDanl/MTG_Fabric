using System;

namespace MTGFabric.Cards
{
    /// <summary>
    /// D69: one local art choice for one visible card. The default value inherits.
    /// A caller must supply its independently confirmed local slot digest, both when
    /// opening a picker and when applying its answer. A hash validates shape only;
    /// it cannot establish which deck is in play. Never use a lobby name or path.
    /// No global active deck, file access, persistence, transport or image lookup.
    /// </summary>
    public readonly struct DeckPrintingChoice
    {
        readonly string slot, front, printing;

        DeckPrintingChoice(string slot, string front, string printing)
        {
            this.slot = slot;
            this.front = front;
            this.printing = printing;
        }

        // Like PrintingPicker, a "Front // Back" entry belongs to its front, not
        // to a separately requested reverse face. Do not match by partial name.
        static string Front(string name) =>
            string.IsNullOrWhiteSpace(name) ? null : CardData.Front(name);

        static bool Digest(string value)
        {
            if (value == null || value.Length != 64) return false;
            foreach (char c in value) if (!Uri.IsHexDigit(c)) return false;
            return true;
        }

        static bool Same(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

        static bool Exact(CardInfo card)
        {
            if (string.IsNullOrEmpty(card?.set) || card.set.Length > 12 ||
                string.IsNullOrEmpty(card.collector_number) || card.collector_number.Length > 32 ||
                Same(card.collector_number, "small")) return false; // reserved CardImages suffix
            foreach (char c in card.set)
                if (c > 127 || !char.IsLetterOrDigit(c)) return false;
            foreach (char c in card.collector_number)
                if (!char.IsLetterOrDigit(c) && "-_+★†‡".IndexOf(c) < 0) return false;
            return true;
        }

        bool Matches(string activeSlot, string name) =>
            printing != null && Same(slot, activeSlot) && Same(front, Front(name));

        /// <summary>Apply only a picker result for this visible face and current
        /// deck. A stale or malformed result leaves the previous choice intact.</summary>
        public bool TryChoose(string openedSlot, string activeSlot, string visibleName,
            CardInfo selected, out DeckPrintingChoice next)
        {
            next = this;
            string face = Front(visibleName);
            if (!Digest(openedSlot) || !Same(openedSlot, activeSlot) || face == null ||
                (printing != null && !Matches(activeSlot, visibleName)) ||
                !Exact(selected) || !Same(face, Front(selected.name))) return false;

            next = new DeckPrintingChoice(activeSlot, face,
                CardImages.Printing(selected.set, selected.collector_number));
            return true;
        }

        /// <summary>Forget only this override. The profile is never modified.</summary>
        public DeckPrintingChoice Inherit(string activeSlot, string visibleName) =>
            Matches(activeSlot, visibleName) ? default : this;

        /// <summary>For ordinary visible art only. Callers must skip this resolver for
        /// exact previews, crops and hidden faces, following CardImages.Get.</summary>
        public string Resolve(string activeSlot, string visibleName, string profilePrinting, string sourcePrinting)
        {
            if (string.IsNullOrWhiteSpace(visibleName)) return null;
            return Matches(activeSlot, visibleName) ? printing : profilePrinting ?? sourcePrinting;
        }
    }
}
