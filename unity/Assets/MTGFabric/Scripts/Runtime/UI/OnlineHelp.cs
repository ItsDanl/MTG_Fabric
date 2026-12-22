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
    /// "How to connect": the three ways to connect side by side (same Wi-Fi, Tailscale, port forwarding), with this
    /// PC's own addresses filled in and buttons that open the right web pages. From the Esc menu and the multiplayer setups.
    /// Esc or Close shuts it.
    /// </summary>
    public sealed class OnlineHelp
    {
        readonly RectTransform root;
        readonly TextMeshProUGUI tailscaleStatus, routerStatus, firewallStatus;
        readonly Button firewallButton, closeButton;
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
            var dim = Ui.Panel(canvas, "Playing Online", new Color(.02f, .027f, .024f, .82f));
            root = Stage.Layer(Ui.Stretch(dim.rectTransform), 95); // over the Esc menu it opens from
            Juice.Appear(root.gameObject);
            var slab = MenuScreen.Slab(root, "Slab");
            slab.sizeDelta = new Vector2(1640, 880);
            Flat.Across(Flat.Title(slab, "How to connect", 46, TextAlignmentOptions.MidlineLeft), 34, 64, Pad, Pad);
            Flat.Rule(slab, 122, 864);

            string port = ForgeServerSettings.HostPort + "–" + (ForgeServerSettings.HostPort + 1);
            Column(slab, 0, "Same Wi-Fi",
                "The host starts a game under Multiplayer and sends the invite link.",
                "The friend clicks the link, or pastes it under Multiplayer.");
            var away = Column(slab, 1, "Different homes",
                "Both install Tailscale and sign in.",
                "The host shares this PC: Machines, then … and Share.",
                "The friend accepts, then uses the invite link.");
            tailscaleStatus = Status(away);
            Link(away, 0, "Get Tailscale", "https://tailscale.com/download");
            Link(away, 1, "Machines", "https://login.tailscale.com/admin/machines");
            var router = Column(slab, 2, "Without Tailscale",
                "Check that your provider gives you your own address. Some share one between homes.",
                "Open the router's page and find Port forwarding.",
                $"Forward TCP {port} to this PC.");
            routerStatus = Status(router);
            Small(router, 0, "Router page", () =>
            {
                var gateway = Gateway();
                if (gateway != null) Application.OpenURL("http://" + gateway);
            });

            var line = Flat.Panel(slab, "Line", Flat.Raised);
            Flat.AcrossBottom(line, 142, 1, Pad, Pad);
            firewallStatus = Ui.Text(slab, "", 22, Flat.Dim, TextAlignmentOptions.MidlineLeft, "Firewall");
            Flat.AcrossBottom(firewallStatus, 44, 64, Pad, 600);
            firewallButton = Flat.Quiet(slab, "Allow through firewall", () =>
            {
                firewallButton.interactable = false;
                var allow = AllowFirewall;
                // Windows shows its admin prompt; the check after it runs off the main thread too.
                System.Threading.Tasks.Task.Run(() => { try { allow?.Invoke(); } catch (Exception) { } })
                    .ContinueWith(_ => MainThread.Post(() => { firewallButton.interactable = true; Refresh(); }));
            }, "Allow firewall");
            Corner(firewallButton, Pad, 300);
            closeButton = Flat.Quiet(slab, "Close", Hide, "Close");
            Corner(closeButton, Pad, 180);

            root.gameObject.SetActive(false);
        }

        /// <summary>The main button has the corner; closing stands to its left, or in the corner when it is alone.</summary>
        void ShowFirewallButton(bool on)
        {
            firewallButton.gameObject.SetActive(on);
            Corner(closeButton, on ? Pad + 316 : Pad, 180);
        }

        void Refresh()
        {
            var tsAddress = Addresses().FirstOrDefault(IsTailscale);
            tailscaleStatus.text = tsAddress != null
                ? "<color=#6FDCA8>●</color> This PC on Tailscale: <b>" + tsAddress + "</b>"
                : "<color=#FF9A8F>●</color> Tailscale isn't running on this PC";
            var local = Addresses().FirstOrDefault(a => !IsTailscale(a));
            var gateway = Gateway();
            routerStatus.text = (local == null ? "<color=#FF9A8F>●</color> " : "") + "This PC: <b>" + (local?.ToString() ?? "no network") + "</b>" +
                                (gateway != null ? "\nRouter: <b>" + gateway + "</b>" : "");
            // The firewall check runs netsh (about a second): in the background, shown when known.
            firewallStatus.text = "";
            ShowFirewallButton(false);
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
                        ? "<color=#6FDCA8>●</color> Windows Firewall: allowed"
                        : "<color=#FF9A8F>●</color> Windows Firewall: not allowed yet (needed to host)";
                    ShowFirewallButton(!open && AllowFirewall != null);
                    Flat.Paint(firewallButton, true); // the one thing here that surely needs doing
                });
            });
        }

        const float Pad = 48, ColumnWidth = 480, Gap = 52;

        /// <summary>One way to connect: its name, then numbered steps.</summary>
        static RectTransform Column(RectTransform slab, int index, string heading, params string[] steps)
        {
            var column = Ui.Rect(slab, heading);
            Ui.Anchor(column, 0, 0, 0, 1);
            column.offsetMin = new Vector2(Pad + index * (ColumnWidth + Gap), 160);
            column.offsetMax = new Vector2(column.offsetMin.x + ColumnWidth, -164);
            Flat.Across(Flat.Title(column, heading, 30, TextAlignmentOptions.MidlineLeft), 0, 48);
            for (int i = 0; i < steps.Length; i++)
            {
                float y = 72 + i * 100;
                var number = Flat.Title(column, (i + 1).ToString(), 40, TextAlignmentOptions.Top, "Number");
                number.color = Flat.Jade;
                Flat.Across(number, y - 15, 90, 0, ColumnWidth - 40);
                var words = Ui.Text(column, steps[i], 23, Flat.Ivory, TextAlignmentOptions.TopLeft, "Step");
                Flat.Across(words, y + 4, 92, 60);
            }
            if (index == 0) return column;
            var line = Flat.Panel(column, "Line", Flat.Raised);
            Ui.Anchor(line, 0, 0, 0, 1);
            line.offsetMin = new Vector2(-Gap / 2, 0);
            line.offsetMax = new Vector2(-Gap / 2 + 1, 0);
            return column;
        }

        static TextMeshProUGUI Status(RectTransform column)
        {
            var t = Ui.Text(column, "", 20, Flat.Dim, TextAlignmentOptions.BottomLeft, "Status");
            Flat.AcrossBottom(t, 80, 64);
            return t;
        }

        static void Small(RectTransform column, int index, string label, UnityEngine.Events.UnityAction click)
        {
            var b = Flat.Quiet(column, label, click, label);
            b.GetComponentInChildren<TextMeshProUGUI>().fontSize = 21;
            var rt = (RectTransform)b.transform;
            rt.anchorMin = rt.anchorMax = rt.pivot = Vector2.zero;
            rt.anchoredPosition = new Vector2(index * 212, 12);
            rt.sizeDelta = new Vector2(200, 52);
        }

        static void Link(RectTransform column, int index, string label, string url) => Small(column, index, label, () => Application.OpenURL(url));

        static void Corner(Button b, float fromRight, float width)
        {
            b.GetComponentInChildren<TextMeshProUGUI>().fontSize = 23;
            var rt = (RectTransform)b.transform;
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(1, 0);
            rt.anchoredPosition = new Vector2(-fromRight, 44);
            rt.sizeDelta = new Vector2(width, 64);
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
