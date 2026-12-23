# Screenshot tour: opens the screens in tools\ui-tour-screens.csv in a hidden, silent Unity, saves one picture of each
# and compares them with the approved set. Close this folder's Unity project first.
#   .\tools\ui-tour.ps1                  run everything
#   .\tools\menu-tour.ps1                only the menus (the same as -Only menu)
#   .\tools\ui-tour.ps1 -Only match      only the match part (everything that is not a menu)
#   .\tools\ui-tour.ps1 -Only question   only the pictures whose name starts with "question" (also: menu, table)
#   .\tools\ui-tour.ps1 -Size 1920       one size instead of both: quicker while you work on a screen
#   .\tools\ui-tour.ps1 -Film            film the screen changes in tools\ui-tour-films.csv with normal motion
#   .\tools\ui-tour.ps1 -Approve         make the latest run the approved set (does not start Unity)
# Results: build\ui-tour\latest\summary.md first, then only the pictures in build\ui-tour\latest\changed.
# Exit code 1 = something failed or a picture is missing. Changed pictures alone are not a failure.
[CmdletBinding()]
param(
    [string]$Only = '',
    [switch]$Approve,
    [switch]$Film,
    [ValidateSet(1920, 1280)][int[]]$Size = @(1920, 1280),
    [string]$Unity = $env:MTGFABRIC_UNITY
)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$out = "$root\build\ui-tour"; $latest = "$out\latest"; $approved = "$out\approved"
if ($Film) { $latest = "$out\films" }
$raw = "$latest\raw"; $shots = "$latest\shots"; $changed = "$latest\changed"

if ($Approve) {
    $new = @(Get-ChildItem "$shots\*.png" -ErrorAction SilentlyContinue)
    if (!$new) { throw 'No pictures to approve. Run .\tools\ui-tour.ps1 first.' }
    New-Item -ItemType Directory -Force $approved | Out-Null
    $new | Copy-Item -Destination $approved -Force
    Write-Host "Approved $($new.Count) pictures: build\ui-tour\approved"
    exit 0
}

$screens = @(Import-Csv "$PSScriptRoot\ui-tour-screens.csv" | Where-Object { if ($Only -eq 'match') { $_.Name -notmatch '^(menu|wide)-' } else { $_.Name -like "$Only*" } })
if (!$screens -and !$Film) { throw "No screen name starts with '$Only'. See tools\ui-tour-screens.csv." }
# A menu screen only has steps: they all run in one test, which saves a picture under the screen's own name.
foreach ($s in $screens) { if ($s.Steps) { $s.Test = "UiTourTest.Menu({0},""$($s.Name)"")"; $s.Raw = $s.Name } }
$version = (Get-Content "$root\unity\ProjectSettings\ProjectVersion.txt" -First 1).Split(' ')[-1]
if (!$Unity) {
    $Unity = @("D:\Unity\$version\Editor\Unity.exe", "$env:ProgramFiles\Unity\Hub\Editor\$version\Editor\Unity.exe") |
        Where-Object { Test-Path -LiteralPath $_ } | Select-Object -First 1
}
if (!$Unity -or !(Test-Path -LiteralPath $Unity)) { throw "Set MTGFABRIC_UNITY to the Unity $version executable." }
if (!(Test-Path "$root\bridge\target\mtg-bridge.jar")) { throw 'Build the Java side first: .\tools\build-bridge.ps1' }

