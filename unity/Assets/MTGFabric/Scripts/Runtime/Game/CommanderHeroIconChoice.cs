using System;

namespace MTGFabric.Game
{
    /// <summary>Two built-in options. No user, card, file or network identifiers.</summary>
    public sealed class CommanderHeroIconChoice
    {
        public const string Plain = "plain", Owl = "owl";
        public enum WriteResult { Saved, NotSaved, CacheUnconfirmed, FlushUnconfirmed }
        readonly Func<string, WriteResult> save;
        public string Selected { get; private set; }
        public bool SaveUncertain { get; private set; }

        public CommanderHeroIconChoice(string stored, Func<string, WriteResult> save, bool saveUncertain = false)
        {
            Selected = stored == Owl ? Owl : Plain;
            this.save = save ?? throw new ArgumentNullException(nameof(save));
            SaveUncertain = saveUncertain;
        }

        public bool TryEquip(string id, bool owlAvailable)
        {
            if (id != Plain && (id != Owl || !owlAvailable)) return false;
            if (id == Selected && !SaveUncertain) return true;
            var result = save(id);
            SaveUncertain = result != WriteResult.Saved &&
                (SaveUncertain || result == WriteResult.CacheUnconfirmed || result == WriteResult.FlushUnconfirmed);
            if (result != WriteResult.Saved) return false;
            Selected = id;
            return true;
        }

        // The delegates point at just this cache slot. Null means missing, not an empty stored string.
        public static CommanderHeroIconChoice Open(Func<string> read, Action<string> write, Action flush,
            Predicate<Exception> isStoreError)
        {
            string stored = null;
            bool readFailed = false;
            try { stored = read(); }
            catch (Exception e) when (isStoreError(e)) { readFailed = true; }
            return new CommanderHeroIconChoice(stored, Save, readFailed);

            WriteResult Save(string id)
            {
                string before;
                try { before = read(); }
                catch (Exception e) when (isStoreError(e)) { return WriteResult.NotSaved; }

                void RestoreCache()
                {
                    try { write(before); }
                    catch (Exception e) when (isStoreError(e)) { }
                }

                try { write(id); }
                catch (Exception e) when (isStoreError(e))
                {
                    RestoreCache();
                    try { return read() == before ? WriteResult.NotSaved : WriteResult.CacheUnconfirmed; }
                    catch (Exception check) when (isStoreError(check)) { return WriteResult.CacheUnconfirmed; }
                }

                try { flush(); }
                catch (Exception e) when (isStoreError(e))
                {
                    RestoreCache();
                    // A flush may have changed the stored value before throwing. Cache
                    // readback cannot prove what was saved. Never try to flush the rollback.
                    return WriteResult.FlushUnconfirmed;
                }
                return WriteResult.Saved;
            }
        }
    }
}