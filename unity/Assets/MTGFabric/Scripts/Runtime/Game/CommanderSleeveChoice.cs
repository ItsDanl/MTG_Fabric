using System;
using System.Collections.Generic;
using MTGFabric.Protocol;

namespace MTGFabric.Game
{
    /// <summary>A private, install-wide preference. Never part of a card, deck or network payload.</summary>
    public sealed class CommanderSleeveChoice
    {
        public const string Compass = "compass", Tideweave = "tideweave";
        readonly Func<string, bool> save;
        public string Selected { get; private set; }

        public CommanderSleeveChoice(string stored, Func<string, bool> save)
        {
            Selected = stored == Tideweave ? Tideweave : Compass;
            this.save = save ?? throw new ArgumentNullException(nameof(save));
        }

        public bool TryEquip(string id)
        {
            if (id != Compass && id != Tideweave) return false;
            if (id == Selected) return true;
            if (!save(id)) return false;
            Selected = id;
            return true;
        }

        // Only a nonempty, unrevealed library proxy with an unambiguous local owner.
        // No card, deck, player name or card identity is used to select the drawing.
        public static bool Applies(HelloMessage hello, StateMessage state, HashSet<int> local, int owner)
        {
            if (hello?.gameType != "Commander" || state?.players == null || state.players.Count < 3 ||
                local == null || local.Count != 1 || !local.Contains(owner) || owner < 0) return false;
            bool found = false;
            foreach (var p in state.players)
            {
                if (p == null || p.id != owner) continue;
                if (found || p.libraryCount <= 0 || p.libraryTopId.HasValue || p.lost) return false;
                found = true;
            }
            return found;
        }
    }
}
