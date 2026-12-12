using System.Collections.Generic;
using System.Linq;
using MTGFabric.Game;
using MTGFabric.Protocol;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace MTGFabric.UI
{
    /// <summary>
    /// Online games: while a player is away (left, crashed, lost their connection), the game waits for them, and this
    /// banner at the top of the table says who and for how long: "Waiting for Ana to rejoin · 2:13". The host (or
    /// anyone, while the host is away too) gets "Concede for them", so a player who never comes back can't stall
    /// the game. The engine decides who may; the button only asks.
    /// </summary>
    public sealed class AwayBanner
    {
        readonly GameSession session;
        readonly RectTransform root;
        readonly List<(PresenceSeat seat, TextMeshProUGUI text)> rows = new List<(PresenceSeat, TextMeshProUGUI)>();
        PresenceMessage shown;

        public AwayBanner(RectTransform table, GameSession session)
        {
            this.session = session;
            root = Ui.Round(Ui.Panel(table, "Away banner", new Color(0.05f, 0.07f, 0.1f, 0.92f))).rectTransform;
            root.anchorMin = root.anchorMax = new Vector2(0.5f, 1);
            root.pivot = new Vector2(0.5f, 1);
            root.anchoredPosition = new Vector2(0, -70);
            var outline = root.gameObject.AddComponent<Outline>();
            outline.effectColor = new Color(Theme.Gold.r, Theme.Gold.g, Theme.Gold.b, 0.5f);
            outline.effectDistance = new Vector2(1, -1);
            Ui.VCol(root, 6, 10);
            var fit = root.gameObject.AddComponent<ContentSizeFitter>();
            fit.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
            fit.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            root.gameObject.SetActive(false);
        }

        /// <summary>Every frame: rebuilds when the engine sends new presence, and counts the away time up.</summary>
        public void Tick()
        {
            var presence = session.Presence;
            if (!ReferenceEquals(presence, shown)) Rebuild(presence);
            if (rows.Count == 0) return;
            float since = Time.realtimeSinceStartup - session.PresenceReceivedAt;
            foreach (var (seat, text) in rows)
            {
                int s = seat.awaySeconds + (int)since;
                text.text = "Waiting for <b>" + Escape(seat.name) + "</b> to rejoin  <color=#8A93A6>" + (s / 60) + ":" + (s % 60).ToString("00") + "</color>";
            }
        }

        void Rebuild(PresenceMessage presence)
        {
            shown = presence;
            rows.Clear();
            Ui.Clear(root);
            var away = presence == null || session.GameOver != null
                ? new List<PresenceSeat>()
                : presence.seats.Where(s => !s.connected && !s.conceded && s.seat != presence.you).ToList();
            root.gameObject.SetActive(away.Count > 0);
            root.SetAsLastSibling(); // over the board (dialogs opened later still go on top)
            foreach (var seat in away)
            {
                var row = Ui.Rect(root, "Away " + seat.seat);
                Ui.HRow(row, 14, 2, TextAnchor.MiddleCenter);
                Ui.Size(row, -1, 40);
                var text = Ui.Text(row, "", 17, Theme.Text, TextAlignmentOptions.MidlineLeft);
                text.textWrappingMode = TextWrappingModes.NoWrap;
                Ui.Size(text, 380, 36);
                rows.Add((seat, text));
                if (!presence.canConcedeAway) continue;
                int number = seat.seat;
                Button concede = null;
                concede = Ui.Button(row, "Concede for them", () =>
                {
                    // The first click asks, the second concedes their seat (they lose; the game goes on without them).
                    var label = concede.GetComponentInChildren<TextMeshProUGUI>();
                    if (label.text != "Really concede?") { label.text = "Really concede?"; return; }
                    session.ConcedeFor(number);
                    concede.interactable = false;
                }, 15, "Concede for " + number);
                Ui.Size(concede, 170, 36);
            }
        }

        static string Escape(string s) => (s ?? "").Replace("<", "<noparse><</noparse>");
    }
}
