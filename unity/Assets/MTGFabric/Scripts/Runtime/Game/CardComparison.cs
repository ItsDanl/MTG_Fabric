using System;
using System.Collections.Generic;
using MTGFabric.Protocol;

namespace MTGFabric.Game
{
    /// <summary>
    /// D70: one pin per table, not a history of what a player has seen. Keep only the object id and a weak
    /// identity check on this connection's hello. Never retain a CardState, a name, or a previous board.
    /// Revalidate on every GameSession.Changed (even with the inspector closed), and Clear on disconnect,
    /// view change or table disposal. Discard rendered faces immediately when a lookup fails.
    /// </summary>
    public sealed class CardComparison
    {
        int pinnedId;
        WeakReference<HelloMessage> connection;

        /// <summary>Current public front only. No alternate face, peek data, raw message or mutable collections.</summary>
        public readonly struct Face
        {
            public readonly int Id;
            public readonly string Name, SetCode, Number, ManaCost, TypeLine, Text;
            public readonly int? Power, Toughness;

            internal Face(CardState c)
            {
                Id = c.id;
                Name = c.name;
                SetCode = c.setCode;
                Number = c.number;
                ManaCost = c.manaCost;
                TypeLine = c.typeLine;
                Text = c.text;
                Power = c.power;
                Toughness = c.toughness;
            }
        }

        public void Clear()
        {
            pinnedId = 0;
            connection = null;
        }

        /// <summary>Whether to offer Pin on a detail view. This check never changes an existing pin.</summary>
        public static bool CanPin(HelloMessage hello, StateMessage state, CardState selected) =>
            hello != null && SelectedFace(state, selected) != null;

        /// <summary>Pin or replace; an invalid selection leaves no pin. Use the actual session.Hello object.</summary>
        public bool TryPin(HelloMessage hello, StateMessage state, CardState selected)
        {
            Clear();
            if (!CanPin(hello, state, selected)) return false;
            pinnedId = selected.id;
            connection = new WeakReference<HelloMessage>(hello);
            return true;
        }

        /// <summary>A new hello, including reconnect to the same game and seat, expires the pin.</summary>
        public bool TryGetPinned(HelloMessage hello, StateMessage state, out Face pinned)
        {
            pinned = default;
            if (connection != null && connection.TryGetTarget(out var original) && ReferenceEquals(original, hello))
            {
                var current = PublicFace(state, pinnedId);
                if (current != null)
                {
                    pinned = new Face(current);
                    return true;
                }
            }
            Clear();
            return false;
        }

        /// <summary>Return two distinct, currently public objects or neither. A failed comparison does not
        /// unpin a still-visible reference, e.g. when the player reopens that same card to unpin it.</summary>
        public bool TryCompare(HelloMessage hello, StateMessage state, CardState selected, out Face pinned, out Face current)
        {
            pinned = current = default;
            if (!TryGetPinned(hello, state, out var reference)) return false;
            var other = SelectedFace(state, selected);
            if (other == null || reference.Id == other.id) return false;
            pinned = reference;
            current = new Face(other);
            return true;
        }

        // Widgets can contain a display copy or a stale face. Its details never become reference text.
        static CardState SelectedFace(StateMessage state, CardState selected)
        {
            if (selected == null || selected.faceDown || selected.peek) return null;
            var card = PublicFace(state, selected.id);
            return card != null && card.name == selected.name ? card : null;
        }

        // Do not use GameSession.FindCard (also searches hands and libraries) or a remembered stack source.
        // Inspect private zones only for a conflicting id. Ambiguous and incomplete snapshots fail closed.
        static CardState PublicFace(StateMessage state, int id)
        {
            if (id <= 0 || state?.players == null || state.gameOver) return null;
            CardState found = null;
            foreach (var player in state.players)
            {
                if (player == null || !Scan(player.battlefield) || !Scan(player.graveyard) || !Scan(player.exile)
                    || !Scan(player.command) || !Scan(player.hand, false) || !Scan(player.library, false)) return null;
            }
            return found;

            bool Scan(List<CardState> zone, bool isPublic = true)
            {
                if (zone == null) return false;
                foreach (var c in zone)
                {
                    if (c == null) return false;
                    if (c.id != id) continue;
                    if (!isPublic || found != null || c.faceDown || c.peek || string.IsNullOrWhiteSpace(c.name)) return false;
                    found = c;
                }
                return true;
            }
        }
    }
}
