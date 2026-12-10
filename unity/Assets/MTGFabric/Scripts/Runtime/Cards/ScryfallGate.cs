using System.Collections;
using UnityEngine;

namespace MTGFabric.Cards
{
    /// <summary>
    /// One queue for every request to Scryfall's API (card facts, searches, printings, images by name): Scryfall
    /// allows about 10 a second from one app, and going over gets "429 Too Many Requests", which made the art picker
    /// say "No other printings found". Picture files themselves (cards.scryfall.io) have no such limit.
    /// </summary>
    public static class ScryfallGate
    {
        const float Spacing = 0.11f; // about 9 a second, a little under the limit
        static float nextAt;

        /// <summary>Waits for this request's turn; call right before sending.</summary>
        public static IEnumerator Turn()
        {
            float now = Time.realtimeSinceStartup;
            float mine = Mathf.Max(now, nextAt);
            nextAt = mine + Spacing;
            while (Time.realtimeSinceStartup < mine) yield return null;
        }

        /// <summary>True for Scryfall's rate-limited API (not its picture files).</summary>
        public static bool IsApi(string url) => url != null && url.StartsWith("https://api.scryfall.com");
    }
}
