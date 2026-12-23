using System;
using System.IO;
using System.Linq;
using MTGFabric.Engine;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace MTGFabric.UI
{
    /// <summary>Campaign, beside its door: carry on an adventure, begin a new one, or join a friend's.</summary>
    public sealed partial class MenuScreen
    {
        /// <summary>Host the exact selected checkpoint; null is an explicit request to create a separate run.</summary>
        public Action<Campaign.RunCheckpoint> CampaignHost;
        /// <summary>Read-only local save library supplied by the app.</summary>
        public Func<Campaign.RunCatalog> CampaignSaves;
        public Action PrepareBoosters;
        /// <summary>Campaign: join a friend's run (hosts, port, join code, name). Set by the app.</summary>
        public Action<string, int, string, string> CampaignJoin;

        RectTransform campaignPage, campaignSlab, campaignBody, campaignJoin;
        Button newRun, firstCampaignResume, joinRun;
        TMP_InputField campaignInvite;
        TextMeshProUGUI campaignNotice;

        void BuildCampaign()
        {
            campaignPage = Ui.Stretch(Ui.Rect(root, "Campaign page"));
            Juice.Appear(campaignPage.gameObject, 0.985f);
            campaignSlab = GateSlab(campaignPage, "Campaign", out campaignBack);
            campaignBody = Ui.Stretch(Ui.Rect(campaignSlab, "Adventures"));
            campaignBody.SetSiblingIndex(campaignBack.transform.GetSiblingIndex());
            campaignNotice = Say(campaignSlab, "", 20, Flat.Problem, Pad + 170, SlabHeight - 100, SlabWidth - 2 * Pad - 170 - 340, 60, name: "Save library status");
            campaignNotice.textWrappingMode = TextWrappingModes.Normal;

            campaignJoin = JoinBand(campaignSlab, out campaignInvite);
            joinRun = Flat.Quiet(campaignJoin, "Join", JoinCampaign, "Join run");
            Put(joinRun, Pad + 676, 62, SlabWidth - 2 * Pad - 676, 60);
            campaignInvite.onValueChanged.AddListener(_ => { Notice(""); PaintCampaignMain(); });
        }

        const float JoinHeight = 206;

        /// <summary>A campaign's invite is taken here: it leads to a friend's campaign, not to a table.</summary>
        RectTransform JoinBand(RectTransform slab, out TMP_InputField field)
        {
            var band = Ui.Rect(slab, "Join a friend");
            Put(band, 0, 146, SlabWidth, JoinHeight);
            Head(band, "Join a friend's campaign", 28, Pad, 0, 500, 48);
            field = Input(band, "Paste an invite link", false);
            field.name = "Invite link";
            field.textComponent.fontSize = ((TextMeshProUGUI)field.placeholder).fontSize = 22;
            Put(field, Pad, 62, 660, 60);
            var help = Flat.Quiet(band, "How to connect", () => OnlineHelp.Show(canvasRoot), "How to connect");
            help.GetComponentInChildren<TextMeshProUGUI>().fontSize = 22;
            Put(help, SlabWidth - Pad - 220, 0, 220, 48);
            Flat.Rule(band, 170, SlabWidth - 2 * Pad);
            return band;
        }

        void Notice(string words, bool problem = true)
        {
            campaignNotice.text = words;
            campaignNotice.color = problem ? Flat.Problem : Flat.Dim;
        }

        void DrawCampaign()
        {
            Ui.Clear(campaignBody);
            firstCampaignResume = null;
            Notice("");
            campaignJoin.gameObject.SetActive(mode.WithFriends);
            Campaign.RunCatalog catalog = null;
            try { catalog = CampaignSaves?.Invoke(); }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { }
            bool usable = catalog != null && !catalog.SlotsDirectoryUnavailable;
            if (!usable) Notice(catalog == null ? "Your saved campaigns can't be read." : "Some saved campaigns can't be read right now.");

            bool any = catalog != null && catalog.Checkpoints.Count > 0;
            float first = mode.WithFriends ? JoinHeight + 154 : 152, bottom = SlabHeight - 140; // under the invite link
            float top = first; // of the new adventure
            if (any)
            {
                top = bottom - 156;
                var list = Ui.ScrollList(campaignBody, "Saved adventures", out var scroll);
                Put(scroll, Pad, first, SlabWidth - 2 * Pad, top - first - 24);
                scroll.GetComponent<Image>().color = Color.clear;
                var column = list.GetComponent<VerticalLayoutGroup>();
                column.spacing = 12;
                bool scrolls = catalog.Checkpoints.Count * 124 - 12 > top - first - 24;
                column.padding = new RectOffset(0, scrolls ? 20 : 0, 0, 0);
                foreach (var checkpoint in catalog.Checkpoints
                             .OrderBy(c => c.Availability == Campaign.RunCheckpointAvailability.Resumable ? 0 : 1)
                             .ThenByDescending(c => c.LastWriteUtc ?? DateTime.MinValue))
                    DrawCheckpoint(list, checkpoint);
            }

            // A new adventure: how hard, then go. With no saves it has the whole slab.
            Head(campaignBody, "New campaign", 32, Pad, top, 460, 56);
            newRun = Flat.Quiet(campaignBody, "Start", () => { if (newRun.interactable) CampaignHost?.Invoke(null); }, "New run");
            newRun.interactable = usable;
            DrawDifficulties(top + 64, any ? 92 : Mathf.Min(470, bottom - top - 64));
            PaintCampaignMain();
        }

        /// <summary>One main button: joining once there is a link, else the newest adventure, else a new one.</summary>
        void PaintCampaignMain()
        {
            bool link = mode.WithFriends && campaignInvite.text.Trim().Length > 0;
            joinRun.interactable = link;
            Craft.Paint(joinRun, link ? Craft.Kind.Main : Craft.Kind.Quiet).GetComponentInChildren<TextMeshProUGUI>().color = link ? Flat.OnJade : Flat.Dim;
            if (firstCampaignResume != null) Craft.Paint(firstCampaignResume, link ? Craft.Kind.Quiet : Craft.Kind.Main);
            // Beside another main button it is an ordinary one, in the same corner.
            bool main = !link && firstCampaignResume == null;
            Craft.Paint(newRun, main ? Craft.Kind.Main : Craft.Kind.Quiet).GetComponentInChildren<TextMeshProUGUI>().fontSize = main ? 32 : 24;
            Ui.SetLabel(newRun, main ? "Start" : "Start new");
            if (main) Put(newRun, SlabWidth - Pad - 320, SlabHeight - 110, 320, 76);
            else Put(newRun, SlabWidth - Pad - 200, SlabHeight - 100, 200, 60);
        }

        /// <summary>A new run's difficulty (saved): each hero's starting health and the fights the team may lose. A resumed run keeps its own.</summary>
        void DrawDifficulties(float y, float height)
        {
            var row = Ui.Rect(campaignBody, "Campaign difficulty");
            Put(row, Pad, y, SlabWidth - 2 * Pad, height);
            string current = PlayerPrefs.GetString("CampaignDifficulty", "Medium");
            var levels = Campaign.CampaignRules.Difficulties.ToList();
            float width = (SlabWidth - 2 * Pad - 14 * (levels.Count - 1)) / levels.Count;
            for (int i = 0; i < levels.Count; i++)
            {
                string level = levels[i];
                int lives = Campaign.CampaignRules.Lives(level);
                var b = BigChoice(row, level, Icons.Game(Icons.Heart) + " " + Campaign.CampaignRules.StartingHp(level) + " health   " + Icons.Game(Icons.Shield) + " " + lives + (lives == 1 ? " life" : " lives"),
                    current == level, i * (width + 14), 0, width, height, () =>
                    {
                        PlayerPrefs.SetString("CampaignDifficulty", level);
                        UnityEngine.Object.Destroy(row.gameObject);
                        row.gameObject.SetActive(false);
                        DrawDifficulties(y, height);
                        foreach (var again in campaignBody.Find("Campaign difficulty") == null ? new Button[0] : campaignBody.GetComponentsInChildren<Button>())
                            if (again.name == "Button " + level) FocusModeControl(again);
                    }, "campaign", i + 1);
                Tooltip.Attach(b.GetComponent<Image>(), Tip(level, $"Heroes start with {Campaign.CampaignRules.StartingHp(level)} health. The team can lose {lives} {(lives == 1 ? "fight" : "fights")}."));
            }
        }

        /// <summary>Stay with the saved adventures on a failed create or resume; never start a different run automatically.</summary>
        public void CampaignHostProblem(string message)
        {
            DrawCampaign();
            Notice(message);
        }

        void DrawCheckpoint(RectTransform list, Campaign.RunCheckpoint checkpoint)
        {
            bool resumable = checkpoint.Availability == Campaign.RunCheckpointAvailability.Resumable;
            bool broken = checkpoint.Availability == Campaign.RunCheckpointAvailability.Unavailable;
            var row = Ui.Panel(list, "Adventure " + checkpoint.Id, new Color(1, 1, 1, .05f), false).rectTransform;
            Ui.Size(row, -1, 112);
            const float width = 600;
            string title = broken ? "Damaged save" : resumable ? $"Act {checkpoint.Act} · {CheckpointStage(checkpoint)}" : CheckpointStage(checkpoint);
            Head(row, title, 26, 24, 14, width, 36).color = resumable ? Flat.Ivory : Flat.Dim;
            string party = string.Join(", ", checkpoint.Party.Select(hero => hero.Name));
            string detail = broken ? CheckpointProblem(checkpoint.Problem)
                : string.Join(" · ", new[] { party, checkpoint.Difficulty, checkpoint.Floor + " cleared" }.Where(x => !string.IsNullOrEmpty(x)));
            Say(row, detail, 20, Flat.Dim, 24, 50, width, 26);
            if (checkpoint.LastWriteUtc.HasValue)
                Say(row, checkpoint.LastWriteUtc.Value.ToLocalTime().ToString("d MMMM, HH:mm"), 18, Theme.Hex("#A3A99F"), 24, 76, width, 24);
            var button = Flat.Quiet(row, resumable ? "Continue" : broken ? "Can't open" : "Finished", () =>
            {
                if (resumable) CampaignHost?.Invoke(checkpoint);
            }, "Resume adventure " + checkpoint.Id);
            button.interactable = resumable;
            if (!resumable)
            {
                // Nothing to press: only words, without the stone of a button.
                button.image.color = Color.clear;
                var words = button.GetComponentInChildren<TextMeshProUGUI>();
                words.color = Flat.Dim;
                words.fontStyle = FontStyles.Normal;
                words.fontSize = 22;
                words.alignment = TextAlignmentOptions.Right;
            }
            var rt = (RectTransform)button.transform;
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(1, .5f);
            rt.anchoredPosition = new Vector2(-20, 0);
            rt.sizeDelta = new Vector2(196, 62);
            if (resumable && firstCampaignResume == null) firstCampaignResume = button;
        }

        static string CheckpointStage(Campaign.RunCheckpoint checkpoint)
        {
            switch (checkpoint.Status)
            {
                case Campaign.RunState.Status.Lobby: return "In the lobby";
                case Campaign.RunState.Status.Map: return "On the map";
                case Campaign.RunState.Status.Fight: return checkpoint.EncounterEnemy ?? "Fight";
                case Campaign.RunState.Status.Reward: return "Rewards";
                case Campaign.RunState.Status.Room: return checkpoint.Room == Campaign.Encounter.Kinds.Shop ? "Shop"
                    : checkpoint.Room == Campaign.Encounter.Kinds.Campfire ? "Campfire" : "Encounter";
                case Campaign.RunState.Status.Won: return "Victory";
                case Campaign.RunState.Status.Lost: return "Defeat";
                default: return "Checkpoint";
            }
        }

        static string CheckpointProblem(Campaign.RunCheckpointProblem problem)
        {
            switch (problem)
            {
                case Campaign.RunCheckpointProblem.Unreadable: return "This save can't be read.";
                case Campaign.RunCheckpointProblem.InvalidSave: return "This save is damaged.";
                case Campaign.RunCheckpointProblem.UnsupportedVersion: return "This save needs a newer version of the game.";
                case Campaign.RunCheckpointProblem.UnsafeLocation: return "The save folder can't be used.";
                default: return "This save can't be continued.";
            }
        }

        void JoinCampaign()
        {
            if (!mode.WithFriends || !campaignJoin.gameObject.activeInHierarchy) return;
            var decoded = InviteCode.Decode(InviteLink.Find(campaignInvite.text), out string error);
            if (decoded == null || decoded.Addresses.Count == 0)
            {
                Notice(error ?? "The invite link has no address.");
                return;
            }
            Notice("");
            string name = Game.MyProfile.Name.Length > 0 ? Game.MyProfile.Name : "Friend";
            CampaignJoin?.Invoke(string.Join(",", decoded.Addresses.OrderBy(InviteCode.Rank).Select(a => a.ToString())),
                decoded.Port, decoded.JoinCode, name);
        }
    }
}
