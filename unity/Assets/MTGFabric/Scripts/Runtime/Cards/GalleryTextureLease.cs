using System;
using UnityEngine;

namespace MTGFabric.Cards
{
    // Owned by the gallery tile, not the session cache. No polling per tile.
    public sealed class GalleryTextureLease : MonoBehaviour
    {
        Action release;
        public void Replace(Action next)
        {
            var previous = release;
            release = next;
            previous?.Invoke();
        }
        void OnDestroy() => Replace(null);
    }
}
