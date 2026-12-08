using System;
using System.IO;

namespace MTGFabric.Engine
{
    /// <summary>
    /// A plain-text log of everything network-related (router port opening, invite addresses, join attempts) in
    /// Logs/network-&lt;date&gt;.log next to the Forge logs, so a failed online session can be diagnosed afterwards
    /// on either PC. Thread-safe; never throws.
    /// </summary>
    public static class NetLog
    {
        static readonly object gate = new object();
        public static string Folder;

        public static void Write(string line)
        {
            try
            {
                if (Folder == null) return;
                lock (gate)
                {
                    Directory.CreateDirectory(Folder);
                    File.AppendAllText(Path.Combine(Folder, "network-" + DateTime.Now.ToString("yyyyMMdd") + ".log"),
                        DateTime.Now.ToString("HH:mm:ss.fff") + "  " + line + Environment.NewLine);
                }
            }
            catch (Exception) { }
        }
    }
}
