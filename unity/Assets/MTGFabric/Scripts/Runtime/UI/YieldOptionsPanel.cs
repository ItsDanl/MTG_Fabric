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
            var col = Stage.Column(root, null);
            Stage.Title(col, "Yield options", "When you pass to the end of the turn or resolve the whole stack, stop if:");
            var list = Ui.Rect(col, "Options");
            int side = (int)(root.rect.width * 0.24f);
            var v = Ui.VCol(list, 8, 0);
            v.padding = new RectOffset(side, side, 6, 6);
            v.childForceExpandHeight = false;
            Ui.Size(list, -1, -1, -1, 1);

            Stage.Switch(list, "An opponent casts a spell", o.opponentSpell, x => { o.opponentSpell = x; session.SetYieldOptions(o); Build(); });
            Stage.Switch(list, "Creatures attack you", o.attackers, x => { o.attackers = x; session.SetYieldOptions(o); Build(); });
            Stage.Switch(list, "Something targets you or your permanents", o.targeting, x => { o.targeting = x; session.SetYieldOptions(o); Build(); });
            Stage.Switch(list, "A board wipe is cast", o.massRemoval, x => { o.massRemoval = x; session.SetYieldOptions(o); Build(); });
            Stage.Switch(list, "Cards are revealed", o.reveal, x => { o.reveal = x; session.SetYieldOptions(o); Build(); });
            Stage.Switch(list, "Any ability triggers", o.triggers, x => { o.triggers = x; session.SetYieldOptions(o); Build(); });
            Ui.Size(Ui.Rect(list, "Gap"), -1, 14);
            Stage.Switch(list, "Ignore my Always pass / Always yes / Always no", o.disableAutoYields, x => { o.disableAutoYields = x; session.SetYieldOptions(o); Build(); });

            var footer = Stage.Footer(col);
            Stage.Secondary(footer, "Forget all Always…", () => { session.SetYieldOptions(o, clearAutoYields: true); Build(); });
            Stage.Primary(footer, "Done", Close);
        }

    }
}
