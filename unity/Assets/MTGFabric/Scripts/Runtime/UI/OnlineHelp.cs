using System;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using MTGFabric.Engine;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace MTGFabric.UI
{
    /// <summary>
    /// "Playing online": the three ways to connect side by side (same Wi-Fi, Tailscale, port forwarding), with this
    /// PC's own addresses filled in and buttons that open the right web pages. From the Esc menu and the multiplayer setups.
    /// Esc or Close shuts it.
    /// </summary>
    public sealed class OnlineHelp
    {
        readonly RectTransform root;
        readonly TextMeshProUGUI tailscaleStatus, routerStatus, firewallStatus;
        readonly Button firewallButton;
        static OnlineHelp instance;

        /// <summary>Set by the app: is the game allowed through Windows Firewall, and a way to allow it (asks Windows).</summary>
        public static Func<bool> FirewallOpen;
        public static Action AllowFirewall;

        public static bool IsOpen => instance != null && instance.root != null && instance.root.gameObject.activeSelf;

        public static void Show(Transform canvas)
        {
            if (instance == null || instance.root == null) instance = new OnlineHelp(canvas);
            instance.root.gameObject.SetActive(true);
            instance.root.SetAsLastSibling();
            instance.Refresh();
        }

        public static void Hide()
        {
            if (instance?.root == null || !instance.root.gameObject.activeSelf) return;
            instance.root.gameObject.SetActive(false);
            EscapeMenu.MarkClosed();
        }

        OnlineHelp(Transform canvas)
        {
            var dim = Ui.Panel(canvas, "Playing Online", new Color(0.01f, 0.013f, 0.012f, 0.96f));
            root = Stage.Layer(Ui.Stretch(dim.rectTransform), 95); // over the Esc menu it opens from
            Juice.Appear(root.gameObject);

            var title = Ui.Text(root, "Are you on the same Wi-Fi?", 38, Theme.Text, TextAlignmentOptions.MidlineLeft);
            if (Theme.Display != null) title.font = Theme.Display;
            Ui.Anchor(title.rectTransform, 0.04f, 0.901f, 0.96f, 0.977f);
            var guide = Ui.Text(root, "Start with the invite code on the same Wi-Fi. Playing from different homes? Start with Tailscale.",
                24, Theme.TextDim, TextAlignmentOptions.MidlineLeft);
            Ui.Anchor(guide.rectTransform, 0.04f, 0.852f, 0.96f, 0.905f);

            string port = ForgeServerSettings.HostPort + "–" + (ForgeServerSettings.HostPort + 1);

            Column(0.04f, 0.37f, Icons.Player, "Same Wi-Fi",
                "<b>1 · Host</b>\n" +
                "Open Play > Multiplayer. For Commander or Eldrazi Overlord, choose Host. For Campaign, choose Create Run or Resume. Send your invite code.\n\n" +
                "<b>2 · Friend</b>\n" +
                "Open the same mode. Paste the invite code under Join a friend, then choose Join.\n\n" +
                "<color=#BDB7A8>If you can’t connect, see Host troubleshooting below.</color>");

            var ts = Column(0.385f, 0.715f, Icons.Crown, "Different homes",
                "<b>1 · Both</b>  Install Tailscale and sign in.\n\n" +
                "<b>2 · Host</b>  In Machines, choose … next to this PC, then Share. Send the link.\n\n" +
                "<b>3 · Friend</b>  Accept the share link. The host then sends the invite code; the friend uses it to join.", inlineActions: true);
            tailscaleStatus = Status(ts, inline: true);
            var tsButtons = Buttons(ts, inline: true);
            Link(tsButtons, "1 · Get Tailscale", "https://tailscale.com/download");
            Link(tsButtons, "2 · Machines", "https://login.tailscale.com/admin/machines");

            var pf = Column(0.73f, 0.96f, Icons.Cog, "Advanced",
                "<b>Port forwarding · Host only</b>\n\n" +
                "Sign in to your router. Find Port forwarding (or NAT, Virtual server, Gaming).\n\n" +
                $"Forward <b>TCP {port}</b> to the PC address below. Friends install nothing.\n\n" +
                "<color=#BDB7A8>If your provider shares one public address between homes, use Tailscale.</color>", secondary: true);
            routerStatus = Status(pf);
            routerStatus.alignment = TextAlignmentOptions.MidlineLeft;
            routerStatus.fontSize = 18;
            var pfButtons = Buttons(pf);
            Ui.Size(Ui.Button(pfButtons, "Router page", () =>
            {
                var gateway = Gateway();
                if (gateway != null) Application.OpenURL("http://" + gateway);
            }, 17, "Router page"), 180, 44);

            // Bottom: the firewall (the usual reason friends can't connect) and Close.
            var bottom = Ui.Rect(root, "Bottom");
            Ui.Anchor(bottom, 0.04f, 0.035f, 0.96f, 0.137f);
            Ui.HRow(bottom, 18, 0, TextAnchor.MiddleLeft).childForceExpandWidth = false;
            var support = PopupSurface.Style(Ui.Panel(bottom, "Host troubleshooting", Theme.Panel, false)).rectTransform;
            Ui.Size(support, 0, -1, 1);
            Ui.HRow(support, 12, 12, TextAnchor.MiddleLeft).childForceExpandWidth = false;
            var supportCopy = Ui.Rect(support, "Host firewall guidance");
            Ui.Size(supportCopy, 0, -1, 1);
            Ui.VCol(supportCopy, 0, 0);
            var supportTitle = Ui.Text(supportCopy, "Host troubleshooting", 20, Theme.Text, TextAlignmentOptions.MidlineLeft);
            Ui.Size(supportTitle, -1, 30);
            firewallStatus = Ui.Text(supportCopy, "", 18, Theme.TextDim, TextAlignmentOptions.MidlineLeft);
            Ui.Size(firewallStatus, -1, 50);
            firewallButton = Ui.Button(support, "Allow through firewall", () =>
            {
                firewallButton.interactable = false;
                var allow = AllowFirewall;
                // Windows shows its admin prompt; the check after it runs off the main thread too.
                System.Threading.Tasks.Task.Run(() => { try { allow?.Invoke(); } catch (Exception) { } })
                    .ContinueWith(_ => MainThread.Post(() => { firewallButton.interactable = true; Refresh(); }));
            }, 18, "Allow firewall");
            Ui.Size(firewallButton, 280, 50);
            Theme.Ghost(firewallButton);
            var close = Ui.Button(bottom, "Close", Hide, 20, "Close");
            Theme.Ghost(close);
            Ui.Size(close, 200, 50);

            root.gameObject.SetActive(false);
        }

        void Refresh()
        {
            var tsAddress = Addresses().FirstOrDefault(IsTailscale);
            tailscaleStatus.text = tsAddress != null
                ? "<color=#4CC38A>●</color> This PC on Tailscale: <b>" + tsAddress + "</b>"
                : "<color=#E5A04D>●</color> Tailscale isn't running on this PC";
            var local = Addresses().FirstOrDefault(a => !IsTailscale(a));
            var gateway = Gateway();
            routerStatus.text = "This PC: <b>" + (local?.ToString() ?? "no network") + "</b>" +
                                (gateway != null ? "\nRouter: <b>" + gateway + "</b>" : "");
            // The firewall check runs netsh (about a second): in the background, shown when known.
            firewallStatus.text = "";
            firewallButton.gameObject.SetActive(false);
            var check = FirewallOpen;
            if (check == null) return;
            System.Threading.Tasks.Task.Run(() =>
            {
                bool open;
                try { open = check(); } catch (Exception) { return; }
                MainThread.Post(() =>
                {
                    if (root == null) return;
                    firewallStatus.text = open
                        ? "<color=#4CC38A>●</color> Windows Firewall: allowed"
                        : "<color=#E5A04D>●</color> Windows Firewall: not allowed yet (needed to host)";
                    firewallButton.gameObject.SetActive(!open && AllowFirewall != null);
                });
            });
        }

        RectTransform Column(float x0, float x1, string icon, string heading, string steps, bool inlineActions = false, bool secondary = false)
        {
            var card = Ui.Panel(root, heading, secondary ? Theme.Background : Theme.Panel, false).rectTransform;
            Ui.Anchor(card, x0, 0.16f, x1, 0.85f);
            var rule = Ui.Panel(card, "Rule", Theme.Gold, false).rectTransform;
            Ui.Anchor(rule, 0, 1, 1, 1);
            rule.offsetMin = new Vector2(0, -2);
            var head = Ui.Text(card, Icons.Game(icon) + "  " + heading, secondary ? 20 : 22, secondary ? Theme.TextDim : Theme.Gold, TextAlignmentOptions.TopLeft);
            if (Theme.Display != null) head.font = Theme.Display;
            Ui.Anchor(head.rectTransform, 0, 1, 1, 1);
            head.rectTransform.offsetMin = new Vector2(24, -64);
            head.rectTransform.offsetMax = new Vector2(-24, -24);
            var body = SecondaryPopupChrome.ReadingPane(card, "Connection steps", steps, 21, Theme.Text,
                TextAlignmentOptions.TopLeft, out var stepsView);
            body.lineSpacing = 3;
            Ui.Stretch(stepsView, 24, inlineActions ? 90 : 148, 24, inlineActions ? 124 : 70);
            return card;
        }

        static TextMeshProUGUI Status(RectTransform card, bool inline = false)
        {
            var t = Ui.Text(card, "", 19, Theme.Text, TextAlignmentOptions.BottomLeft, "Status");
            Ui.Anchor(t.rectTransform, 0, 0, 1, 0);
            t.rectTransform.offsetMin = new Vector2(28, inline ? 20 : 84);
            t.rectTransform.offsetMax = new Vector2(-28, inline ? 80 : 144);
            return t;
        }

        static RectTransform Buttons(RectTransform card, bool inline = false)
        {
            var row = Ui.Rect(card, "Buttons");
            Ui.Anchor(row, 0, inline ? 1 : 0, 1, inline ? 1 : 0);
            row.offsetMin = new Vector2(24, inline ? -114 : 22);
            row.offsetMax = new Vector2(-24, inline ? -64 : 72);
            Ui.HRow(row, 12, 0, TextAnchor.MiddleLeft).childForceExpandWidth = false;
            return row;
        }

        static void Link(RectTransform row, string label, string url)
        {
            var b = Ui.Button(row, label, () => Application.OpenURL(url), 17, label);
            Ui.Size(b, 170, 44);
            Theme.Ghost(b);
        }

        static IPAddress[] Addresses()
        {
            try
            {
                return NetworkInterface.GetAllNetworkInterfaces()
                    .Where(n => n.OperationalStatus == OperationalStatus.Up)
                    .SelectMany(n => n.GetIPProperties().UnicastAddresses)
                    .Select(a => a.Address)
                    .Where(a => a.AddressFamily == AddressFamily.InterNetwork && !IPAddress.IsLoopback(a) && a.GetAddressBytes()[0] != 169)
                    .ToArray();
            }
            catch (Exception) { return new IPAddress[0]; }
        }

        /// <summary>Tailscale's addresses are in 100.64.0.0/10.</summary>
        static bool IsTailscale(IPAddress a)
        {
            var b = a.GetAddressBytes();
            return b[0] == 100 && b[1] >= 64 && b[1] < 128;
        }

        /// <summary>The router: the default gateway of the network this PC uses (not Tailscale's).</summary>
        static IPAddress Gateway()
        {
            try
            {
                return NetworkInterface.GetAllNetworkInterfaces()
                    .Where(n => n.OperationalStatus == OperationalStatus.Up)
                    .SelectMany(n => n.GetIPProperties().GatewayAddresses)
                    .Select(g => g.Address)
                    .FirstOrDefault(a => a.AddressFamily == AddressFamily.InterNetwork && !a.Equals(IPAddress.Any) && !IsTailscale(a));
            }
            catch (Exception) { return null; }
        }
    }
}
