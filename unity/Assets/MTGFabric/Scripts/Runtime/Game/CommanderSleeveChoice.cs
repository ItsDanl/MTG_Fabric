using System;
using System.Collections.Generic;
using MTGFabric.Protocol;

namespace MTGFabric.Game
{
    /// <summary>A private, install-wide preference. Never part of a card, deck or network payload.</summary>
    public sealed class CommanderSleeveChoice
    {
        public const string Compass = "compass", Tideweave = "tideweave";
        public enum WriteResult { Saved, NotSaved, RollbackUnconfirmed }
        readonly Func<string, WriteResult> save;
        public string Selected { get; private set; }
        public bool SaveUncertain { get; private set; }

        public CommanderSleeveChoice(string stored, Func<string, WriteResult> save)
        {
            Selected = stored == Tideweave ? Tideweave : Compass;
            this.save = save ?? throw new ArgumentNullException(nameof(save));
        }

        public bool TryEquip(string id)
        {
            if (id != Compass && id != Tideweave) return false;
            if (id == Selected && !SaveUncertain) return true;
            var result = save(id);
            // Only a successful explicit retry clears uncertainty. The selected
            // appearance still won't change unless we got a normal Save return.
            SaveUncertain = result != WriteResult.Saved &&
                (SaveUncertain || result == WriteResult.RollbackUnconfirmed);
            if (result != WriteResult.Saved) return false;
            Selected = id;
            return true;
        }

        /// <summary>
        /// A string slot in a deferred-save store. Null represents an absent key, not
        /// the default or an empty string. Restore the cached slot on a detected failure
        /// so a later, unrelated Save cannot persist the rejected value.
        /// </summary>
        public static WriteResult Store(string id, Func<string> read, Action<string> write,
            Action flush, Predicate<Exception> isStoreError)
        {
            if (id != Compass && id != Tideweave) return WriteResult.NotSaved;
            string previous;
            try { previous = read(); }
            catch (Exception e) when (isStoreError(e)) { return WriteResult.NotSaved; }

            try
            {
                write(id);
                flush();
                return WriteResult.Saved;
            }
            catch (Exception e) when (isStoreError(e))
            {
                try { write(previous); }
                catch (Exception restore) when (isStoreError(restore))
                {
                    // A rejected setter can leave the previous value in place.
                    // Check the cached slot before reporting whether it is known.
                }

                try { return read() == previous ? WriteResult.NotSaved : WriteResult.RollbackUnconfirmed; }
                catch (Exception verify) when (isStoreError(verify)) { return WriteResult.RollbackUnconfirmed; }
            }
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
