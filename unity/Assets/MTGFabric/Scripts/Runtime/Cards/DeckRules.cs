using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace MTGFabric.Cards
{
    /// <summary>
    /// Live Commander checks while a deck is being edited: 100 cards, a legal commander (or a legal pair), colour
    /// identity, singleton and the banned list. Pure logic over Forge's card index, so it runs instantly after every
    /// change. It's a preview: Forge's own check (mtgbridge.DeckCheck, the "Validate" button) stays the final word,
    /// because starting Forge takes several seconds and can't run on every click.
    /// </summary>
    public static class DeckRules
    {
        public const int DeckSize = 100;

        /// <summary>One problem. <see cref="Card"/> is null for a problem with the whole deck (like its size).</summary>
        public sealed class Problem
        {
            public string Card;
            public string Reason;
            public override string ToString() => Card == null ? Reason : Card + ": " + Reason;
        }

        /// <summary>
        /// Every problem in the deck. <paramref name="find"/> looks a card up in the index (null = Forge doesn't know
        /// it); <paramref name="legal"/> says whether a card is legal in Commander (not banned).
        /// </summary>
        public static List<Problem> Check(DeckModel deck, Func<string, IndexCard> find, Func<IndexCard, bool> legal)
        {
            var problems = new List<Problem>();
            void Add(string card, string reason) => problems.Add(new Problem { Card = card, Reason = reason });

            // --- Whole deck ---
            if (deck.Total != DeckSize)
                Add(null, deck.Total + " cards: a Commander deck has exactly " + DeckSize + ", commander included.");

            // --- Commander(s) ---
            var commanders = deck.Commanders.Select(e => (entry: e, card: find(e.Name))).ToList();
            if (commanders.Count == 0) Add(null, "No commander yet. Point at a legendary creature and click the crown.");
            foreach (var (entry, card) in commanders)
                if (card != null && !card.CanBeCommander)
                    Add(entry.Name, "Can't be your commander (it must be a legendary creature, or say it can be your commander).");
            if (commanders.Count > 2)
                Add(null, "Too many commanders: at most two, and only when both allow it (Partner, Background...).");
            if (commanders.Count == 2 && commanders.All(c => c.card != null) && !IsLegalPair(commanders[0].card, commanders[1].card))
                Add(null, commanders[0].entry.Name + " and " + commanders[1].entry.Name
                          + " can't be commanders together (they need Partner, Friends forever, Choose a Background, or Doctor's companion).");

            // Colour identity: only when there is a commander and every one is known (an unknown commander isn't colourless).
            string identity = commanders.Count > 0 && commanders.All(c => c.card != null)
                ? string.Concat(commanders.SelectMany(c => c.card.Identity ?? "").Distinct())
                : null;

            // --- Each card (commanders too) ---
            var copies = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            foreach (var e in deck.Commanders.Concat(deck.Main))
                copies[e.Name] = (copies.TryGetValue(e.Name, out int n) ? n : 0) + e.Count;

            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var e in deck.Commanders.Concat(deck.Main))
            {
                if (!seen.Add(e.Name)) continue; // the same card in two places (e.g. also the commander): one note is enough
                var card = find(e.Name);
                if (card == null)
                {
                    Add(e.Name, "Forge doesn't know this card. Check the spelling.");
                    continue;
                }
                if (!legal(card)) Add(e.Name, "Banned in Commander.");
                if (identity != null && !deck.Commanders.Contains(e))
                {
                    var outside = (card.Identity ?? "").Where(ch => identity.IndexOf(ch) < 0).ToList();
                    if (outside.Count > 0)
                        Add(e.Name, "Outside your commander's colours (it needs " + string.Concat(outside) + ").");
                }
            }

            // Singleton: one problem per name, not one per row.
            foreach (var kv in copies)
            {
                var card = find(kv.Key);
                if (card == null) continue;
                int allowed = MaxCopies(card);
                if (kv.Value > allowed)
                    Add(kv.Key, kv.Value + " copies: a Commander deck allows " + (allowed == 1 ? "only one" : "at most " + allowed) + " of this card.");
            }
            return problems;
        }

        /// <summary>
        /// How many copies a deck may hold: basic lands and "any number of cards named" are unlimited; a few cards
        /// say "up to seven" or "up to nine"; everything else is one.
        /// </summary>
        public static int MaxCopies(IndexCard card)
        {
            if ((card.TypeLine ?? "").Contains("Basic")) return int.MaxValue;
            string text = card.Text ?? "";
            if (text.IndexOf("any number of cards named", StringComparison.OrdinalIgnoreCase) >= 0) return int.MaxValue;
            var m = Regex.Match(text, @"up to (\w+) cards named", RegexOptions.IgnoreCase);
            if (m.Success)
            {
                int i = Array.IndexOf(Numbers, m.Groups[1].Value.ToLowerInvariant());
                if (i > 0) return i;
            }
            return 1;
        }

        static readonly string[] Numbers = { "zero", "one", "two", "three", "four", "five", "six", "seven", "eight", "nine", "ten" };

        /// <summary>Two commanders that may share a deck: both Partner, both Friends forever, a Background pair, or a Doctor pair.</summary>
        public static bool IsLegalPair(IndexCard a, IndexCard b)
        {
            if (Has(a, "Partner") && Has(b, "Partner")) return true;
            if (Has(a, "Friends forever") && Has(b, "Friends forever")) return true;
            if (Has(a, "Choose a Background") && IsType(b, "Background")) return true;
            if (Has(b, "Choose a Background") && IsType(a, "Background")) return true;
            if (Has(a, "Doctor's companion") && IsType(b, "Time Lord Doctor")) return true;
            if (Has(b, "Doctor's companion") && IsType(a, "Time Lord Doctor")) return true;
            return false;
        }

        /// <summary>A keyword from Forge's list, or the same words in the rules text (start of a line).</summary>
        static bool Has(IndexCard c, string keyword) =>
            (c.Keywords != null && c.Keywords.Any(k => k.StartsWith(keyword, StringComparison.OrdinalIgnoreCase)))
            || Regex.IsMatch(c.Text ?? "", @"(^|\n)" + Regex.Escape(keyword), RegexOptions.IgnoreCase);

        static bool IsType(IndexCard c, string type) => (c.TypeLine ?? "").IndexOf(type, StringComparison.OrdinalIgnoreCase) >= 0;
    }
}
