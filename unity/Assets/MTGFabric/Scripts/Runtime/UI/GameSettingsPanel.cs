using MTGFabric.Game;
using UnityEngine;

namespace MTGFabric.UI
{
    /// <summary>
    /// The Settings page, opened over a game (gear › Settings, or Esc › Settings). It is the same page as on the
    /// menu; changes to passing, auto-pass and the opponent pause apply to this game at once (SettingsPage.Live).
    /// Done or Esc closes it.
    /// </summary>
    public sealed class GameSettingsPanel
    {
        readonly RectTransform root;
        readonly SettingsPage page;

        public GameSettingsPanel(RectTransform parent, GameSession session)
        {
            root = Stage.Layer(Ui.Stretch(Ui.Panel(parent, "Game Settings", new Color(0, 0, 0, Stage.DimAlpha)).rectTransform));
            Juice.Appear(root.gameObject);
            var box = Ui.Round(Ui.Panel(root, "Box", new Color(0.063f, 0.071f, 0.067f, 0.97f))).rectTransform;
            Ui.Anchor(box, 0.14f, 0.05f, 0.86f, 0.95f);
            page = new SettingsPage(box) { Live = session };
            var done = Ui.Primary(Ui.Button(box, "Done", Close, 20, "Settings Done"));
            var rt = (RectTransform)done.transform;
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(1, 1);
            rt.sizeDelta = new Vector2(160, 48);
            rt.anchoredPosition = new Vector2(-20, -18);
            root.gameObject.SetActive(false);
        }

        public bool IsOpen => root.gameObject.activeSelf;
        public RectTransform Root => root;

        public void Open()
        {
            root.gameObject.SetActive(true);
            root.SetAsLastSibling();
            page.Redraw();
        }

        public void Close() => root.gameObject.SetActive(false);
    }
}
