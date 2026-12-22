using System;
using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Security.Cryptography;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace MTGFabric.Engine
{
    /// <summary>
    /// Updates for friends' copies, from this repository's GitHub releases (public), in two parts:
    ///   game   = the Unity game, the Java bridge and Forge's code, our content (changes often, ~30 MB)
    ///   engine = the bundled Java runtime and Forge's card data (changes rarely, ~90 MB)
    /// The package's version.json says what is installed; the release "updates" holds latest.json, which says what
    /// is newest and where its zip is (written by tools/publish-update.ps1). Applying: the zip is downloaded here,
    /// then a small PowerShell script waits for the game to close, unpacks it over the install folder and starts the
    /// game again (a running program can't replace its own files on Windows). Saved data lives in AppData: untouched.
    /// </summary>
    public static class Updater
    {
        public const string Repository = "ItsDanl/MTG_Fabric";
        public static string ManifestUrl => $"https://github.com/{Repository}/releases/download/updates/latest.json";

        public sealed class Part { public string version, url, sha256; public long size; }
        public sealed class Manifest { public Part game, engine; }
        sealed class Installed { public string game, engine; }

        /// <summary>The install folder (the one with MTG Fabric.exe), or null in the editor.</summary>
        public static string InstallFolder => Application.isEditor ? null : Path.GetDirectoryName(Application.dataPath);

        static Installed installed;
        static Installed Current
        {
            get
            {
                if (installed != null) return installed;
                installed = new Installed();
                try
                {
                    string file = InstallFolder == null ? null : Path.Combine(InstallFolder, "version.json");
                    if (file != null && File.Exists(file)) installed = JsonConvert.DeserializeObject<Installed>(File.ReadAllText(file)) ?? installed;
                }
                catch (Exception) { }
                return installed;
            }
        }

        /// <summary>Installed versions ("dev" in the editor or an unversioned package).</summary>
        public static string GameVersion => Current.game ?? "dev";
        public static string EngineVersion => Current.engine ?? "dev";
        public static bool CanUpdate => InstallFolder != null && Current.game != null;

        // ---- State, read by the Settings page every frame (set from background threads) ----
        public static volatile string Status;          // plain words, or null
        public static volatile bool Busy;
        public static volatile float Progress;         // 0..1 while downloading
        public static volatile Manifest Latest;                 // after a check
        public static bool GameNew => CanUpdate && Latest?.game != null && Newer(Latest.game.version, Current.game);
        public static bool EngineNew => CanUpdate && Latest?.engine != null && Latest.engine.version != Current.engine;

        static readonly HttpClient http = new HttpClient { Timeout = TimeSpan.FromMinutes(30) };

        static bool Newer(string latest, string mine) => string.CompareOrdinal(latest, mine ?? "") > 0; // yyyy.MM.dd.HHmm

        /// <summary>Asks GitHub what's newest. Quiet: never throws; the result is in <see cref="Latest"/> / <see cref="Status"/>.</summary>
        public static async Task Check(bool quiet = false)
        {
            if (Busy) return;
            Busy = true;
            Progress = 0;
            if (!quiet) Status = "Checking…";
            try
            {
                if (!http.DefaultRequestHeaders.Contains("User-Agent")) http.DefaultRequestHeaders.Add("User-Agent", "MTG-Fabric-updater");
                string json = await http.GetStringAsync(ManifestUrl + "?t=" + DateTime.UtcNow.Ticks).ConfigureAwait(false);
                // Windows PowerShell writes a UTF-8 byte-order mark ("\uFEFF") that Newtonsoft refuses: drop it.
                Latest = ParseManifest(json);
                Status = null;
            }
            catch (Exception e)
            {
                Latest = null;
                Status = quiet ? null : "Couldn't reach GitHub (" + (e.InnerException ?? e).Message + ")";
            }
            finally { Busy = false; }
        }

        // Only a manifest missing both optional digests is legacy. Inspect tokens
        // first so an explicit null, duplicate, numeric value or case alias
        // cannot be coerced into a missing/valid string by DTO deserialization.
        internal static Manifest ParseManifest(string json)
        {
            var root = JObject.Parse(json.TrimStart('\uFEFF'), new JsonLoadSettings
            {
                DuplicatePropertyNameHandling = DuplicatePropertyNameHandling.Error,
            });
            string gameHash = ReadChecksum(root, "game");
            string engineHash = ReadChecksum(root, "engine");
            if ((gameHash == null) != (engineHash == null))
                throw new JsonSerializationException("Update manifest requires both checksums or neither.");
            var manifest = root.ToObject<Manifest>();
            if (gameHash != null)
            {
                if (manifest.game.size <= 0 || manifest.engine.size <= 0)
                    throw new JsonSerializationException("Verified update downloads require positive sizes.");
                manifest.game.sha256 = gameHash;
                manifest.engine.sha256 = engineHash;
            }
            return manifest;
        }

        static JToken ExactProperty(JObject container, string name)
        {
            JToken token = null;
            foreach (var property in container.Properties())
            {
                if (!string.Equals(property.Name, name, StringComparison.OrdinalIgnoreCase)) continue;
                if (!string.Equals(property.Name, name, StringComparison.Ordinal))
                    throw new JsonSerializationException("Update manifest uses noncanonical " + name + ".");
                token = property.Value;
            }
            return token;
        }

        static string ReadChecksum(JObject root, string name)
        {
            var part = ExactProperty(root, name) as JObject;
            var token = part == null ? null : ExactProperty(part, "sha256");
            if (token == null) return null;
            string value = token.Type == JTokenType.String ? (string)token : null;
            if (!IsSha256(value))
                throw new JsonSerializationException("Invalid " + name + " update checksum.");
            // A checked size must be an actual integer, not a coerced JSON value.
            var size = ExactProperty(part, "size");
            if (size?.Type != JTokenType.Integer)
                throw new JsonSerializationException("Invalid " + name + " verified update size.");
            return value;
        }

        static bool IsSha256(string value)
        {
            if (value == null || value.Length != 64) return false;
            foreach (char c in value)
                if (!(c >= '0' && c <= '9') && !(c >= 'a' && c <= 'f') && !(c >= 'A' && c <= 'F')) return false;
            return true;
        }

        internal static void VerifyArchive(Stream archive, Part part, string name)
        {
            if (archive.Length == 0 || (part.size > 0 && archive.Length != part.size))
                throw new IOException("Incomplete " + name + " download");
            if (part.sha256 == null) return;
            if (part.size <= 0 || !IsSha256(part.sha256))
                throw new IOException("Invalid " + name + " update checksum or size");
            using (var sha256 = SHA256.Create())
            {
                string actual = BitConverter.ToString(sha256.ComputeHash(archive)).Replace("-", "");
                if (!string.Equals(actual, part.sha256, StringComparison.OrdinalIgnoreCase))
                    throw new IOException(name + " download did not match its update checksum");
            }
        }

        // The Settings click resumes on Unity's thread. The stream copy itself runs off-thread.
        public static async Task UpdateAll()
        {
            if (Busy || !CanUpdate) return;
            await Check();
            if (Latest == null) return;
            bool game = GameNew, engine = EngineNew;
            if (!game && !engine) { Status = "Already up to date"; return; }
            Busy = true;
            try
            {
                string folder = InstallFolder;
                string log = Path.Combine(Application.persistentDataPath, "Logs", "update.log");
                Directory.CreateDirectory(Path.GetDirectoryName(log));
                string engineZip = engine ? await Download(Latest.engine, "engine") : null;
                string gameZip = game ? await Download(Latest.game, "game") : null;
                Status = "Installing and restarting...";
                Launch(gameZip, engineZip, folder, log);
                restartRequested = true;
            }
            catch (Exception e)
            {
                Status = "Update failed (" + (e.InnerException ?? e).Message + ")";
                Busy = false;
            }
        }

        static async Task<string> Download(Part part, string name)
        {
            Progress = 0;
            Status = "Downloading " + name;
            string zip = Path.Combine(Path.GetTempPath(), "mtgfabric-" + name + ".zip");
            try
            {
                using (var response = await http.GetAsync(part.url, HttpCompletionOption.ResponseHeadersRead).ConfigureAwait(false))
                {
                    response.EnsureSuccessStatusCode();
                    long total = response.Content.Headers.ContentLength ?? part.size;
                    using (var from = await response.Content.ReadAsStreamAsync().ConfigureAwait(false))
                    using (var to = File.Create(zip))
                    {
                        var buffer = new byte[1 << 16];
                        long done = 0;
                        int n;
                        while ((n = await from.ReadAsync(buffer, 0, buffer.Length).ConfigureAwait(false)) > 0)
                        {
                            await to.WriteAsync(buffer, 0, n).ConfigureAwait(false);
                            done += n;
                            if (total > 0) Progress = (float)done / total;
                        }
                        if (done == 0 || (part.size > 0 && done != part.size))
                            throw new IOException("Incomplete " + name + " download");
                    }
                }
                if (part.sha256 != null)
                {
                    Status = "Verifying " + name;
                    await Task.Run(() =>
                    {
                        using (var archive = File.OpenRead(zip))
                            VerifyArchive(archive, part, name);
                    }).ConfigureAwait(false);
                }
                return zip;
            }
            catch
            {
                if (File.Exists(zip)) File.Delete(zip);
                throw;
            }
        }

        static volatile bool restartRequested;

        /// <summary>Call every frame from the main thread: quits once the installer is waiting for us.</summary>
        public static void Tick()
        {
            if (!restartRequested) return;
            restartRequested = false;
            Application.Quit();
        }

        /// <summary>Writes the installer script next to the download and starts it hidden.</summary>
        static void Launch(string gameZip, string engineZip, string folder, string log)
        {
            string script = Path.Combine(Path.GetTempPath(), "mtgfabric-update.ps1");
            File.WriteAllText(script, InstallerScript);
            string exe = Path.Combine(folder, "MTG Fabric.exe");
            string packages = (engineZip != null ? $" -EngineZip \"{engineZip}\"" : "")
                            + (gameZip != null ? $" -GameZip \"{gameZip}\"" : "");
            Process.Start(new ProcessStartInfo("powershell.exe",
                $"-NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File \"{script}\" -GamePid {Process.GetCurrentProcess().Id} " +
                $"-Install \"{folder}\"{packages} -Exe \"{exe}\" -Log \"{log}\"")
            {
                UseShellExecute = false,
                CreateNoWindow = true,
            });
        }

        /// <summary>
        /// The installer: waits for the game (and its Java engine) to close, unpacks the zip into a temp folder, copies
        /// it over the install folder, and starts the game again. The game zip replaces everything but the engine's
        /// Java runtime and card data; the engine zip replaces exactly those two folders. If copying fails the old
        /// files that weren't overwritten stay, the log says why, and the game starts anyway.
        /// </summary>
        const string InstallerScript = @"param([int]$GamePid, [string]$GameZip, [string]$Install, [string]$EngineZip, [string]$Exe, [string]$Log)
$Install = $Install.Replace('/', '\'); $Exe = $Exe.Replace('/', '\') # as Windows reports the paths of running programs
function Say($m) { Add-Content -Path $Log -Value ((Get-Date -Format 'yyyy-MM-dd HH:mm:ss') + '  ' + $m) }
try {
    Say ""Updating $Install""
    Wait-Process -Id $GamePid -Timeout 60 -ErrorAction SilentlyContinue
    # The game's Java engine stops when the game does; give it a moment to let go of its files.
    for ($i = 0; $i -lt 30; $i++) {
        $java = Get-Process java -ErrorAction SilentlyContinue | Where-Object { $_.Path -like ""$Install\*"" }
        if (-not $java) { break }
        Start-Sleep -Seconds 1
    }
    # A copy opened meanwhile (a clicked invite link) would lock the files halfway: wait until none is open.
    for ($i = 0; Get-Process | Where-Object { $_.Path -eq $Exe }; $i++) {
        if ($i -ge 600) { throw 'The game is still open; nothing was changed' }
        Start-Sleep -Seconds 1
    }
    foreach ($Part in 'engine','game') {
        $Zip = if ($Part -eq 'engine') { $EngineZip } else { $GameZip }
        if (!$Zip) { continue }
        $tmp = Join-Path $env:TEMP ('mtgfabric-update-' + [guid]::NewGuid().ToString('N'))
        New-Item -ItemType Directory -Force $tmp | Out-Null
        tar.exe -x -f $Zip -C $tmp
        if ($LASTEXITCODE -ne 0) { throw ""Unpacking failed (tar exit $LASTEXITCODE)"" }
        $src = Join-Path $tmp 'MTG Fabric'
        if ($Part -eq 'engine') {
            foreach ($sub in 'engine\runtime', 'engine\build') {
                robocopy (Join-Path $src $sub) (Join-Path $Install $sub) /MIR /R:10 /W:1 /NFL /NDL /NJH /NJS /NP | Out-Null
                if ($LASTEXITCODE -ge 8) { throw ""Copy failed: $sub (robocopy $LASTEXITCODE)"" }
            }
            # version.json: only the engine line changes
            $v = Get-Content (Join-Path $src 'version.json') -Raw | ConvertFrom-Json
            $file = Join-Path $Install 'version.json'
            $mine = if (Test-Path $file) { Get-Content $file -Raw | ConvertFrom-Json } else { [pscustomobject]@{ game = $null; engine = $null } }
            $mine.engine = $v.engine
            $mine | ConvertTo-Json | Set-Content $file
        } else {
            # Keep the installed engine's version: the game zip's version.json speaks for the game only.
            $file = Join-Path $Install 'version.json'
            $oldEngine = if (Test-Path $file) { (Get-Content $file -Raw | ConvertFrom-Json).engine } else { $null }
            # The Unity data folder is mirrored (old files removed); everything else is copied over.
            robocopy (Join-Path $src 'MTG Fabric_Data') (Join-Path $Install 'MTG Fabric_Data') /MIR /R:10 /W:1 /NFL /NDL /NJH /NJS /NP | Out-Null
            if ($LASTEXITCODE -ge 8) { throw ""Copy failed: game data (robocopy $LASTEXITCODE)"" }
            robocopy $src $Install /E /XD (Join-Path $src 'MTG Fabric_Data') /R:10 /W:1 /NFL /NDL /NJH /NJS /NP | Out-Null
            if ($LASTEXITCODE -ge 8) { throw ""Copy failed: game files (robocopy $LASTEXITCODE)"" }
            if ($oldEngine) {
                $v = Get-Content $file -Raw | ConvertFrom-Json
                $v.engine = $oldEngine
                $v | ConvertTo-Json | Set-Content $file
            }
        }
        Remove-Item -Recurse -Force $tmp -ErrorAction SilentlyContinue
        Remove-Item -Force $Zip -ErrorAction SilentlyContinue
    }
    Say 'Done'
} catch {
    Say (""FAILED: "" + $_)
}
Start-Process -FilePath $Exe
";
    }
}
