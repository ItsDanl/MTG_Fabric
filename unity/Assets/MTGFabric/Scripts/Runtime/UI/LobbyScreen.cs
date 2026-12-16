using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using MTGFabric.Cards;
using MTGFabric.Game;
using MTGFabric.Protocol;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace MTGFabric.UI
{
    /// <summary>
    /// Before an online game: everyone waits here. The table's seats (who joined, their deck and commander, ready or
    /// not), your own deck to pick, READY, and for the host the invite code to copy. The game starts when every seat
    /// is taken and everyone is ready, or when the host presses START once everyone here is ready (friends can keep
    /// joining until then). The engine decides; this screen only shows and sends.
    /// </summary>
    public sealed class LobbyScreen
    {
        readonly RectTransform root, seats, decks, inviteRow;
        readonly TextMeshProUGUI title, sub, hint, inviteText, inviteLabel;
        readonly Image actionRail;
        readonly Outline inviteEdge;
        readonly ColorBlock legacyStartColors;
        readonly Button readyButton, copyButton, startButton;
        readonly LobbyChatView chat;
        readonly string repoRoot;
        readonly Func<string> invite;   // the host's invite code ("" while it's being made); null for players who joined
        readonly Action leave;
        GameSession session;
        LobbyMessage shown;
        string myDeck;
        bool ready, sentFirst, commanderPaint;
        CommanderLobbyStyle.PrimaryAction actionEmphasis;

        public bool Visible => root.gameObject.activeSelf;

        public LobbyScreen(Transform canvas, string repoRoot, Func<string> invite, Action leave)
        {
            this.repoRoot = repoRoot;
            this.invite = invite;
            this.leave = leave;
            var bg = Ui.Panel(canvas, "Lobby", Color.white);
            bg.sprite = Theme.TableSurface();
            root = Ui.Stretch(bg.rectTransform);
            Stage.Layer(root, 85); // over the table and its views until the game starts (under the Esc menu)

            title = Ui.Text(root, "LOBBY", 40, Theme.Gold, TextAlignmentOptions.Center);
            if (Theme.Display != null) title.font = Theme.Display;
            title.characterSpacing = 14;
            Ui.Anchor(title.rectTransform, 0, 0.88f, 1, 0.97f);
            Ui.Flourishes(title, 220);
            sub = Ui.Text(root, "", 18, Theme.TextDim, TextAlignmentOptions.Center);
            Ui.Anchor(sub.rectTransform, 0, 0.84f, 1, 0.885f);

            // Start with the shared baseline; the authoritative Commander invite may opt into its own paint.
            inviteRow = Ui.Round(Ui.Panel(root, "Invite", new Color(0.03f, 0.04f, 0.06f, 0.9f))).rectTransform;
            Ui.Anchor(inviteRow, 0.3f, 0.75f, 0.7f, 0.83f);
            inviteEdge = inviteRow.gameObject.AddComponent<Outline>();
            inviteEdge.effectColor = new Color(Theme.Gold.r, Theme.Gold.g, Theme.Gold.b, 0.4f);
            inviteLabel = LiteralText(inviteRow, "Private invite", 16, Theme.TextDim, TextAlignmentOptions.MidlineLeft, "Invite label");
            TopSpan(inviteLabel.rectTransform, 22, 206, 9, 21);
            inviteLabel.gameObject.SetActive(false);
            inviteText = Ui.Text(inviteRow, "", 26, Theme.Gold, TextAlignmentOptions.MidlineLeft);
            Ui.Stretch(inviteText.rectTransform, 24, 0, 220, 0);
            inviteText.textWrappingMode = TextWrappingModes.NoWrap;
            inviteText.overflowMode = TextOverflowModes.Ellipsis;
            copyButton = Ui.Primary(Ui.Button(inviteRow, "Copy invite", () =>
            {
                string code = invite?.Invoke();
                if (string.IsNullOrEmpty(code)) return;
                GUIUtility.systemCopyBuffer = code;
                Ui.SetLabel(copyButton, "Copied");
                Sfx.Play("confirm");
            }, 18, "Copy invite"));
            var crt = (RectTransform)copyButton.transform;
            crt.anchorMin = crt.anchorMax = crt.pivot = new Vector2(1, 0.5f);
            crt.sizeDelta = new Vector2(190, 52);
            crt.anchoredPosition = new Vector2(-12, 0);

            // The table's seats.
            seats = Ui.Rect(root, "Seats");
            Ui.Anchor(seats, 0.04f, 0.4f, 0.96f, 0.73f);
            Ui.HRow(seats, 30, 0, TextAnchor.MiddleCenter);

            // Your deck: tiles in a row you can scroll.
            var head = Ui.Text(root, "YOUR DECK", 14, Theme.TextDim, TextAlignmentOptions.Bottom, "Heading");
            head.characterSpacing = 10;
            Ui.Anchor(head.rectTransform, 0, 0.36f, 1, 0.39f);
            var view = Ui.Rect(root, "Decks View");
            Ui.Anchor(view, 0.04f, 0.13f, 0.96f, 0.36f);
            view.gameObject.AddComponent<RectMask2D>();
            var scroll = view.gameObject.AddComponent<ScrollRect>();
            scroll.vertical = false;
            scroll.scrollSensitivity = Ui.ScrollSpeed;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            view.gameObject.AddComponent<Image>().color = Color.clear;
            decks = Ui.Rect(view, "Decks");
            decks.anchorMin = new Vector2(0, 0);
            decks.anchorMax = new Vector2(0, 1);
            decks.pivot = new Vector2(0, 0.5f);
            Ui.HRow(decks, 16, 6, TextAnchor.MiddleLeft);
            decks.gameObject.AddComponent<ContentSizeFitter>().horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
            scroll.content = decks;

            // Bottom action rail: visual separation only; the existing controls keep their hit areas.
            actionRail = Ui.Round(Ui.Panel(root, "Lobby action rail", Theme.Panel, false));
            Ui.Anchor(actionRail.rectTransform, 0.012f, 0.015f, 0.988f, 0.113f);
            actionRail.gameObject.SetActive(false);
            var back = Ui.Button(root, "Leave", () => leave?.Invoke(), 20, "Leave lobby");
            Theme.Ghost(back);
            var brt = (RectTransform)back.transform;
            brt.anchorMin = brt.anchorMax = brt.pivot = new Vector2(0, 0);
            brt.sizeDelta = new Vector2(180, 64);
            brt.anchoredPosition = new Vector2(40, 30);
            hint = Ui.Text(root, "", 17, Theme.TextDim, TextAlignmentOptions.Center);
            Ui.Anchor(hint.rectTransform, 0.25f, 0.03f, 0.75f, 0.11f);
            readyButton = Ui.Primary(Ui.Button(root, "READY", ToggleReady, 30, "Ready"));
            var rrt = (RectTransform)readyButton.transform;
            rrt.anchorMin = rrt.anchorMax = rrt.pivot = new Vector2(1, 0);
            rrt.sizeDelta = new Vector2(300, 84);
            rrt.anchoredPosition = new Vector2(-40, 30);
            readyButton.GetComponentInChildren<TextMeshProUGUI>().characterSpacing = 14;
            // START (host): appears next to READY once everyone here is ready; seats nobody took are left out.
            startButton = Ui.Button(root, Icons.Game(Icons.CrossedSwords) + "  START", () =>
            {
                if (session == null) return;
                session.SendLobbyStart();
                startButton.interactable = false;
                UpdateActionEmphasis();
                Sfx.Play("confirm");
            }, 30, "Start game");
            legacyStartColors = startButton.colors;
            startButton.GetComponent<Image>().color = Theme.Hex("#4CC38A");
            var srt = (RectTransform)startButton.transform;
            srt.anchorMin = srt.anchorMax = srt.pivot = new Vector2(1, 0);
            srt.sizeDelta = new Vector2(300, 84);
            srt.anchoredPosition = new Vector2(-360, 30);
            startButton.GetComponentInChildren<TextMeshProUGUI>().characterSpacing = 14;
            Tooltip.Attach(startButton.GetComponent<Image>(), "<b>Start with the players here</b>\n<color=#C9CED8>Empty seats are left out. Without it, the game starts by itself when every seat is taken and everyone is ready.</color>");
            startButton.gameObject.SetActive(false);
            chat = new LobbyChatView(root);
            root.gameObject.SetActive(false);
        }

        /// <summary>Every frame while connecting: shows the lobby when the engine sends one, hides it once the game has a state.</summary>
        public void Tick(GameSession s)
        {
            bool want = s != null && s.Lobby != null && s.State == null && s.FatalError == null;
            chat.Tick(want ? s : null);
            if (!want)
            {
                if (Visible) root.gameObject.SetActive(false);
                session = null;
                shown = null;
                return;
            }
            if (session != s) { session = s; ready = false; sentFirst = false; }
            ApplyCommanderPaint(CommanderLobbyStyle.AppliesTo(s.Lobby.mode));
            if (!Visible) { root.gameObject.SetActive(true); root.SetAsLastSibling(); }
            // The invite code can arrive after the lobby (the router check): keep its row current.
            string code = invite?.Invoke(); // null: you joined (no invite to share); "": still being made
            inviteRow.gameObject.SetActive(code != null);
            bool invitePending = string.IsNullOrEmpty(code);
            inviteText.text = !invitePending ? code : commanderPaint ? "Preparing the invite code…" :
                "<color=#8A93A6>Preparing the invite code...</color>";
            if (commanderPaint) inviteText.color = invitePending ? Theme.TextDim : Theme.Text;
            copyButton.interactable = !string.IsNullOrEmpty(code);
            if (!ReferenceEquals(s.Lobby, shown)) { shown = s.Lobby; Redraw(); }
        }

        // A small optional drawer keeps the existing seat and readiness layout intact.
        sealed class LobbyChatView
        {
            readonly Button toggle, send;
            readonly RectTransform panel;
            readonly TMP_InputField draft;
            readonly TextMeshProUGUI transcript, status;
            readonly ScrollRect scroll;
            GameSession session;
            int revision = -1;

            public LobbyChatView(RectTransform parent)
            {
                toggle = Ui.Button(parent, "Chat", Toggle, 18, "Lobby chat toggle");
                Ui.Anchor(toggle.GetComponent<RectTransform>(), 0.79f, 0.75f, 0.96f, 0.83f);

                panel = Ui.Round(Ui.Panel(parent, "Lobby chat", new Color(0.04f, 0.055f, 0.08f, 0.98f))).rectTransform;
                Ui.Anchor(panel, 0.62f, 0.15f, 0.96f, 0.73f);
                var column = Ui.Rect(panel, "Chat column");
                Ui.Stretch(column, 12, 10, 12, 10);
                Ui.VCol(column, 7, 0);
                Ui.Size(Ui.Text(column, "Lobby chat", 22, Theme.Gold), -1, 26);
                var history = Ui.Rect(column, "Chat history");
                Ui.Size(history, -1, 44, -1, 1);
                var rows = Ui.ScrollList(history, "Chat messages", out scroll);
                Ui.Stretch(scroll.GetComponent<RectTransform>());
                transcript = Ui.Text(rows, "", 16, Theme.Text);
                transcript.richText = false;
                transcript.parseCtrlCharacters = false;
                transcript.overflowMode = TextOverflowModes.Overflow;

                status = Ui.Text(column, "", 14, Theme.TextDim);
                status.richText = false;
                Ui.Size(status, -1, 21);
                var composer = Ui.Rect(column, "Chat composer");
                Ui.HRow(composer, 7, 0);
                Ui.Size(composer, -1, 44);
                var input = TMP_DefaultControls.CreateInputField(new TMP_DefaultControls.Resources());
                input.name = "Lobby chat draft";
                input.transform.SetParent(composer, false);
                input.GetComponent<Image>().color = new Color(0.15f, 0.21f, 0.28f, 1);
                Ui.Size(input.GetComponent<RectTransform>(), 0, 42, 1);
                draft = input.GetComponent<TMP_InputField>();
                draft.lineType = TMP_InputField.LineType.SingleLine;
                draft.characterLimit = ProtocolParser.LobbyChatTextLimit;
                draft.richText = false;
                draft.textComponent.richText = false;
                draft.textComponent.parseCtrlCharacters = false;
                draft.textComponent.color = Theme.Text;
                if (Theme.Body != null)
                {
                    draft.textComponent.font = Theme.Body;
                    if (draft.placeholder is TMP_Text placeholderFont) placeholderFont.font = Theme.Body;
                }
                if (draft.placeholder is TMP_Text placeholder)
                {
                    placeholder.text = "Say something…";
                    placeholder.color = Theme.TextDim;
                }
                draft.onValidateInput = (_, _, c) => c == '\\' || char.IsControl(c) || c == '\u2028' || c == '\u2029' ? '\0' : c;
                draft.onSubmit.AddListener(_ => Submit());
                send = Ui.Primary(Ui.Button(composer, "Send", Submit, 16, "Send lobby chat"));
                Ui.Size(send, 78, 42);
                SetVisible(false);
                toggle.gameObject.SetActive(false);
            }

            public void Tick(GameSession active)
            {
                var current = active?.LobbyChatAvailable == true ? active : null;
                if (session != current)
                {
                    session = current;
                    revision = -1;
                    SetVisible(false);
                    draft.SetTextWithoutNotify("");
                    transcript.text = "";
                    status.text = "";
                    toggle.gameObject.SetActive(current != null);
                }
                if (session == null || !panel.gameObject.activeSelf || revision == session.LobbyChatRevision) return;
                Draw(scroll.verticalNormalizedPosition <= 0.03f);
            }

            void Toggle()
            {
                if (session == null || !session.LobbyChatAvailable) return;
                bool opening = !panel.gameObject.activeSelf;
                SetVisible(opening);
                if (opening) Draw(true);
            }

            void SetVisible(bool visible)
            {
                if (!visible && draft.isFocused) draft.DeactivateInputField();
                panel.gameObject.SetActive(visible);
                Ui.SetLabel(toggle, visible ? "Close chat" : "Chat");
            }

            void Draw(bool scrollToEnd)
            {
                revision = session.LobbyChatRevision;
                transcript.text = string.Join("\n", session.LobbyChat.Select(line => $"{line.name} (seat {line.seat}): {line.text}"));
                if (scrollToEnd)
                {
                    LayoutRebuilder.ForceRebuildLayoutImmediate(scroll.content);
                    scroll.verticalNormalizedPosition = 0;
                }
                draft.interactable = send.interactable = session.LobbyChatReady;
                status.text = !session.LobbyChatReady ? "Connecting to lobby chat…" : session.LobbyChatStatus switch
                {
                    "invalid" => "Use one line of plain text without backslashes.",
                    "rateLimited" => "Wait a moment before sending again.",
                    _ => "",
                };
            }

            void Submit()
            {
                if (session?.LobbyChatReady != true || !panel.gameObject.activeSelf) return;
                string value = draft.text;
                if (string.IsNullOrWhiteSpace(value)) return;
                if (!ProtocolParser.TryLobbyChatText(value, ProtocolParser.LobbyChatTextLimit, out string normalized))
                {
                    status.text = "Use one line of plain text without backslashes.";
                    return;
                }
                if (session.SendLobbyChat(normalized))
                {
                    draft.SetTextWithoutNotify("");
                    status.text = "";
                }
                else status.text = "Could not send. Try again in a moment.";
            }
        }

        List<string> MyDecks() =>
            DeckLibrary.List(repoRoot).Where(d => DeckLegality.Playable(d, repoRoot) && (Preferences.DevMode || !DeckLegality.IsDevDeck(d, repoRoot))).ToList();

        void Redraw()
        {
            var lobby = shown;
            var mine = lobby.seats.FirstOrDefault(x => x.seat == lobby.you);
            ready = mine != null && mine.ready;
            bool overlord = lobby.mode != null && lobby.mode.IndexOf("Overlord", StringComparison.OrdinalIgnoreCase) >= 0;
            sub.text = overlord ? "Eldrazi Overlord  ·  your team against the boss" : "Commander  ·  free-for-all";

            // Seats.
            Ui.Clear(seats);
            foreach (var seat in lobby.seats) Seat(seat, seat.seat == lobby.you);

            // My decks (the first time: the deck you last played is sent, so READY is one click away).
            var list = MyDecks();
            if (myDeck == null || !list.Contains(myDeck))
            {
                string last = PlayerPrefs.GetString("MyDeck", null);
                myDeck = list.Contains(last) ? last : list.FirstOrDefault();
            }
            if (!sentFirst && myDeck != null) { sentFirst = true; SendDeck(myDeck); }
            Ui.Clear(decks);
            foreach (string d in list)
            {
                string file = d;
                DeckTile(file, file == myDeck, () =>
                {
                    if (file == myDeck) return;
                    myDeck = file;
                    PlayerPrefs.SetString("MyDeck", file);
                    SendDeck(file); // the engine marks you not ready again: a new deck, a new "ready"
                    Redraw();
                });
            }

            bool host = invite?.Invoke() != null;
            int empty = lobby.seats.Count(x => !x.ai && !x.connected && (x.name ?? "").StartsWith("Waiting"));
            int notReady = lobby.seats.Count(x => !x.ai && x.connected && !x.ready);
            if (notReady == 0 && empty == 0) hint.text = "Everyone is ready. Starting...";
            else if (lobby.canStart)
                hint.text = host ? "Everyone here is ready  ·  START now, or wait for more players"
                                 : "Everyone here is ready  ·  waiting for the host to start";
            else if (notReady > 0) hint.text = "Waiting for everyone to be ready  ·  " + notReady + " to go";
            else hint.text = "Waiting for players to join. Send them the invite code.";
            bool showStart = host && lobby.canStart && empty > 0;
            if (showStart && !startButton.gameObject.activeSelf) Juice.Punch(startButton.transform);
            startButton.gameObject.SetActive(showStart);
            startButton.interactable = true;
            Ui.SetLabel(readyButton, ready ? "NOT READY" : "READY");
            readyButton.interactable = myDeck != null;
            if (commanderPaint) UpdateActionEmphasis();
            else readyButton.GetComponent<Image>().color = ready ? new Color(0.62f, 0.62f, 0.62f) : Color.white;
        }

        void SendDeck(string file)
        {
            try
            {
                var model = DeckModel.Load(file);
                session?.SendLobbyDeck(File.ReadAllText(file), model.Name, model.Commanders.FirstOrDefault()?.Name, CommanderBracket.Estimate(model).level);
            }
            catch (Exception e) { Debug.LogWarning("[MTG Fabric] Lobby deck: " + e.Message); }
        }

        void ToggleReady()
        {
            if (session == null || myDeck == null) return;
            ready = !ready;
            session.SendReady(ready);
            Sfx.Play(ready ? "confirm" : "click");
            Ui.SetLabel(readyButton, ready ? "NOT READY" : "READY");
            UpdateActionEmphasis();
        }

        void UpdateActionEmphasis()
        {
            if (!commanderPaint) return;
            var next = CommanderLobbyStyle.Primary(ready, readyButton.interactable,
                startButton.gameObject.activeSelf, startButton.interactable);
            if (next == actionEmphasis) return;
            actionEmphasis = next;
            PaintAction(readyButton, next == CommanderLobbyStyle.PrimaryAction.Ready);
            PaintAction(startButton, next == CommanderLobbyStyle.PrimaryAction.Start);
        }

        void ApplyCommanderPaint(bool enabled)
        {
            if (commanderPaint == enabled) return;
            commanderPaint = enabled;
            actionEmphasis = CommanderLobbyStyle.PrimaryAction.None;
            title.text = enabled ? "Lobby" : "LOBBY";
            title.color = enabled ? Theme.Text : Theme.Gold;
            title.fontSize = enabled ? 52 : 40;
            title.characterSpacing = enabled ? 4 : 14;
            Ui.Flourishes(title, enabled ? 152 : 220, enabled ? 18 : 22);

            actionRail.gameObject.SetActive(enabled);
            inviteLabel.gameObject.SetActive(enabled);
            inviteRow.GetComponent<Image>().color = enabled ? Theme.Panel : new Color(0.03f, 0.04f, 0.06f, 0.9f);
            inviteEdge.effectColor = enabled ? Theme.Steel : new Color(Theme.Gold.r, Theme.Gold.g, Theme.Gold.b, 0.4f);
            inviteText.richText = inviteText.parseCtrlCharacters = !enabled;
            inviteText.fontStyle = enabled ? FontStyles.Bold : FontStyles.Normal;
            inviteText.fontSize = enabled ? 25 : 26;
            inviteText.color = enabled ? Theme.Text : Theme.Gold;
            var copy = (RectTransform)copyButton.transform;
            copy.sizeDelta = enabled ? new Vector2(174, 50) : new Vector2(190, 52);
            copy.anchoredPosition = new Vector2(enabled ? -16 : -12, 0);

            hint.fontSize = enabled ? 21 : 17;
            hint.alignment = enabled ? TextAlignmentOptions.MidlineLeft : TextAlignmentOptions.Center;
            var readyLabel = readyButton.GetComponentInChildren<TextMeshProUGUI>();
            var startLabel = startButton.GetComponentInChildren<TextMeshProUGUI>();
            readyLabel.fontSize = startLabel.fontSize = enabled ? 26 : 30;
            if (enabled)
            {
                TopSpan(inviteText.rectTransform, 22, 206, 32, 40);
                Ui.Anchor(hint.rectTransform, 0, 0.03f, 1, 0.10f);
                hint.rectTransform.offsetMin = new Vector2(236, 0);
                hint.rectTransform.offsetMax = new Vector2(-680, 0);
                PaintAction(copyButton, false);
                PaintAction(readyButton, false);
                PaintAction(startButton, false);
            }
            else
            {
                Ui.Stretch(inviteText.rectTransform, 24, 0, 220, 0);
                Ui.Anchor(hint.rectTransform, 0.25f, 0.03f, 0.75f, 0.11f);
                Ui.Primary(copyButton);
                copyButton.GetComponentInChildren<TextMeshProUGUI>().characterSpacing = 0;
                Ui.Primary(readyButton);
                var startFace = startButton.GetComponent<Image>();
                Ui.Round(startFace);
                startFace.pixelsPerUnitMultiplier = 1;
                startFace.color = Theme.Hex("#4CC38A");
                startButton.colors = legacyStartColors;
                startLabel.color = Theme.Text;
                startLabel.fontStyle = FontStyles.Normal;
                startLabel.characterSpacing = readyLabel.characterSpacing = 14;
            }
        }

        static void PaintAction(Button button, bool primary)
        {
            Metalwork.Apply(button, primary ? Metalwork.Finish.Gold : Metalwork.Finish.Steel);
            var text = button.GetComponentInChildren<TextMeshProUGUI>();
            text.color = primary ? Theme.OnGold : Theme.Text;
            text.fontStyle = primary ? FontStyles.Bold : FontStyles.Normal;
            text.characterSpacing = primary ? 2 : 1;
            // Retain a distinct selected/keyboard tint, independent of the progression role.
            var colors = button.colors;
            colors.selectedColor = primary ? new Color(1f, 0.98f, 0.91f) : new Color(0.90f, 0.97f, 1f);
            button.colors = colors;
        }

        static TextMeshProUGUI LiteralText(Transform parent, string text, float size, Color color,
            TextAlignmentOptions alignment, string name)
        {
            var label = Ui.Text(parent, text, size, color, alignment, name);
            label.richText = false;
            label.parseCtrlCharacters = false;
            label.textWrappingMode = TextWrappingModes.NoWrap;
            label.overflowMode = TextOverflowModes.Ellipsis;
            return label;
        }

        static void TopSpan(RectTransform rt, float left, float right, float top, float height)
        {
            rt.anchorMin = new Vector2(0, 1);
            rt.anchorMax = Vector2.one;
            rt.offsetMin = new Vector2(left, -top - height);
            rt.offsetMax = new Vector2(-right, -top);
        }

        /// <summary>A recessed nameplate: commander art first, then fixed rows for player, deck and state.</summary>
        void Seat(LobbySeat s, bool me)
        {
            if (!commanderPaint) { LegacySeat(s, me); return; }
            const float width = 210, height = 312, portrait = 142;
            var cell = Ui.Rect(seats, "Seat " + s.seat);
            Ui.Size(cell, width, height);
            bool empty = !s.ai && !s.connected && (s.name ?? "").StartsWith("Waiting");
            var state = CommanderLobbyStyle.SeatStatus(s.ai, empty, s.ready, !string.IsNullOrEmpty(s.deckName));
            bool seatReady = state == CommanderLobbyStyle.SeatState.Ready;
            Color readyInk = Theme.Hex(CommanderLobbyStyle.ReadyInk);
            Color edge = seatReady ? Theme.Hex("#436872") : me ? Theme.Hex("#6A5D46") : Theme.Steel;

            var rim = Ui.Round(Ui.Panel(cell, "Seat rim", edge, false)).rectTransform;
            rim.anchorMin = rim.anchorMax = rim.pivot = new Vector2(0.5f, 0.5f);
            rim.sizeDelta = new Vector2(width, height);
            var plate = Ui.Round(Ui.Panel(rim, "Recessed seat", empty ? Theme.Background : Theme.Panel, false)).rectTransform;
            Ui.Stretch(plate, 1, 1, 1, 1);

            var seatNumber = LiteralText(plate, "Seat " + s.seat, 17, Theme.TextDim, TextAlignmentOptions.Center, "Seat number");
            TopSpan(seatNumber.rectTransform, 14, 14, 12, 20);
            var ring = Ui.Panel(plate, "Ring", edge, false);
            ring.sprite = Theme.Circle;
            var rt = ring.rectTransform;
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 1);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = new Vector2(portrait, portrait);
            rt.anchoredPosition = new Vector2(0, -109);
            var face = Ui.Panel(ring.transform, "Face", Theme.Background, false);
            face.sprite = Theme.Circle;
            face.rectTransform.anchorMin = face.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
            face.rectTransform.sizeDelta = new Vector2(portrait - 6, portrait - 6);
            face.gameObject.AddComponent<Mask>();
            var placeholder = Ui.Text(face.transform, empty ? "?" : s.ai ? "AI" : Icons.Game(Icons.Cards),
                40, Theme.TextDim, TextAlignmentOptions.Center);
            Ui.Stretch(placeholder.rectTransform);
            var art = Ui.Rect(face.transform, "Art").gameObject.AddComponent<RawImage>();
            Ui.Stretch(art.rectTransform);
            art.raycastTarget = false;
            art.enabled = false;
            if (!string.IsNullOrEmpty(s.commander))
                CardImages.Instance.Get(s.commander, null, tex =>
                {
                    if (art == null || tex == null) return;
                    art.texture = tex;
                    art.uvRect = new Rect(0.19f, 0.445f, 0.62f, 0.445f);
                    art.enabled = true;
                });

            string player = me ? "You" : CommanderLobbyStyle.DisplayLabel(s.name, "Player " + s.seat);
            var name = LiteralText(plate, player, 24, Theme.Text, TextAlignmentOptions.Center, "Player name");
            name.fontStyle = FontStyles.Bold;
            TopSpan(name.rectTransform, 13, 13, 191, 32);
            var deck = LiteralText(plate, CommanderLobbyStyle.DisplayLabel(s.deckName), 18, Theme.TextDim, TextAlignmentOptions.Center, "Deck name");
            TopSpan(deck.rectTransform, 13, 13, 224, 26);

            var rule = Ui.Panel(plate, "Inlay seam", Theme.Steel, false);
            TopSpan(rule.rectTransform, 20, 20, 257, 1);
            var chip = Ui.Round(Ui.Panel(plate, "Readiness inlay",
                Theme.Hex(seatReady ? CommanderLobbyStyle.ReadyInlay : CommanderLobbyStyle.QuietInlay), false));
            TopSpan(chip.rectTransform, 13, s.bracket > 0 ? 72 : 13, 267, 30);
            var status = LiteralText(chip.transform, CommanderLobbyStyle.StatusLabel(state), 18,
                seatReady ? readyInk : Theme.Hex(CommanderLobbyStyle.QuietInk), TextAlignmentOptions.Center, "Readiness");
            status.fontStyle = FontStyles.Bold;
            Ui.Stretch(status.rectTransform, 4, 0, 4, 0);
            if (s.bracket > 0)
            {
                var bracket = LiteralText(plate, $"Est. B{s.bracket}", 16, Theme.TextDim, TextAlignmentOptions.MidlineRight, "Bracket estimate");
                TopSpan(bracket.rectTransform, 145, 13, 267, 30);
            }
        }

        void LegacySeat(LobbySeat s, bool me)
        {
            float ring = 150;
            var cell = Ui.Rect(seats, "Seat " + s.seat);
            Ui.Size(cell, ring + 60, ring + 120);
            bool empty = !s.ai && !s.connected && (s.name ?? "").StartsWith("Waiting");
            var r = Ui.Panel(cell, "Ring", s.ready ? Theme.Hex("#4CC38A") : empty ? new Color(1, 1, 1, 0.12f) : Theme.Steel);
            r.sprite = Theme.Circle;
            var rt = r.rectTransform;
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = new Vector2(ring, ring);
            rt.anchoredPosition = new Vector2(0, 40);
            var face = Ui.Panel(r.transform, "Face", new Color(0.08f, 0.1f, 0.13f), false);
            face.sprite = Theme.Circle;
            face.rectTransform.anchorMin = face.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
            face.rectTransform.sizeDelta = new Vector2(ring - 10, ring - 10);
            face.gameObject.AddComponent<Mask>();
            var art = Ui.Rect(face.transform, "Art").gameObject.AddComponent<RawImage>();
            Ui.Stretch(art.rectTransform);
            art.raycastTarget = false;
            art.enabled = false;
            if (!string.IsNullOrEmpty(s.commander))
                CardImages.Instance.Get(s.commander, null, tex =>
                {
                    if (art == null) return;
                    art.texture = tex;
                    art.uvRect = new Rect(0.19f, 0.445f, 0.62f, 0.445f);
                    art.enabled = true;
                });
            else
            {
                var q = Ui.Text(face.transform, empty ? "?" : s.ai ? "AI" : Icons.Game(Icons.Cards), 44, Theme.TextDim, TextAlignmentOptions.Center);
                Ui.Stretch(q.rectTransform);
                q.raycastTarget = false;
            }
            string state = s.ai ? "<color=#8A93A6>Computer</color>"
                : empty ? "<color=#8A93A6>Waiting to join</color>"
                : s.ready ? "<color=#4CC38A>Ready</color>"
                : string.IsNullOrEmpty(s.deckName) ? "<color=#E5A04D>Choosing a deck</color>" : "<color=#E5A04D>Not ready</color>";
            var label = Ui.Text(cell, "<b>" + (me ? "You" : s.name) + "</b>\n<size=15><color=#C9CED8>" + (s.deckName ?? "") + "</color></size>\n<size=15>" + state + (s.bracket > 0 ? $"  /  Est. B{s.bracket}" : "") + "</size>",
                18, me ? Theme.Gold : Theme.Text, TextAlignmentOptions.Top, "Label");
            label.rectTransform.anchorMin = new Vector2(0, 0.5f);
            label.rectTransform.anchorMax = new Vector2(1, 0.5f);
            label.rectTransform.pivot = new Vector2(0.5f, 1);
            label.rectTransform.sizeDelta = new Vector2(0, 90);
            label.rectTransform.anchoredPosition = new Vector2(0, 40 - ring / 2 - 10);
            label.raycastTarget = false;
        }

        /// <summary>One of your decks: commander card, literal deck name, and a distinct selected marker.</summary>
        void DeckTile(string file, bool selected, Action click)
        {
            DeckModel model;
            try { model = DeckModel.Load(file); } catch { return; }
            const float w = 130, h = 182;
            var cell = Ui.Rect(decks, "Deck " + model.Name);
            Ui.Size(cell, w + 16, h + 44);
            if (selected)
            {
                var glow = Ui.Rect(cell, "Glow holder");
                glow.anchorMin = glow.anchorMax = glow.pivot = new Vector2(0.5f, 1);
                glow.sizeDelta = new Vector2(w, h);
                glow.anchoredPosition = new Vector2(0, -4);
                Color accent = commanderPaint ? Theme.Hex(CommanderLobbyStyle.ReadyInk) : Theme.Gold;
                accent.a = commanderPaint ? 0.29f : 0.8f;
                Ui.Glow(glow, accent, commanderPaint ? 9 : 18).sprite = Theme.Soft;
            }
            var frame = Ui.Panel(cell, "Frame", commanderPaint ? Theme.Panel : new Color(0.1f, 0.12f, 0.16f));
            Ui.RoundCorners(frame, w);
            var fr = frame.rectTransform;
            fr.anchorMin = fr.anchorMax = fr.pivot = new Vector2(0.5f, 1);
            fr.sizeDelta = new Vector2(w, h);
            fr.anchoredPosition = new Vector2(0, -4);
            var art = Ui.Rect(frame.transform, "Art").gameObject.AddComponent<RawImage>();
            Ui.Stretch(art.rectTransform);
            art.raycastTarget = false;
            art.enabled = false;
            var commander = model.Commanders.FirstOrDefault();
            if (commander != null)
                CardImages.Instance.Get(commander.Name, commander.Printing, tex =>
                {
                    if (art == null) return;
                    art.texture = tex;
                    art.enabled = true;
                    if (!selected) art.color = new Color(0.72f, 0.72f, 0.75f);
                });
            var estimate = CommanderBracket.Estimate(model);
            var chip = Ui.Round(Ui.Panel(frame.transform, "Bracket", Theme.Hex("#112635"))).rectTransform;
            Ui.Anchor(chip, 0, 0, 1, 0);
            chip.offsetMin = new Vector2(4, 4);
            chip.offsetMax = new Vector2(-4, 30);
            Ui.Stretch(Ui.Text(chip, CommanderBracket.Label(estimate.level), 15, Theme.Hex("#87F3DC"), TextAlignmentOptions.Center).rectTransform);
            Tooltip.Attach(chip.GetComponent<Image>(), estimate.reason);
            if (commanderPaint && selected)
            {
                var chosen = Ui.Round(Ui.Panel(frame.transform, "Selected deck inlay",
                    Theme.Hex(CommanderLobbyStyle.ReadyInlay), false));
                TopSpan(chosen.rectTransform, 49, 5, 6, 23);
                var mark = LiteralText(chosen.transform, "Selected", 15,
                    Theme.Hex(CommanderLobbyStyle.ReadyInk), TextAlignmentOptions.Center, "Selected deck");
                Ui.Stretch(mark.rectTransform, 4, 0, 4, 0);
            }
            var label = commanderPaint
                ? LiteralText(cell, CommanderLobbyStyle.DisplayLabel(model.Name, "Unnamed deck"), 18, Theme.Text, TextAlignmentOptions.Bottom, "Name")
                : Ui.Text(cell, model.Name, 15, selected ? Theme.Gold : Theme.Text, TextAlignmentOptions.Bottom, "Name");
            label.textWrappingMode = TextWrappingModes.NoWrap;
            label.overflowMode = TextOverflowModes.Ellipsis;
            Ui.Anchor(label.rectTransform, 0, 0, 1, 0);
            label.rectTransform.pivot = new Vector2(0.5f, 0);
            label.rectTransform.sizeDelta = new Vector2(0, 30);
            label.raycastTarget = false;
            Juice.HoverGrow(cell.gameObject, 1.05f);
            cell.gameObject.AddComponent<Image>().color = Color.clear;
            Ui.Clickable(cell.gameObject, click);
        }
    }
}
