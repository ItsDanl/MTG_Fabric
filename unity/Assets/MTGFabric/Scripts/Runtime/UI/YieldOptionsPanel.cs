using System;
using MTGFabric.Game;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace MTGFabric.UI
{
    /// <summary>
    /// Forge's yield options, centre stage like every other view: what stops "pass to end of turn" / "resolve all"
    /// (Forge's YIELD_INTERRUPT_ON_* preferences), and the per-ability auto-yields (Always pass / yes / no).
    /// </summary>
    public sealed class YieldOptionsPanel
    {
        readonly RectTransform root;
        readonly GameSession session;

        public YieldOptionsPanel(RectTransform parent, GameSession session)
        {
            this.session = session;
            root = Stage.Layer(Ui.Stretch(Ui.Panel(parent, "Yield Options", new Color(0, 0, 0, Stage.DimAlpha)).rectTransform));
            Juice.Appear(root.gameObject);
            root.gameObject.SetActive(false);
        }

        public bool IsOpen => root.gameObject.activeSelf;
        public RectTransform Root => root;

        public void Close() => root.gameObject.SetActive(false);

        public void Open()
        {
            root.gameObject.SetActive(true);
            root.SetAsLastSibling();
            Build();
        }

        void Build()
        {
            Ui.Clear(root);
            var o = session.Yields;
            const float width = 800, height = 700, pad = 40;
            var col = MenuScreen.Slab(root, "Column");
            col.anchorMin = col.anchorMax = col.pivot = new Vector2(0.5f, 0.5f);
            col.sizeDelta = new Vector2(width, height);
            var title = Ui.Text(col, "Auto-pass", 40, Flat.Ivory, TextAlignmentOptions.MidlineLeft, "Title");
            if (Theme.Display != null) title.font = Theme.Display;
            Flat.At(title, pad, 24, width - 2 * pad, 56);
            Flat.At(Ui.Text(col, "Stop passing for me when", 22, Flat.Dim, TextAlignmentOptions.MidlineLeft, "Message"), pad, 80, width - 2 * pad, 36);
            var list = Ui.Rect(col, "Options");
            Flat.At(list, pad, 126, width - 2 * pad, 450);
            var v = Ui.VCol(list, 8, 0);
            v.childForceExpandHeight = false;

            Stage.Switch(list, "An opponent casts a spell", o.opponentSpell, x => { o.opponentSpell = x; session.SetYieldOptions(o); Build(); });
            Stage.Switch(list, "Creatures attack you", o.attackers, x => { o.attackers = x; session.SetYieldOptions(o); Build(); });
            Stage.Switch(list, "Something targets you or your permanents", o.targeting, x => { o.targeting = x; session.SetYieldOptions(o); Build(); });
            Stage.Switch(list, "A board wipe is cast", o.massRemoval, x => { o.massRemoval = x; session.SetYieldOptions(o); Build(); });
            Stage.Switch(list, "Cards are revealed", o.reveal, x => { o.reveal = x; session.SetYieldOptions(o); Build(); });
            Stage.Switch(list, "Any ability triggers", o.triggers, x => { o.triggers = x; session.SetYieldOptions(o); Build(); });
            Ui.Size(Ui.Rect(list, "Gap"), -1, 14);
            Stage.Switch(list, "Ignore my Always pass / Always yes / Always no", o.disableAutoYields, x => { o.disableAutoYields = x; session.SetYieldOptions(o); Build(); });

            var footer = Ui.Rect(col, "Footer");
            Flat.At(footer, pad, height - 100, width - 2 * pad, 68);
            Ui.HRow(footer, 16, 0, TextAnchor.MiddleRight);
            Stage.Secondary(footer, "Forget all Always…", () => { session.SetYieldOptions(o, clearAutoYields: true); Build(); });
            Stage.Primary(footer, "Done", Close);
        }

    }
}
