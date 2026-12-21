using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using MTGFabric.Cards;
using MTGFabric.Game;
using MTGFabric.Protocol;
using TMPro;
using UnityEngine;
using UnityEngine.TextCore;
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
        readonly string repoRoot;
        readonly Func<string> invite;   // the host's invite code ("" while it's being made); null for players who joined
        readonly Action leave;
        readonly Dictionary<TextMeshProUGUI, List<OTL_FeatureTag>> originalTypeFeatures =
            new Dictionary<TextMeshProUGUI, List<OTL_FeatureTag>>();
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

            // STRUCTURE: a header band like the menu's pages: what this table is (title and mode) on the left, the
            // invite to share on the right; then the seats; then your deck; then the action bar (leave, hint, ready).
            title = Ui.Text(root, "LOBBY", 40, Theme.Text, TextAlignmentOptions.BottomLeft);
            if (Theme.Display != null) title.font = Theme.Display;
            title.characterSpacing = 14;
            Ui.Anchor(title.rectTransform, 0.04f, 0.9f, 0.52f, 0.97f);
            sub = Ui.Text(root, "", 18, Theme.TextDim, TextAlignmentOptions.TopLeft);
            Ui.Anchor(sub.rectTransform, 0.04f, 0.85f, 0.52f, 0.895f);
            var headerRule = Ui.Panel(root, "Header rule", new Color(Theme.Gold.r, Theme.Gold.g, Theme.Gold.b, 0.45f), false).rectTransform;
            Ui.Anchor(headerRule, 0.04f, 0.835f, 0.96f, 0.835f);
            headerRule.sizeDelta = new Vector2(0, 1);

            // Start with the shared baseline; the authoritative Commander invite may opt into its own paint.
            inviteRow = Ui.Round(Ui.Panel(root, "Invite", new Color(0.036f, 0.042f, 0.039f, 0.9f))).rectTransform;
            Ui.Anchor(inviteRow, 0.56f, 0.86f, 0.96f, 0.96f);
            inviteEdge = inviteRow.gameObject.AddComponent<Outline>();
            inviteEdge.effectColor = new Color(Theme.Gold.r, Theme.Gold.g, Theme.Gold.b, 0.4f);
            inviteLabel = LiteralText(inviteRow, "Private invite", 16, Theme.TextDim, TextAlignmentOptions.MidlineLeft, "Invite label");
            // Keep the baseline space for Copy, including its right-pivoted hover expansion.
            TopSpan(inviteLabel.rectTransform, 22, 220, 9, 21);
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
            var head = Ui.Text(root, "YOUR DECK", 14, Theme.TextDim, TextAlignmentOptions.BottomLeft, "Heading");
            head.characterSpacing = 10;
            Ui.Anchor(head.rectTransform, 0.04f, 0.36f, 0.96f, 0.39f);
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
            Ui.Anchor(actionRail.rectTransform, 0, 0, 1, 0.12f);
            actionRail.sprite = null; // flat bar across the foot, always shown
            actionRail.color = new Color(Theme.Panel.r, Theme.Panel.g, Theme.Panel.b, 0.92f);
            var back = Ui.Button(root, "Leave", () => leave?.Invoke(), 20, "Leave lobby");
            Theme.Ghost(back);
            var brt = (RectTransform)back.transform;
            brt.anchorMin = brt.anchorMax = brt.pivot = new Vector2(0, 0);
            brt.sizeDelta = new Vector2(180, 64);
            brt.anchoredPosition = new Vector2(40, 30);
            hint = Ui.Text(root, "", 17, Theme.TextDim, TextAlignmentOptions.MidlineLeft);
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
            Tooltip.Attach(startButton.GetComponent<Image>(), "<b>Start with the players here</b>\n<color=#D6CEBF>Empty seats are left out. Without it, the game starts by itself when every seat is taken and everyone is ready.</color>");
            startButton.gameObject.SetActive(false);
            root.gameObject.SetActive(false);
        }

        /// <summary>Every frame while connecting: shows the lobby when the engine sends one, hides it once the game has a state.</summary>
        public void Tick(GameSession s)
        {
            bool want = s != null && s.Lobby != null && s.State == null && s.FatalError == null;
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
            bool selected = myDeck != null && list.Contains(myDeck);
            if (!selected || !commanderPaint || mine == null || !mine.connected || mine.ai)
                session.ClearLocalLobbyBackdrop();
            if (!selected)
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
            if (commanderPaint)
                hint.text = CommanderLobbyStyle.ProgressLabel(lobby.canStart, host, lobby.seats.Count(CommanderLobbyStyle.IsVacant), notReady,
                    lobby.seats.Any(x => !x.ai && !x.connected && !CommanderLobbyStyle.IsVacant(x)));
            else if (notReady == 0 && empty == 0) hint.text = "Everyone is ready. Starting...";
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
            session?.ClearLocalLobbyBackdrop();
            var slots = commanderPaint ? CommanderDeckBackdrop.Local : null;
            bool sameHostSlot = slots?.TakeInitialHostSlot(session, file) == true;
            var initialRevision = session?.LocalHostSleeveRevision;
            if (session != null)
            {
                session.LocalHostSleeveRevision = null;
                if (slots == null) session.LocalHostDeckSlot = null;
            }
            try
            {
                var snapshot = CommanderDeckBackdrop.FileRevision.Read(file);
                bool sameHostRevision = sameHostSlot && snapshot.SamePhysicalRevision(initialRevision);
                var model = DeckModel.Parse(snapshot.Name, snapshot.Text);
                string commander = model.Commanders.FirstOrDefault()?.Name;
                int bracket = CommanderBracket.Estimate(model).level;
                double beforeSend = Latency.Clock;
                var publicStyle = session?.Hello?.seatCosmeticsV1 == true ? PublicCosmeticSelection.Read(file, snapshot) : null;
                bool sent = session?.SendLobbyDeck(snapshot.Text, model.Name, commander, bracket, publicStyle) == true;
                if (sent) slots?.BindVerifiedLobby(session, shown, file, snapshot, sent, beforeSend,
                    sameHostSlot, sameHostRevision);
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
            title.color = Theme.Text;
            title.fontSize = enabled ? 52 : 40;
            title.characterSpacing = enabled ? 0 : 14;
            SetCommanderKerning(title, enabled);
            SetCommanderKerning(sub, enabled);
            SetCommanderKerning(hint, enabled);
            actionRail.gameObject.SetActive(true);
            inviteLabel.gameObject.SetActive(enabled);
            var inviteFace = inviteRow.GetComponent<Image>();
            inviteFace.color = enabled ? Theme.Panel : new Color(0.036f, 0.042f, 0.039f, 0.9f);
            if (enabled) CommanderUiMaterial.Apply(inviteFace, inset: 8f);
            else CommanderUiMaterial.Clear(inviteFace);
            inviteEdge.effectColor = enabled ? Theme.Steel : new Color(Theme.Gold.r, Theme.Gold.g, Theme.Gold.b, 0.4f);
            inviteText.richText = inviteText.parseCtrlCharacters = !enabled;
            inviteText.fontStyle = enabled ? FontStyles.Bold : FontStyles.Normal;
            inviteText.fontSize = enabled ? 25 : 26;
            inviteText.color = enabled ? Theme.Text : Theme.Gold;

            hint.fontSize = enabled ? 21 : 17;
            hint.alignment = TextAlignmentOptions.MidlineLeft;
            var readyLabel = readyButton.GetComponentInChildren<TextMeshProUGUI>();
            var startLabel = startButton.GetComponentInChildren<TextMeshProUGUI>();
            readyLabel.fontSize = startLabel.fontSize = enabled ? 26 : 30;
            if (enabled)
            {
                TopSpan(inviteText.rectTransform, 22, 220, 32, 40);
                // Center the text on the existing Start/Ready row (bottom 30, height 84).
                Ui.Anchor(hint.rectTransform, 0, 0, 1, 0);
                hint.rectTransform.offsetMin = new Vector2(236, 30);
                hint.rectTransform.offsetMax = new Vector2(-680, 114);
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
            colors.selectedColor = primary ? new Color(1f, 0.98f, 0.91f) : new Color(0.99f, 0.952f, 0.886f);
            button.colors = colors;
        }

        void SetCommanderKerning(TextMeshProUGUI label, bool enabled)
        {
            if (enabled && !label.fontFeatures.Contains(OTL_FeatureTag.kern))
            {
                originalTypeFeatures[label] = label.fontFeatures;
                AddKerning(label);
            }
            else if (!enabled && originalTypeFeatures.TryGetValue(label, out var original))
            {
                label.fontFeatures = original;
                originalTypeFeatures.Remove(label);
            }
        }

        static void AddKerning(TextMeshProUGUI label)
        {
            if (!label.fontFeatures.Contains(OTL_FeatureTag.kern))
                label.fontFeatures = new List<OTL_FeatureTag>(label.fontFeatures) { OTL_FeatureTag.kern };
        }

        static TextMeshProUGUI LiteralText(Transform parent, string text, float size, Color color,
            TextAlignmentOptions alignment, string name)
        {
            var label = Ui.Text(parent, text, size, color, alignment, name);
            label.richText = false;
            label.parseCtrlCharacters = false;
            label.textWrappingMode = TextWrappingModes.NoWrap;
            label.overflowMode = TextOverflowModes.Ellipsis;
            AddKerning(label);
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
            bool empty = CommanderLobbyStyle.IsVacant(s);
            var state = CommanderLobbyStyle.SeatStatus(s.ai, empty, s.ready, !string.IsNullOrEmpty(s.deckName), s.connected);
            bool seatReady = state == CommanderLobbyStyle.SeatState.Ready;
            Color readyInk = Theme.Hex(CommanderLobbyStyle.ReadyInk);
            Color edge = seatReady ? Theme.Hex("#3F7A62") : me ? Theme.Hex("#3B4A44") : Theme.Steel;

            var rim = Ui.Round(Ui.Panel(cell, "Seat rim", edge, false)).rectTransform;
            rim.anchorMin = rim.anchorMax = rim.pivot = new Vector2(0.5f, 0.5f);
            rim.sizeDelta = new Vector2(width, height);
            var seatFace = Ui.Round(Ui.Panel(rim, "Recessed seat", empty ? Theme.Background : Theme.Panel, false));
            var plate = seatFace.rectTransform;
            Ui.Stretch(plate, 1, 1, 1, 1);
            CommanderUiMaterial.Apply(seatFace, inset: 8f);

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
            var placeholder = SeatPortraitFallback(face.transform, s, empty);
            var art = Ui.Rect(face.transform, "Art").gameObject.AddComponent<RawImage>();
            Ui.Stretch(art.rectTransform);
            art.raycastTarget = false;
            art.enabled = false;
            if (!string.IsNullOrEmpty(s.commander))
                CardImages.Instance.Get(s.commander, null, tex => ApplySeatPortrait(art, placeholder, tex));

            string player = me ? "You" : CommanderLobbyStyle.DisplayLabel(s.name, "Player " + s.seat);
            var name = LiteralText(plate, player, 24, Theme.Text, TextAlignmentOptions.MidlineLeft, "Player name");
            name.fontStyle = FontStyles.Bold;
            TopSpan(name.rectTransform, 13, 13, 191, 32);
            var deck = LiteralText(plate, CommanderLobbyStyle.DisplayLabel(s.deckName), 18, Theme.TextDim, TextAlignmentOptions.MidlineLeft, "Deck name");
            TopSpan(deck.rectTransform, 13, 13, 224, 26);

            var rule = Ui.Panel(plate, "Inlay seam", Theme.Steel, false);
            TopSpan(rule.rectTransform, 20, 20, 257, 1);
            var chip = Ui.Round(Ui.Panel(plate, "Readiness inlay",
                Theme.Hex(seatReady ? CommanderLobbyStyle.ReadyInlay : CommanderLobbyStyle.QuietInlay), false));
            TopSpan(chip.rectTransform, 13, s.bracket > 0 ? 72 : 13, 267, 30);
            var status = LiteralText(chip.transform, CommanderLobbyStyle.StatusLabel(state), 18,
                seatReady ? readyInk : Theme.Hex(CommanderLobbyStyle.QuietInk), TextAlignmentOptions.Baseline, "Readiness");
            status.fontStyle = FontStyles.Bold;
            // Both labels sit four units below the chip midpoint, regardless of their point sizes.
            Ui.Stretch(status.rectTransform, 4, -4, 4, 4);
            if (s.bracket > 0)
            {
                var bracket = LiteralText(plate, $"Est. B{s.bracket}", 16, Theme.TextDim, TextAlignmentOptions.BaselineRight, "Bracket estimate");
                TopSpan(bracket.rectTransform, 145, 13, 271, 30);
            }
        }

        static TextMeshProUGUI SeatPortraitFallback(Transform face, LobbySeat seat, bool empty)
        {
            string name = empty ? "" : CommanderLobbyStyle.DisplayLabel(seat.commander);
            if (name.Length == 0)
            {
                var glyph = Ui.Text(face, empty ? "?" : seat.ai ? "AI" : Icons.Game(Icons.Cards),
                    40, Theme.TextDim, TextAlignmentOptions.Center);
                Ui.Stretch(glyph.rectTransform);
                return glyph;
            }

            // Show the public commander identity until we actually have artwork. This doesn't
            // claim whether the art is loading or permanently absent. Keep ink inside the circle.
            var label = LiteralText(face, name, 18, Theme.Text, TextAlignmentOptions.Center, "Commander fallback");
            label.fontStyle = FontStyles.Bold;
            label.textWrappingMode = TextWrappingModes.Normal;
            var bounds = label.rectTransform;
            bounds.anchorMin = bounds.anchorMax = bounds.pivot = Vector2.one * .5f;
            bounds.anchoredPosition = Vector2.zero;
            bounds.sizeDelta = new Vector2(114, 44);
            return label;
        }

        static void ApplySeatPortrait(RawImage art, TextMeshProUGUI fallback, Texture2D texture)
        {
            // Ui.Clear can deactivate an old row one frame before its objects are destroyed.
            if (art == null || !art.gameObject.activeInHierarchy || texture == null) return;
            art.texture = texture;
            art.uvRect = new Rect(0.19f, 0.445f, 0.62f, 0.445f);
            art.enabled = true;
            if (fallback != null) fallback.enabled = false;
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
            var face = Ui.Panel(r.transform, "Face", new Color(0.09f, 0.103f, 0.096f), false);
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
            var label = Ui.Text(cell, "<b>" + (me ? "You" : s.name) + "</b>\n<size=15><color=#D6CEBF>" + (s.deckName ?? "") + "</color></size>\n<size=15>" + state + (s.bracket > 0 ? $"  /  Est. B{s.bracket}" : "") + "</size>",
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
            var frame = Ui.Panel(cell, "Frame", commanderPaint ? Theme.Panel : new Color(0.11f, 0.126f, 0.117f));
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
            var chip = Ui.Round(Ui.Panel(frame.transform, "Bracket", Theme.Hex("#1F2321"))).rectTransform;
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
