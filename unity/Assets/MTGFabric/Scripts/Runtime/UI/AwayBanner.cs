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
        const int InfoWidth = 380, InfoHeight = 36;
        readonly List<(PresenceSeat seat, TextMeshProUGUI text, bool clockOnly)> rows = new();
        PresenceMessage shown;
        bool shownCommander;

        public AwayBanner(RectTransform table, GameSession session)
        {
            this.session = session;
            root = Ui.Round(Ui.Panel(table, "Away banner", new Color(0.063f, 0.071f, 0.067f, 0.92f))).rectTransform;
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

        /// <summary>Keep a live timer; rebuild only when the visible presence or its layout changes.</summary>
        public void Tick() => Render(session.Presence, session.Hello, session.State, session.GameOver != null,
            Time.realtimeSinceStartup - session.PresenceReceivedAt);

        public static (PresenceMessage presence, bool commander) VisiblePresence(PresenceMessage presence,
            HelloMessage hello, StateMessage state, bool ended)
        {
            if (presence == null || ended || state?.gameOver == true) return (null, false);
            return (presence, CommanderSeatInlay.Applies(hello, state));
        }

        void Render(PresenceMessage presence, HelloMessage hello, StateMessage state, bool ended, float since)
        {
            var (visible, commander) = VisiblePresence(presence, hello, state, ended);
            if (!ReferenceEquals(visible, shown) || commander != shownCommander) Rebuild(visible, commander);
            if (rows.Count == 0) return;
            foreach (var (seat, text, clockOnly) in rows)
            {
                int s = seat.awaySeconds + (int)since;
                string clock = (s / 60) + ":" + (s % 60).ToString("00");
                text.text = clockOnly ? clock
                    : "Waiting for <b>" + Escape(seat.name) + "</b> to rejoin  <color=#8A93A6>" + clock + "</color>";
            }
        }

        void Rebuild(PresenceMessage presence, bool commander)
        {
            shown = presence;
            shownCommander = commander;
            rows.Clear();
            Ui.Clear(root);
            var away = presence == null
                ? new List<PresenceSeat>()
                : presence.seats.Where(s => !s.connected && !s.conceded && s.seat != presence.you).ToList();
            root.gameObject.SetActive(away.Count > 0);
            root.SetAsLastSibling(); // over the board (dialogs opened later still go on top)
            foreach (var seat in away)
            {
                var row = Ui.Rect(root, "Away " + seat.seat);
                Ui.HRow(row, 14, 2, TextAnchor.MiddleCenter);
                Ui.Size(row, -1, 40);
                if (commander) rows.Add((seat, CommanderInfo(row, seat.name, seat.seat), true));
                else
                {
                    var text = Ui.Text(row, "", 17, Theme.Text, TextAlignmentOptions.MidlineLeft);
                    text.textWrappingMode = TextWrappingModes.NoWrap;
                    Ui.Size(text, InfoWidth, InfoHeight);
                    rows.Add((seat, text, false));
                }
                if (!presence.canConcedeAway) continue;
                int number = seat.seat;
                bool namedSeat = commander && number > 0;
                string caption = namedSeat ? "Concede for seat " + number : "Concede for them";
                string confirm = namedSeat ? "Really concede seat " + number + "?" : "Really concede?";
                Button concede = null;
                concede = Ui.Button(row, caption, () =>
                {
                    // The first click asks, the second concedes their seat (they lose; the game goes on without them).
                    var label = concede.GetComponentInChildren<TextMeshProUGUI>();
                    if (label.text != confirm) { label.text = confirm; return; }
                    session.ConcedeFor(number);
                    concede.interactable = false;
                }, 15, "Concede for " + number);
                Ui.Size(concede, 170, 36);
            }
        }

        // Preserve the 380-unit info slot; never borrow the concede button's room.
        // The name can shorten, but neither it nor any TMP markup it contains may hide the status or clock.
        static TextMeshProUGUI CommanderInfo(Transform row, string displayName, int seatNumber)
        {
            const int StatusWidth = 126, ClockWidth = 60, Gutter = 12, SeatWidth = 46, SeatGap = 6;
            const int NameWidth = InfoWidth - StatusWidth - ClockWidth - 2 * Gutter;
            var info = Ui.Rect(row, "Commander rejoin info");
            Ui.Size(info, InfoWidth, InfoHeight);

            // Keep the protocol's stable seat number outside the ellipsized name.
            if (seatNumber > 0)
            {
                var seat = Ui.Text(info, "Seat " + seatNumber, 16, Theme.TextDim, TextAlignmentOptions.MidlineLeft, "Away seat");
                seat.fontStyle = FontStyles.Bold;
                seat.textWrappingMode = TextWrappingModes.NoWrap;
                Ui.Stretch(seat.rectTransform, 0, 0, InfoWidth - SeatWidth, 0);
            }
            var name = Ui.Text(info, "", 21, Theme.Text, TextAlignmentOptions.MidlineLeft, "Away player");
            name.fontStyle = FontStyles.Bold;
            name.richText = false;
            name.parseCtrlCharacters = true;
            name.textWrappingMode = TextWrappingModes.NoWrap;
            name.overflowMode = TextOverflowModes.Ellipsis;
            name.text = CommanderSeatType.EncodeName(displayName ?? "");
            Ui.Stretch(name.rectTransform, seatNumber > 0 ? SeatWidth + SeatGap : 0, 0, InfoWidth - NameWidth, 0);

            var status = Ui.Text(info, "Waiting to rejoin", 18, Theme.TextDim, TextAlignmentOptions.MidlineLeft, "Rejoin status");
            status.textWrappingMode = TextWrappingModes.NoWrap;
            Ui.Stretch(status.rectTransform, NameWidth + Gutter, 0, ClockWidth + Gutter, 0);

            var elapsed = Ui.Text(info, "", 21, Theme.Text, TextAlignmentOptions.MidlineRight, "Elapsed time");
            elapsed.fontStyle = FontStyles.Bold;
            elapsed.textWrappingMode = TextWrappingModes.NoWrap;
            elapsed.enableAutoSizing = true;
            elapsed.fontSizeMax = 21;
            elapsed.fontSizeMin = 11; // Keep the exact existing m:ss format even after 99 minutes.
            Ui.Stretch(elapsed.rectTransform, InfoWidth - ClockWidth, 0, 0, 0);
            return elapsed;
        }

        static string Escape(string s) => (s ?? "").Replace("<", "<noparse><</noparse>");
    }
}
