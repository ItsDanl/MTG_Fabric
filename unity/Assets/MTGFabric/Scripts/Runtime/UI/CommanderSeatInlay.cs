using System;
using MTGFabric.Protocol;
using UnityEngine;
using UnityEngine.UI;

namespace MTGFabric.UI
{
    /// <summary>
    /// Paint for the existing Commander hero badge. Nothing here is a target or owns player state.
    /// The turn cut belongs to the seat, not its ring: the ring can still mean Selected or LegalTarget.
    /// </summary>
    public static class CommanderSeatInlay
    {
        public static bool Applies(HelloMessage hello, StateMessage state) =>
            hello?.gameType == "Commander" && state?.players?.Count >= 3;

        // The portrait is 88 wide. Tuck the nameplate under its centre; end before the zone buttons.
        internal static void Name(RectTransform seat)
        {
            var image = Ui.Panel(seat, "Name plate", Color.white, false);
            var rt = image.rectTransform;
            rt.anchorMin = new Vector2(0, 1);
            rt.anchorMax = Vector2.one;
            rt.offsetMin = new Vector2(44, -62);
            rt.offsetMax = Vector2.zero;
            Inlay.On(image, Inlay.Floor, 10, 4);
        }

        // Preserve the original Life object's flashes, numeric animation and hit behaviour.
        internal static void Life(Image plate, bool low) => Inlay.On(plate, low ? Inlay.Danger : Inlay.Floor, 10, 4);

        internal static void Aura(RectTransform ring, Color color)
        {
            // Ui.Glow inherits this ring's upper-left pivot: compensate so it grows about the centre.
            var aura = Ui.Glow(ring, color, 18, new Vector2(-18, 18));
            PortraitHalo(aura);
        }

        internal static void PortraitHalo(Image glow)
        {
            EdgeLight.On(glow, EdgeLight.Circle, 18, 2);
        }

        internal static void PriorityBadge(Image badge)
        {
            badge.sprite = Theme.Circle;
            badge.type = Image.Type.Simple;
            badge.color = Tokens.Main(UiState.Priority);
        }
    }
}
