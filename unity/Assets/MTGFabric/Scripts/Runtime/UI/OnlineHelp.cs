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
    /// PC's own addresses filled in and buttons that open the right web pages. From the Esc menu and the Online page.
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
            var dim = Ui.Panel(canvas, "Playing Online", new Color(0.01f, 0.015f, 0.02f, 0.96f));
            root = Stage.Layer(Ui.Stretch(dim.rectTransform), 95); // over the Esc menu it opens from
            Juice.Appear(root.gameObject);

            var title = Ui.Text(root, "PLAYING ONLINE", 34, Theme.Gold, TextAlignmentOptions.Center);
            if (Theme.Display != null) title.font = Theme.Display;
            title.characterSpacing = 8;
            Ui.Anchor(title.rectTransform, 0.1f, 0.88f, 0.9f, 0.96f);
            Ui.Flourishes(title, 220);

            string port = ForgeServerSettings.HostPort + "–" + (ForgeServerSettings.HostPort + 1);

            var wifi = Column(0.04f, 0.34f, Icons.Player, "SAME WI-FI",
                "1.  Host: <b>Play › ONLINE › HOST</b>, or <b>Campaign › NEW RUN</b>.\n\n" +
                "2.  Click <b>Copy invite code</b> and send it to your friends.\n\n" +
                "3.  Friends paste it under <b>Join</b> and click <b>JOIN</b>.\n\n" +
                "<color=#8A93A6>Nothing else to set up.</color>");

            var ts = Column(0.355f, 0.645f, Icons.Crown, "TAILSCALE",
                "<color=#E8B85A>Best for friends in other houses.</color>\n\n" +
                "1.  Everyone installs Tailscale and signs in.\n\n" +
                "2.  Host: open <b>Machines</b>, click <b>…</b> next to this PC › <b>Share</b>, send the link. Friends accept it.\n\n" +
                "3.  Host and join as on the same Wi-Fi: the invite code already has this PC's Tailscale address.");
            tailscaleStatus = Status(ts);
            var tsButtons = Buttons(ts);
            Link(tsButtons, "Download", "https://tailscale.com/download");
            Link(tsButtons, "Machines", "https://login.tailscale.com/admin/machines");

            var pf = Column(0.66f, 0.96f, Icons.Cog, "PORT FORWARDING",
                "Host only; friends install nothing.\n\n" +
                "1.  Open your router's page and sign in (the password is often on the router's sticker).\n\n" +
                "2.  Find <b>Port forwarding</b> (or NAT, Virtual server, Gaming).\n\n" +
                $"3.  Forward <b>TCP {port}</b> to this PC's address (below).\n\n" +
                "<color=#8A93A6>If it still fails, your provider may share one address between homes: use Tailscale.</color>");
            routerStatus = Status(pf);
            var pfButtons = Buttons(pf);
            Ui.Size(Ui.Button(pfButtons, "Router page", () =>
            {
                var gateway = Gateway();
                if (gateway != null) Application.OpenURL("http://" + gateway);
            }, 17, "Router page"), 180, 44);

            // Bottom: the firewall (the usual reason friends can't connect) and Close.
            var bottom = Ui.Rect(root, "Bottom");
            Ui.Anchor(bottom, 0.1f, 0.04f, 0.9f, 0.12f);
            Ui.HRow(bottom, 20, 0, TextAnchor.MiddleCenter).childForceExpandWidth = false;
            firewallStatus = Ui.Text(bottom, "", 17, Theme.Text, TextAlignmentOptions.MidlineRight);
            Ui.Size(firewallStatus, 420, 50);
            firewallButton = Ui.Button(bottom, "Allow through firewall", () =>
            {
                firewallButton.interactable = false;
                var allow = AllowFirewall;
                // Windows shows its admin prompt; the check after it runs off the main thread too.
                System.Threading.Tasks.Task.Run(() => { try { allow?.Invoke(); } catch (Exception) { } })
                    .ContinueWith(_ => MainThread.Post(() => { firewallButton.interactable = true; Refresh(); }));
            }, 18, "Allow firewall");
            Ui.Size(firewallButton, 280, 50);
            Theme.Ghost(firewallButton);
            var close = Ui.Primary(Ui.Button(bottom, "Close", Hide, 20, "Close"));
            Ui.Size(close, 200, 50);

            _ = wifi;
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

        RectTransform Column(float x0, float x1, string icon, string heading, string steps)
        {
            var card = Ui.Round(Ui.Panel(root, heading, new Color(0.05f, 0.07f, 0.1f, 0.95f), false)).rectTransform;
            Ui.Anchor(card, x0, 0.16f, x1, 0.85f);
            Ui.Ornament(card, 20, 0.5f);
            var head = Ui.Text(card, Icons.Game(icon) + "  " + heading, 22, Theme.Gold, TextAlignmentOptions.TopLeft);
            if (Theme.Display != null) head.font = Theme.Display;
            Ui.Anchor(head.rectTransform, 0, 1, 1, 1);
            head.rectTransform.offsetMin = new Vector2(28, -64);
            head.rectTransform.offsetMax = new Vector2(-28, -24);
            var body = Ui.Text(card, steps, 21, Theme.Text, TextAlignmentOptions.TopLeft);
            body.lineSpacing = 6;
            Ui.Stretch(body.rectTransform, 28, 150, 28, 76);
            return card;
        }

        static TextMeshProUGUI Status(RectTransform card)
        {
            var t = Ui.Text(card, "", 16, Theme.Text, TextAlignmentOptions.BottomLeft, "Status");
            Ui.Anchor(t.rectTransform, 0, 0, 1, 0);
            t.rectTransform.offsetMin = new Vector2(28, 84);
            t.rectTransform.offsetMax = new Vector2(-28, 144);
            return t;
        }

        static RectTransform Buttons(RectTransform card)
        {
            var row = Ui.Rect(card, "Buttons");
            Ui.Anchor(row, 0, 0, 1, 0);
            row.offsetMin = new Vector2(24, 22);
            row.offsetMax = new Vector2(-24, 72);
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
