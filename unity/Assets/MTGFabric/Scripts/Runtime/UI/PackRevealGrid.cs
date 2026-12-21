using UnityEngine;
using UnityEngine.UI;

namespace MTGFabric.UI
{
    // Reflow the existing cards, not the flip controls or their order. The vertical
    // viewport remains in charge of scroll; resizing doesn't recreate the content.
    internal sealed class PackRevealGrid : MonoBehaviour
    {
        internal const float PreferredWidth = 150f;
        internal const float MinimumWidth = 112f;
        internal const float Gap = 12f;
        internal const float Shape = 349f / 250f;
        GridLayoutGroup grid;
        int cardCount;
        float lastWidth = -1f;

        internal static (int columns, float cardWidth, int inset) Fit(float viewWidth, int cards)
        {
            if (viewWidth <= 0f) return (1, PreferredWidth, 20);
            // Protect the hover enlargement and rarity glow without wasting space on tiny viewports.
            int inset = Mathf.Min(20, Mathf.FloorToInt(viewWidth * .125f),
                Mathf.Max(0, Mathf.FloorToInt((viewWidth - MinimumWidth) / 2f)));
            float inner = viewWidth - 2 * inset;
            int columns = Mathf.Clamp(Mathf.FloorToInt((inner + Gap) / (PreferredWidth + Gap)),
                1, Mathf.Clamp(cards, 1, 8));
            float cardWidth = Mathf.Min(PreferredWidth, (inner - (columns - 1) * Gap) / columns);
            return (columns, cardWidth, inset);
        }

        internal void Setup(GridLayoutGroup layout, int count)
        {
            grid = layout;
            cardCount = count;
            Refresh(true);
        }

        void LateUpdate() => Refresh(false);

        void Refresh(bool force)
        {
            if (grid == null) return;
            float width = ((RectTransform)transform).rect.width;
            if (!force && Mathf.Approximately(lastWidth, width)) return;
            lastWidth = width;
            var fit = Fit(width, cardCount);
            grid.constraintCount = fit.columns;
            grid.cellSize = new Vector2(fit.cardWidth, fit.cardWidth * Shape);
            grid.spacing = new Vector2(Gap, 16f);
            grid.padding = new RectOffset(fit.inset, fit.inset, 20, 20);
        }
    }
}
