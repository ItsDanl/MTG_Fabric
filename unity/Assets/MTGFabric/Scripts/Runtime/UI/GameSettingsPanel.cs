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
            var box = MenuScreen.Slab(root, "Box");
            box.anchorMin = box.anchorMax = box.pivot = new Vector2(.5f, .5f);
            box.sizeDelta = new Vector2(1240, 940);
            page = new SettingsPage(box) { Live = session };
            var done = Flat.Main(box, "Done", Close, "Settings Done");
            done.GetComponentInChildren<TMPro.TextMeshProUGUI>().fontSize = 28;
            var rt = (RectTransform)done.transform;
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(1, 1);
            rt.sizeDelta = new Vector2(180, 56);
            rt.anchoredPosition = new Vector2(-48, -118); // level with the tabs, under the search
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
