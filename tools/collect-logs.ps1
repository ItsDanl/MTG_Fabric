# Collects MTG Fabric's logs into one zip on the Desktop, to send to whoever helps you (Discord is fine).
# Works even when the game won't start: friends double-click "Collect logs.cmd" in the game folder, which runs this.
# Nothing is uploaded anywhere; the zip only holds logs (no decks, no saves, no passwords).
#
# What goes in:
#   Player.log / Player-prev.log   Unity's own log of this run and the one before (errors, crashes)
#   Logs\                          our logs: Forge engine, network, updates, errors, unexpected exits
#   Crashes\ (newest 3)            Unity's crash reports (written when the game itself crashes)
#   hs_err_pid*.log                Java's crash reports (written when the Forge engine crashes)
#   version.json + system.txt      installed versions, Windows, graphics card, memory
param([string]$Install = (Split-Path -Parent $PSScriptRoot))
$ErrorActionPreference = 'Continue'
$data = Join-Path $env:USERPROFILE 'AppData\LocalLow\MTG Fabric\MTG Fabric'
$crashes = Join-Path $env:TEMP 'MTG Fabric\MTG Fabric\Crashes'
$stamp = Get-Date -Format 'yyyy-MM-dd_HHmm'
$work = Join-Path $env:TEMP "mtgfabric-logs-$stamp"
New-Item -ItemType Directory -Force $work | Out-Null

function Grab($from, $to) {
    # Copy-Item fails on a file the running game still has open; reading it with sharing allowed works.
    try {
        $in = [System.IO.File]::Open($from, 'Open', 'Read', 'ReadWrite')
        try { $out = [System.IO.File]::Create($to); try { $in.CopyTo($out) } finally { $out.Dispose() } } finally { $in.Dispose() }
    } catch { Add-Content (Join-Path $work 'missing.txt') "$from : $_" }
}

foreach ($f in 'Player.log', 'Player-prev.log') { if (Test-Path (Join-Path $data $f)) { Grab (Join-Path $data $f) (Join-Path $work $f) } }
if (Test-Path (Join-Path $data 'Logs')) {
    New-Item -ItemType Directory -Force (Join-Path $work 'Logs') | Out-Null
    # The newest 40 files are plenty (protocol logs can be many and large).
    Get-ChildItem (Join-Path $data 'Logs') -File | Sort-Object LastWriteTime -Descending | Select-Object -First 40 |
        ForEach-Object { Grab $_.FullName (Join-Path $work "Logs\$($_.Name)") }
}
if (Test-Path $crashes) {
    Get-ChildItem $crashes -Directory | Sort-Object LastWriteTime -Descending | Select-Object -First 3 | ForEach-Object {
        $to = Join-Path $work "Crashes\$($_.Name)"
        New-Item -ItemType Directory -Force $to | Out-Null
        Get-ChildItem $_.FullName -File | ForEach-Object { Grab $_.FullName (Join-Path $to $_.Name) }
    }
}
foreach ($dir in $Install, (Join-Path $Install 'engine')) {
    if (Test-Path $dir) { Get-ChildItem $dir -Filter 'hs_err_pid*.log' -File -ErrorAction SilentlyContinue | ForEach-Object { Grab $_.FullName (Join-Path $work $_.Name) } }
}
if (Test-Path (Join-Path $Install 'version.json')) { Grab (Join-Path $Install 'version.json') (Join-Path $work 'version.json') }

$os = Get-CimInstance Win32_OperatingSystem -ErrorAction SilentlyContinue
$gpu = Get-CimInstance Win32_VideoController -ErrorAction SilentlyContinue
$cpu = Get-CimInstance Win32_Processor -ErrorAction SilentlyContinue
@(
    "Collected: $(Get-Date -Format 'yyyy-MM-dd HH:mm:ss')"
    "Game folder: $Install"
    "Windows: $($os.Caption) $($os.Version) ($($os.OSArchitecture))"
    "Memory: $([math]::Round($os.TotalVisibleMemorySize / 1MB, 1)) GB total, $([math]::Round($os.FreePhysicalMemory / 1MB, 1)) GB free"
    "CPU: $($cpu.Name)"
    ($gpu | ForEach-Object { "Graphics: $($_.Name), driver $($_.DriverVersion) ($($_.DriverDate))" })
    "Game folder files:"
    (Get-ChildItem $Install -ErrorAction SilentlyContinue | ForEach-Object { "  $($_.Name)" })
) | Set-Content (Join-Path $work 'system.txt')

$desktop = [Environment]::GetFolderPath('Desktop')   # also right when the Desktop is in OneDrive
$zip = Join-Path $desktop "MTG Fabric logs $stamp.zip"
if (Test-Path $zip) { Remove-Item $zip -Force }
Compress-Archive -Path (Join-Path $work '*') -DestinationPath $zip
Remove-Item -Recurse -Force $work -ErrorAction SilentlyContinue
Write-Host ""
Write-Host "Done: $zip"
Write-Host "Send that file (drag it into Discord)."
Start-Process explorer.exe "/select,`"$zip`""
