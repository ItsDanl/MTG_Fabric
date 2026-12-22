using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using MTGFabric.Engine;
using MTGFabric.Game;
using MTGFabric.Protocol;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace MTGFabric.UI
{
    /// <summary>
    /// "Dan invites you": who asks, and one button to join. Opened by a clicked invite link, a pasted one, or a friend
    /// who invites you by name. Nothing is joined until you press Join.
    /// </summary>
    public sealed class InviteCard
    {
        const float Width = 500, Height = 770;

        readonly RectTransform root, card;
        readonly Action<List<string>, int, string, string> join; // addresses, port, code, your name
        readonly Func<bool> busy;                                // you're in a game or a lobby now
        readonly Action help;
        InviteCode.Invite invite;
        Task<TableInfo> asking;
        TMP_InputField nameField;

        /// <summary>The host this invite came from, when a friend sent it by name.</summary>
        public string HostId { get; private set; }
        public bool Visible => root.gameObject.activeSelf;
        static InviteCard current;
        /// <summary>An invite waits for an answer: keys belong to it, not to the game behind.</summary>
        public static bool IsOpen => current != null && current.root != null && current.Visible;

        public InviteCard(Transform canvas, Action<List<string>, int, string, string> join, Func<bool> busy, Action help)
        {
            current = this;
            this.join = join;
            this.busy = busy;
            this.help = help;
            root = Stage.Layer(Ui.Stretch(Ui.Panel(canvas, "Invitation", new Color(0.02f, 0.025f, 0.022f, 0.86f)).rectTransform), 93);
            var frame = Flat.Panel(root, "Frame", Flat.Ivory, raycast: true); // it waits for your answer
            frame.anchorMin = frame.anchorMax = frame.pivot = new Vector2(0.5f, 0.5f);
            frame.sizeDelta = new Vector2(Width, Height);
            card = Ui.Stretch(Flat.Panel(frame, "Card", Flat.PanelColor), 3, 3, 3, 3);
            Juice.Appear(frame.gameObject);
            root.gameObject.SetActive(false);
        }

        /// <summary>An invite as a code or link: asks that game who is there, then shows them. False with a reason if it isn't one.</summary>
        public bool Open(string text, out string error)
        {
            var decoded = InviteCode.Decode(InviteLink.Find(text), out error);
            if (decoded == null) return false;
            if (decoded.Addresses.Count == 0) { error = "This invite has no address."; return false; }
            invite = decoded;
            HostId = null;
            Ask();
            return true;
        }

        /// <summary>A friend's game invites you by name.</summary>
        public void Open(Friends.Host host, TableInfo table)
        {
            invite = new InviteCode.Invite { Port = host.Port, JoinCode = table.code };
            foreach (string a in host.Addresses) if (System.Net.IPAddress.TryParse(a, out var ip)) invite.Addresses.Add(ip);
            HostId = host.Id;
            asking = null;
            Show();
            ShowHost(table);
        }

        public void Close()
        {
            asking = null;
            root.gameObject.SetActive(false);
            EscapeMenu.MarkClosed(); // the key that closed it must not also act behind it
        }

        void Show()
        {
            Ui.Clear(card);
            nameField = null;
            root.gameObject.SetActive(true);
            root.SetAsLastSibling();
        }

        void Ask()
        {
            Show();
            Message("Looking for the table", null);
            Foot("Cancel");
            asking = TableLook.WithCode(Addresses(null), invite.Port, invite.JoinCode);
        }

        /// <summary>Every frame: the answer comes from a background thread.</summary>
        public void Tick()
        {
            if (!Visible || asking == null || !asking.IsCompleted) return;
            var table = asking.Status == TaskStatus.RanToCompletion ? asking.Result : null;
            asking = null;
            Show();
            if (table == null) Fail("Can't reach this table", "Is the game still open on the other PC?\nIn different homes, you both need Tailscale.");
            else if (table.Refused != null) Fail("You can't join this table", table.Refused);
            else ShowHost(table);
        }

        /// <summary>Home network first; the address that answered before all others.</summary>
        List<string> Addresses(string answered) =>
            new[] { answered }.Where(a => a != null).Concat(invite.Addresses.OrderBy(InviteCode.Rank).Select(a => a.ToString())).Distinct().ToList();

        void ShowHost(TableInfo table)
        {
            string host = CommanderLobbyStyle.DisplayLabel(table.name, "");
            PlayerBanner.Head(card, table.profile, host.Length > 0 ? host + " invites you" : "You're invited", "", "Command Tower", Width - 6);
            bool full = !table.Old && table.open == 0;
            if (MyProfile.Name.Length == 0 && !full) // the first time: friends should know who sits down
            {
                nameField = Flat.Input(card, "Your name", MyProfile.MaxName);
                Flat.Across(nameField, PlayerBanner.HeadHeight - 6, 56, 40, 40);
            }
            var go = Flat.Main(card, full ? "The table is full" : busy() ? "Leave and join" : "Join", () =>
            {
                string name = nameField != null ? nameField.text.Trim() : "";
                if (name.Length > 0) MyProfile.Name = name;
                var to = Addresses(table.Address);
                Close();
                Sfx.Play("confirm");
                join(to, invite.Port, invite.JoinCode, MyProfile.Name.Length > 0 ? MyProfile.Name : "Friend");
            }, "Accept invite");
            Flat.AcrossBottom(go, 72, 92, 40, 40);
            Flat.SetUsable(go, !full);
            Foot(full ? "Close" : "Not now");
        }

        void Fail(string title, string why)
        {
            Message(title, why);
            var again = Flat.Main(card, "Try again", Ask, "Ask again");
            Flat.AcrossBottom(again, 136, 92, 40, 40);
            Flat.AcrossBottom(Flat.Quiet(card, "How to connect", () => help(), "How to connect"), 72, 54, 40, 40);
            Foot("Close");
        }

        void Message(string title, string why)
        {
            PlayerBanner.EmptyMark(card, new Vector2(0, -190), true);
            var t = Flat.Title(card, title, 40, TextAlignmentOptions.Center);
            t.enableAutoSizing = true;
            t.fontSizeMin = 24;
            t.fontSizeMax = 40;
            Flat.Across(t, 330, 56, 20, 20);
            Flat.Rule(card, 412, 300);
            if (why == null) return;
            var line = Flat.Line(card, why, 24, Flat.Ivory, TextAlignmentOptions.Top, "Why");
            line.textWrappingMode = TextWrappingModes.Normal;
            Flat.Across(line, 440, 90, 30, 30);
        }

        void Foot(string label)
        {
            var no = Flat.Quiet(card, label, Close, "Close invite");
            no.GetComponent<Image>().color = Color.clear;
            Flat.AcrossBottom(no, 10, 52, 40, 40);
        }
    }
}
