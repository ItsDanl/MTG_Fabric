using System;
using System.Linq;
using MTGFabric.App;
using MTGFabric.Game;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace MTGFabric.UI
{
    /// <summary>The host's list of friends, over the lobby's seats: one press invites someone. Someone new gets a link.</summary>
    public sealed class InvitePanel
    {
        const float Width = 760, RowHeight = 118;

        readonly RectTransform root, list;
        readonly FriendTables friends;
        readonly Action closed;
        string shown;
        string removing;

        public InvitePanel(Transform parent, FriendTables friends, Func<Button, bool> copyLink, Action closed)
        {
            this.friends = friends;
            this.closed = closed;
            var dim = Ui.Panel(parent, "Invite friends", new Color(0.02f, 0.025f, 0.022f, 0.8f));
            root = Ui.Stretch(dim.rectTransform);
            Ui.Clickable(root.gameObject, Close); // beside the panel
            var frame = Flat.Panel(root, "Frame", Flat.Raised, raycast: true);
            frame.anchorMin = new Vector2(0.5f, 0);
            frame.anchorMax = new Vector2(0.5f, 1);
            frame.sizeDelta = new Vector2(Width, -160);
            var panel = Ui.Stretch(Flat.Textured(Ui.Panel(frame, "Panel", Flat.PanelColor, false), Flat.PanelColor).rectTransform, 2, 2, 2, 2);
            Flat.Across(Flat.Title(panel, "Invite", 44, TextAlignmentOptions.Center), 30, 60);
            Flat.Rule(panel, 112, 420);
            list = Ui.ScrollList(panel, "Friends", out var scroll);
            Ui.Stretch((RectTransform)scroll.transform, 24, 150, 24, 146);
            Flat.Rule(panel, 0, 640);
            var rule = (RectTransform)panel.GetChild(panel.childCount - 1);
            rule.anchorMin = rule.anchorMax = new Vector2(0.5f, 0);
            rule.anchoredPosition = new Vector2(0, 128);
            Flat.AcrossBottom(Flat.Title(panel, "Invite with a link", 30, TextAlignmentOptions.MidlineLeft), 34, 58, 48, 340);
            Button copy = null;
            copy = Flat.Quiet(panel, "Copy invite link", () => copyLink(copy), "Copy invite link");
            var rt = (RectTransform)copy.transform;
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(1, 0);
            rt.sizeDelta = new Vector2(270, 58);
            rt.anchoredPosition = new Vector2(-48, 34);
            MenuScreen.Marble(frame);
            Juice.Appear(frame.gameObject);
            Tick();
        }

        public void Close()
        {
            if (root == null) return;
            root.gameObject.SetActive(false);
            UnityEngine.Object.Destroy(root.gameObject);
            closed?.Invoke();
        }

        /// <summary>Every frame: redraws when someone's game opened or closed, or they sat down.</summary>
        public void Tick()
        {
            if (root == null) return;
            string now = friends.Version + "/" + removing + "/" + string.Concat(friends.Book.People.Select(p => friends.InMenu(p) ? "1" : "0"));
            if (now == shown) return;
            shown = now;
            Ui.Clear(list);
            foreach (var f in friends.Book.People.OrderBy(p => friends.AtTable(p) ? 2 : friends.InMenu(p) ? 0 : 1)) Row(f);
        }

        void Row(Friends.Friend f)
        {
            var row = Ui.Rect(list, "Friend " + f.Name);
            Ui.Size(row, -1, RowHeight);
            row.gameObject.AddComponent<Image>().color = Color.clear; // for the hover
            var face = Ui.Rect(row, "Face");
            Flat.At(face, 0, 0, RowHeight, RowHeight);
            PlayerBanner.Portrait(face, f.Profile?.picture?.card ?? "Command Tower", f.Profile?.border, 72, new Vector2(0, -RowHeight / 2));
            Flat.Across(Flat.Title(row, f.Name, 30, TextAlignmentOptions.BottomLeft, "Name"), 16, 44, 140, 330);
            bool here = friends.AtTable(f), open = friends.InMenu(f);
            Flat.Across(Flat.Line(row, here ? "In your game" : open ? "In the menu" : "Not in the game", 22, open && !here ? Flat.Jade : Flat.Dim, name: "Where"), 62, 32, 140, 330);
            if (here) return;
            if (friends.IsInvited(f))
            {
                var done = Flat.Line(row, "Invited", 25, Flat.Jade, TextAlignmentOptions.Center, "Invited");
                done.fontStyle = FontStyles.Bold;
                Right(done, 24, 160);
                Flat.Tick(done, Flat.Jade);
            }
            else Right(Flat.Quiet(row, "Invite", () => { Sfx.Play("confirm"); friends.Invite(f); }, "Invite " + f.Name), 24, 160);
            var forget = Flat.Quiet(row, removing == f.Key ? "Sure?" : "Remove", () =>
            {
                if (removing != f.Key) { removing = f.Key; return; }
                removing = null;
                friends.Forget(f);
            }, "Remove " + f.Name);
            forget.GetComponent<Image>().color = Color.clear;
            forget.GetComponentInChildren<TextMeshProUGUI>().color = removing == f.Key ? Flat.Problem : Flat.Dim;
            Right(forget, 196, 120);
            var hover = row.gameObject.AddComponent<ShowOnHover>();
            hover.Target = forget.gameObject;
            hover.Left = () => removing = null;
            forget.gameObject.SetActive(removing == f.Key);
        }

        static void Right(Component c, float x, float width)
        {
            var rt = (RectTransform)c.transform;
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(1, 0.5f);
            rt.sizeDelta = new Vector2(width, 58);
            rt.anchoredPosition = new Vector2(-x, 0);
        }
    }
}