New-Item -ItemType Directory -Force $out | Out-Null
$lock = [IO.File]::Open("$out\tour.lock", 'OpenOrCreate', 'ReadWrite', 'None') # one tour at a time in this folder
$project = "$root\unity\ProjectSettings\ProjectSettings.asset"
$audio = "$root\unity\ProjectSettings\AudioManager.asset"
$real = "$env:USERPROFILE\AppData\LocalLow\MTG Fabric\MTG Fabric"
$tourProfile = "$env:USERPROFILE\AppData\LocalLow\MTG Fabric\MTG Fabric UI Tour"
# A tour that was killed half way leaves its two temporary settings behind: undo them before reading the originals.
function Read-Setting([string]$File, [string]$From, [string]$To) {
    $text = [IO.File]::ReadAllText($File)
    if ($text.Contains($From)) { [IO.File]::WriteAllText($File, $text.Replace($From, $To)) }
    return ,[IO.File]::ReadAllBytes($File)
}
try {
    $projectBytes = Read-Setting $project 'productName: MTG Fabric UI Tour' 'productName: MTG Fabric'
    $audioBytes = [IO.File]::ReadAllBytes($audio)
    if (Test-Path $latest) { Remove-Item -LiteralPath $latest -Recurse -Force }
    New-Item -ItemType Directory -Force $raw, $shots, $changed | Out-Null

    # The tour's own profile starts clean each time: no real decks, saves, names or settings. Card art and card facts
    # are copied from the real cache (never the other way). The game downloads what is missing, as it does for a player.
    # Pictures saved before 26 November 2026 stay out: until then a wrong collector number could save another card's picture.
    $artFrom = [datetime]'2026-11-26'
    Get-ChildItem "$tourProfile\CardImages" -File -ErrorAction SilentlyContinue | Where-Object LastWriteTime -lt $artFrom | Remove-Item
    foreach ($folder in 'Decks', 'Campaign', 'Games', 'Logs') {
        if (Test-Path "$tourProfile\$folder") { Remove-Item -LiteralPath "$tourProfile\$folder" -Recurse -Force }
    }
    foreach ($folder in 'CardImages', 'CardData', 'CardIndex') {
        if (Test-Path "$real\$folder") {
            $age = if ($folder -eq 'CardImages') { "/MAXAGE:$($artFrom.ToString('yyyyMMdd'))" }
            & robocopy "$real\$folder" "$tourProfile\$folder" $age /E /XO /R:1 /W:1 /NFL /NDL /NJH /NJS /NP | Out-Null
            if ($LASTEXITCODE -ge 8) { throw "Could not copy $folder to the tour's profile." }
        }
    }

    $env:MTGFABRIC_UI_TOUR = '1'
    $env:MTGFABRIC_SCREENSHOTS = $raw
    # Unity reads the filter as regular expressions. Menu screens are named one by one, so -Only and -Size skip the rest.
    $tests = @($screens | Where-Object { !$_.Steps } | ForEach-Object { 'MTGFabric.Tests.' + $_.Test.Split('(')[0] } | Select-Object -Unique)
    $menus = @($screens | Where-Object { $_.Steps } | ForEach-Object { $_.Name })
    if ($menus) { $tests += "UiTourTest\.Menu\(($($Size -join '|')),\""($($menus -join '|'))\""\)" }
    if ($Film) {
        $films = @(Import-Csv "$PSScriptRoot\ui-tour-films.csv" | Where-Object Name -like "$Only*")
        $tests = @("UiTourTest\.Film\(\""($($films.Name -join '|'))\""\)")
        $env:MTGFABRIC_CAPTURE = "$latest\clock"; $env:MTGFABRIC_CAPTURE_FRAMES = '0' # the game's own 30-frames-a-second clock
    }
    $started = Get-Date
    Write-Host "Running the tour ($($screens.Count) screens, $($Size -join ' and ') wide) ..."
    try {
        $utf8 = New-Object Text.UTF8Encoding($false)
        [IO.File]::WriteAllText($project, $utf8.GetString($projectBytes).Replace('productName: MTG Fabric', 'productName: MTG Fabric UI Tour'), $utf8)
        [IO.File]::WriteAllText($audio, $utf8.GetString($audioBytes).Replace('m_DisableAudio: 0', 'm_DisableAudio: 1'), $utf8)
        $unityArgs = "-projectPath ""$root\unity"" -logFile ""$latest\unity.log"" -runTests -testPlatform PlayMode " +
            "-testResults ""$latest\results.xml"" -testFilter ""$($tests -join ';')"""
        $process = Start-Process -WindowStyle Hidden -FilePath $Unity -ArgumentList $unityArgs -PassThru
        if (!$process.WaitForExit(1200000)) { $process.Kill(); $process.WaitForExit(); Write-Warning 'Unity took over 20 minutes and was stopped.' }
    } finally {
        [IO.File]::WriteAllBytes($project, $projectBytes)
        [IO.File]::WriteAllBytes($audio, $audioBytes)
        $env:MTGFABRIC_UI_TOUR = $env:MTGFABRIC_SCREENSHOTS = $env:MTGFABRIC_CAPTURE = $env:MTGFABRIC_CAPTURE_FRAMES = $null
    }

    $cases = @{}
    if (Test-Path "$latest\results.xml") {
        ([xml](Get-Content -LiteralPath "$latest\results.xml" -Raw)).SelectNodes('//test-case') | ForEach-Object { $cases[$_.fullname] = $_ }
    }

    if ($Film) {
        # One sheet per film: the frame before the click, then the first 23 after it, left to right (1/30 second each).
        Add-Type -AssemblyName System.Drawing
        $failed = @($cases.Values | Where-Object { $_.result -ne 'Passed' }).Count; $made = 0
        $font = New-Object Drawing.Font 'Segoe UI', 14
        foreach ($f in $films) {
            $files = @(Get-ChildItem "$raw\$($f.Name)\*.jpg" -ErrorAction SilentlyContinue | Sort-Object Name | Select-Object -First 24)
            if ($files.Count -lt 24) { Write-Host "No film: $($f.Name)"; continue }
            $sheet = New-Object Drawing.Bitmap 1920, 1620; $g = [Drawing.Graphics]::FromImage($sheet); $g.InterpolationMode = 'HighQualityBicubic'
            for ($i = 0; $i -lt 24; $i++) {
                $x = ($i % 4) * 480; $y = [Math]::Floor($i / 4) * 270; $im = [Drawing.Image]::FromFile($files[$i].FullName)
                $g.DrawImage($im, [int]$x, [int]$y, 480, 270); $im.Dispose()
                $g.FillRectangle([Drawing.Brushes]::Black, [int]$x, [int]$y, 40, 26); $g.DrawString("$i", $font, [Drawing.Brushes]::White, [int]$x + 4, [int]$y)
            }
            $sheet.Save("$latest\$($f.Name).jpg", [Drawing.Imaging.ImageFormat]::Jpeg); $g.Dispose(); $sheet.Dispose(); $made++
        }
        Write-Host "Films: $made of $($films.Count). Sheets: build\ui-tour\films. Every frame: build\ui-tour\films\raw."
        exit [int]($failed -gt 0 -or $made -lt $films.Count)
    }

    Add-Type -ReferencedAssemblies System.Drawing -TypeDefinition @'
using System; using System.Drawing; using System.Drawing.Imaging; using System.Runtime.InteropServices;
public static class TourCompare {
    const int Block = 16; const double Limit = 6; // average colour difference (0-255) a 16x16 square may have
    static byte[] Read(Bitmap b) {
        var d = b.LockBits(new Rectangle(0, 0, b.Width, b.Height), ImageLockMode.ReadOnly, PixelFormat.Format24bppRgb);
        var bytes = new byte[d.Stride * b.Height]; Marshal.Copy(d.Scan0, bytes, 0, bytes.Length); b.UnlockBits(d); return bytes;
    }
    // Percent of squares that differ (0 = same). Different: saves before | after, the changed squares outlined in red.
    public static double Compare(string before, string after, string sheet) {
        using (var a = new Bitmap(before)) using (var b = new Bitmap(after)) {
            if (a.Size != b.Size) { b.Save(sheet, ImageFormat.Png); return 100; }
            int w = a.Width, h = a.Height, stride = (w * 3 + 3) / 4 * 4, cols = (w + Block - 1) / Block, rows = (h + Block - 1) / Block, bad = 0;
            byte[] x = Read(a), y = Read(b); var hit = new bool[cols, rows];
            for (int r = 0; r < rows; r++) for (int c = 0; c < cols; c++) {
                long sum = 0; int n = 0;
                for (int py = r * Block; py < Math.Min(h, (r + 1) * Block); py++)
                    for (int i = py * stride + c * Block * 3, e = py * stride + Math.Min(w, (c + 1) * Block) * 3; i < e; i++) { sum += Math.Abs(x[i] - y[i]); n++; }
                if ((double)sum / n > Limit) { hit[c, r] = true; bad++; }
            }
            if (bad == 0) return 0;
            using (var s = new Bitmap(w * 2 + 8, h, PixelFormat.Format24bppRgb)) using (var g = Graphics.FromImage(s)) using (var pen = new Pen(Color.Red, 2)) {
                g.DrawImage(a, 0, 0, w, h); g.DrawImage(b, w + 8, 0, w, h);
                for (int r = 0; r < rows; r++) for (int c = 0; c < cols; c++) if (hit[c, r]) {
                    int l = w + 8 + c * Block, t = r * Block;
                    if (c == 0 || !hit[c - 1, r]) g.DrawLine(pen, l, t, l, t + Block);
                    if (c == cols - 1 || !hit[c + 1, r]) g.DrawLine(pen, l + Block, t, l + Block, t + Block);
                    if (r == 0 || !hit[c, r - 1]) g.DrawLine(pen, l, t, l + Block, t);
                    if (r == rows - 1 || !hit[c, r + 1]) g.DrawLine(pen, l, t + Block, l + Block, t + Block);
                }
                s.Save(sheet, ImageFormat.Png);
            }
            return Math.Max(0.01, Math.Round(100.0 * bad / (cols * rows), 2));
        }
    }
}
'@

    $rows = foreach ($width in $Size) { foreach ($s in $screens) {
        if ($s.Test -notlike '*{0}*' -and $s.Test -notlike "*($width)*") { continue } # a screen made for one size
        $name = "$($s.Name)-$width"; $file = "$shots\$name.png"
        $case = $cases['MTGFabric.Tests.' + ($s.Test -f $width)]
        $status = 'same'; $note = ''
        if (Test-Path "$raw\$($s.Raw)-$width.png") {
            Move-Item "$raw\$($s.Raw)-$width.png" $file
            if (Test-Path "$approved\$name.png") {
                $percent = [TourCompare]::Compare("$approved\$name.png", $file, "$changed\$name.png")
                if ($percent -gt 0) { $status = 'changed'; $note = "$percent% of the picture" }
            } else { $status = 'new' }
        } elseif ($case -and $case.result -in 'Skipped', 'Inconclusive') { $status = 'skipped' }
        else { $status = 'missing' }
        if ($case -and $case.result -eq 'Failed') {
            $why = (("" + $case.failure.message.InnerText).Trim() -split "`r?`n")[0]
            if ($status -eq 'missing') { $status = if ($why -like "*can't reach it*") { 'unreachable' } else { 'failed' }; $note = $why } else { $note = "$note (its test failed: $why)".Trim() }
        } elseif (!$case) { $note = 'its test did not run' }
        [pscustomobject]@{ Status = $status; Picture = $name; What = $s.What; Note = $note }
    } }

    $failedTests = @($cases.Values | Where-Object { $_.result -eq 'Failed' })
    $bad = @($rows | Where-Object { $_.Status -in 'unreachable', 'failed', 'missing' }).Count + $failedTests.Count
    $count = { param($s) @($rows | Where-Object Status -eq $s).Count }
    $verdict = if ($bad) { 'FAIL' } else { 'PASS' }
    $line = "${verdict}: $(& $count same) same, $(& $count changed) changed, $(& $count new) new, $(& $count unreachable) unreachable, $(& $count failed) failed, $(& $count missing) missing, $(& $count skipped) skipped"
    $text = @("# Screenshot tour $($started.ToString('yyyy-MM-dd HH:mm'))", '', "**$line**", '')
    $show = @($rows | Where-Object { $_.Status -ne 'same' })
    if ($show) {
        $text += '| Status | Picture | What it shows | Note |', '| --- | --- | --- | --- |'
        $order = 'unreachable', 'failed', 'missing', 'changed', 'new', 'skipped'
        $text += $show | Sort-Object { [array]::IndexOf($order, $_.Status) }, Picture |
            ForEach-Object { "| $($_.Status) | $($_.Picture) | $($_.What) | $($_.Note -replace '\|', '/') |" }
    }
    # What the menu tour noticed by itself (UiTour.Check). Hints: some are meant to be that way.
    if (Test-Path "$raw\faults.txt") {
        $faults = @(Get-Content -LiteralPath "$raw\faults.txt" -Encoding utf8 | ForEach-Object { $p = $_.Split("`t"); [pscustomobject]@{ Shot = $p[0]; Kind = $p[1]; What = $p[2] } })
        if ($faults) {
            $text += '', '## Look at these', '', 'Possible faults the tour noticed by itself. They do not fail the run.'
            foreach ($kind in $faults | Group-Object Kind | Sort-Object Count) {
                $text += '', "**$($kind.Name)**", ''
                $text += $kind.Group | Group-Object Shot | ForEach-Object {
                    $list = @($_.Group.What | Select-Object -Unique)
                    "- $($_.Name): $(($list | Select-Object -First 5) -join '; ')$(if ($list.Count -gt 5) { "; and $($list.Count - 5) more" })" }
            }
        }
    }
    $text += '', 'Changed pictures: `changed` (approved on the left, new on the right, differences in red). All pictures: `shots`.'
    if (!$cases.Count) {
        $text += '', 'Unity ran no tests. Is this project open in Unity? Compile errors, if any (full log: `unity.log`):', ''
        $text += @(Select-String "$latest\unity.log" -Pattern 'error CS\d+' -ErrorAction SilentlyContinue | ForEach-Object { '- ' + $_.Line.Trim() } | Select-Object -Unique -First 5)
    }
    [IO.File]::WriteAllLines("$latest\summary.md", [string[]]$text)
    Write-Host $line
    Write-Host 'Read build\ui-tour\latest\summary.md, then only the pictures in build\ui-tour\latest\changed.'
    exit [int]($bad -gt 0)
} finally { $lock.Dispose() }
