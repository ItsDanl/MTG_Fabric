using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;

namespace MTGFabric.Engine
{
    /// <summary>
    /// An invite as a link: a friend clicks it in a chat, a small web page opens the game, and the game shows who
    /// invites them. The code sits after the # so the browser never sends it to the web page's server. Clicking only
    /// ever shows the invite: joining takes a press in the game.
    ///
    /// Windows starts our program with the link as an argument. If the game is already open, that second copy leaves the
    /// invite in a file for the first one, brings it to the front and closes.
    /// </summary>
    public static class InviteLink
    {
        /// <summary>The web page (site/join.html in the repository).</summary>
        public const string Page = "https://itsdanl.github.io/MTG_Fabric/join#";
        public const string Scheme = "mtgfabric";
        const string Waiting = "invite.txt";
        static readonly Regex Code = new Regex("FAB(-[A-Z2-9]{1,4}){4,}", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        public static string For(string code) => Page + code;

        /// <summary>The invite code in a link, or in a whole chat message someone pasted; the text itself if there is none.</summary>
        public static string Find(string text)
        {
            var found = Code.Match(text ?? "");
            return found.Success ? found.Value.ToUpperInvariant() : (text ?? "").Trim();
        }

        /// <summary>The code this program was started with (someone clicked a link), or null.</summary>
        public static string FromArguments(string[] arguments)
        {
            foreach (string a in arguments)
                if (a != null && a.Length < 500 && a.StartsWith(Scheme + ":", StringComparison.OrdinalIgnoreCase))
                {
                    string code = Find(a);
                    return InviteCode.Decode(code, out _) != null ? code : null;
                }
            return null;
        }

        /// <summary>
        /// Gives the invite to the copy of the game that is already open. False if there is none (or it doesn't answer):
        /// then this copy shows it itself.
        /// </summary>
        public static bool HandOver(string code, string folder)
        {
            Process other = null;
            try
            {
                var me = Process.GetCurrentProcess();
                foreach (var p in Process.GetProcessesByName(me.ProcessName))
                    if (p.Id != me.Id && p.SessionId == me.SessionId) other = p;
                if (other == null) return false;
                string path = Path.Combine(folder, Waiting);
                File.WriteAllText(path + ".tmp", code);
                if (File.Exists(path)) File.Delete(path);
                File.Move(path + ".tmp", path);
                // Windows lets the program that was just clicked choose the front window: hand that over too.
                if (other.MainWindowHandle != IntPtr.Zero)
                {
                    if (IsIconic(other.MainWindowHandle)) ShowWindow(other.MainWindowHandle, 9 /* restore */);
                    SetForegroundWindow(other.MainWindowHandle);
                }
                for (int i = 0; i < 30; i++) // the open game looks twice a second
                {
                    if (!File.Exists(path)) return true;
                    System.Threading.Thread.Sleep(100);
                }
                File.Delete(path);
                return false;
            }
            catch (Exception e)
            {
                NetLog.Write("Invite link: could not hand over: " + e.Message);
                return false;
            }
        }

        /// <summary>An invite another copy of the game left for this one, or null.</summary>
        public static string Take(string folder)
        {
            string path = Path.Combine(folder, Waiting);
            try
            {
                if (!File.Exists(path)) return null;
                string text = File.ReadAllText(path);
                File.Delete(path);
                string code = Find(text);
                return InviteCode.Decode(code, out _) != null ? code : null;
            }
            catch (IOException) { return null; } // still being written: next time
            catch (UnauthorizedAccessException) { return null; }
        }

        /// <summary>Tells Windows that our links belong to this program (for this user only; no admin prompt). Repeated at
        /// every start, because a new version can sit in a new folder.</summary>
        public static void Register(string gameExe)
        {
            if (Environment.OSVersion.Platform != PlatformID.Win32NT) return;
            const string key = @"Software\Classes\" + Scheme;
            try
            {
                Set(key, "", "MTG Fabric invite");
                Set(key, "URL Protocol", "");
                Set(key + @"\DefaultIcon", "", "\"" + gameExe + "\",0");
                Set(key + @"\shell\open\command", "", "\"" + gameExe + "\" \"%1\"");
            }
            catch (Exception e) { NetLog.Write("Invite link: could not register: " + e.Message); }
        }

        static void Set(string key, string name, string value)
        {
            var data = Encoding.Unicode.GetBytes(value + "\0");
            int error = RegSetKeyValueW(new IntPtr(unchecked((int)0x80000001)) /* current user */, key, name, 1 /* text */, data, data.Length);
            if (error != 0) throw new InvalidOperationException("Windows error " + error);
        }

        [DllImport("advapi32.dll", CharSet = CharSet.Unicode)]
        static extern int RegSetKeyValueW(IntPtr root, string key, string name, int type, byte[] data, int length);
        [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr window);
        [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr window, int how);
        [DllImport("user32.dll")] static extern bool IsIconic(IntPtr window);
    }
}
