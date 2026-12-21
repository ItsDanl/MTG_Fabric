using System;
using System.Collections.Generic;
using MTGFabric.Protocol;

namespace MTGFabric.Game
{
    /// <summary>A private, install-wide preference. Never part of a card, deck or network payload.</summary>
    public sealed class CommanderSleeveChoice
    {
        public const string Compass = "compass", Tideweave = "tideweave", Emberglass = "emberglass", Moonveil = "moonveil";
        public static bool IsKnown(string id) => id == Compass || id == Tideweave || id == Emberglass || id == Moonveil;
        public static string Label(string id) => id == Emberglass ? "Emberglass" : id == Moonveil ? "Moonveil" : id == Tideweave ? "Tideweave" : "Compass";
        public enum WriteResult { Saved, NotSaved, RollbackUnconfirmed, FlushUnconfirmed }
        readonly Func<string, WriteResult> save;
        public string Selected { get; private set; }
        public bool SaveUncertain { get; private set; }

        public CommanderSleeveChoice(string stored, Func<string, WriteResult> save)
        {
            Selected = IsKnown(stored) ? stored : Compass;
            this.save = save ?? throw new ArgumentNullException(nameof(save));
        }

        public bool TryEquip(string id)
        {
            if (!IsKnown(id)) return false;
            if (id == Selected && !SaveUncertain) return true;
            var result = save(id);
            // Only a successful explicit retry clears uncertainty. The selected
            // appearance still won't change unless we got a normal Save return.
            SaveUncertain = result != WriteResult.Saved &&
                (SaveUncertain || result == WriteResult.RollbackUnconfirmed || result == WriteResult.FlushUnconfirmed);
            if (result != WriteResult.Saved) return false;
            Selected = id;
            return true;
        }

        /// <summary>
        /// A string slot in a deferred-save store. Null represents an absent key, not
        /// the default or an empty string. Restore the cached slot on a detected failure,
        /// but a flush that throws may already have committed the attempted value.
        /// </summary>
        public static WriteResult Store(string id, Func<string> read, Action<string> write,
            Action flush, Predicate<Exception> isStoreError)
        {
            if (!IsKnown(id)) return WriteResult.NotSaved;
            string previous;
            try { previous = read(); }
            catch (Exception e) when (isStoreError(e)) { return WriteResult.NotSaved; }

            void RestoreCachedSlot()
            {
                try { write(previous); }
                catch (Exception restore) when (isStoreError(restore)) { }
            }

            try { write(id); }
            catch (Exception e) when (isStoreError(e))
            {
                RestoreCachedSlot();
                // Unlike a flush, a rejected cache write cannot change the
                // persisted value. Only the pending slot needs checking.
                try { return read() == previous ? WriteResult.NotSaved : WriteResult.RollbackUnconfirmed; }
                catch (Exception verify) when (isStoreError(verify)) { return WriteResult.RollbackUnconfirmed; }
            }

            try { flush(); }
            catch (Exception e) when (isStoreError(e))
            {
                RestoreCachedSlot();
                // The flush may have committed and then thrown; a cache readback
                // cannot verify the stored value, and we never flush twice.
                return WriteResult.FlushUnconfirmed;
            }

            return WriteResult.Saved;
        }

        // Only a nonempty, unrevealed library proxy with an unambiguous local owner.
        // A retained board during rejoin cannot personalize this image until the new
        // connection has applied both its owned view and board. This is paint only.
        // No card, deck, player name or card identity is used to select the drawing.
        public static bool Applies(HelloMessage hello, StateMessage state, HashSet<int> local, int owner,
            bool liveView, bool ended)
        {
            if (!liveView || ended || state == null || state.gameOver ||
                hello?.gameType != "Commander" || state.players == null || state.players.Count < 3 ||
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
