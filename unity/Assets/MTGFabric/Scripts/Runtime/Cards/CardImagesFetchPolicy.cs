using System;

namespace MTGFabric.Cards
{
    /// <summary>Decides whether a card's picture may fall back from local cache to a network request.</summary>
    public readonly struct CardImagesFetchPolicy
    {
        public const string EditorCacheOnlyVariable = "MTGFABRIC_QA_CACHE_ONLY_ART";

        public enum Source { TextOnly, DiskCache, Remote }

        readonly bool cacheOnly;

        public CardImagesFetchPolicy(bool isEditor, string qaSetting) =>
            cacheOnly = isEditor && string.Equals(qaSetting, "1", StringComparison.Ordinal);

        public bool AllowsRemote => !cacheOnly;

        public Source OnCacheLookup(bool fileExists) =>
            fileExists ? Source.DiskCache : OnCacheDecodeFailure();

        public Source OnCacheDecodeFailure() => AllowsRemote ? Source.Remote : Source.TextOnly;
    }
}
