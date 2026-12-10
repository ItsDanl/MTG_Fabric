# Publishes the package made by package-windows.ps1 as an update on GitHub (public releases of this repo).
# Easiest: in Unity, menu  MTG Fabric > Publish update  (builds, packages, then runs this).
#
# What it does (needs the GitHub CLI "gh", signed in: winget install GitHub.cli, then gh auth login):
#   1. reads dist\MTG Fabric\version.json (game + engine versions)
#   2. release "game-<version>": the game update zip + the full zip (for new friends)
#   3. release "engine-<version>": the engine zip, only if that engine isn't published yet
#   4. release "updates": latest.json (what friends' games check), replaced every time
param([string]$Repo = 'ItsDanl/MTG_Fabric')
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
Set-Location $root

# Unity (and any window opened before gh was installed) keeps the PATH it started with, so gh may be missing from
# it: reload PATH from Windows' saved settings, and fall back to gh's usual install folder.
$env:Path = [Environment]::GetEnvironmentVariable('Path', 'Machine') + ';' + [Environment]::GetEnvironmentVariable('Path', 'User') + ';' + $env:Path
foreach ($dir in "$env:ProgramFiles\GitHub CLI", "$env:LOCALAPPDATA\Programs\GitHub CLI") { if (Test-Path (Join-Path $dir 'gh.exe')) { $env:Path += ';' + $dir } }
if (-not (Get-Command gh -ErrorAction SilentlyContinue)) { throw "GitHub CLI not found. Install it (winget install GitHub.cli), then run: gh auth login" }
# gh writes to stderr when something doesn't exist; with ErrorActionPreference Stop, PowerShell would treat that
# as a crash, so these checks look at the exit code only.
function Quietly([scriptblock]$cmd) { $old = $ErrorActionPreference; $ErrorActionPreference = 'Continue'; & $cmd 2>&1 | Out-Null; $code = $LASTEXITCODE; $ErrorActionPreference = $old; return $code }
if ((Quietly { gh auth status }) -ne 0) { throw "GitHub CLI isn't signed in. Run: gh auth login" }

$dist = Join-Path $root 'dist'
$v = Get-Content (Join-Path $dist 'MTG Fabric\version.json') -Raw | ConvertFrom-Json
$gameZip = Join-Path $dist "MTG-Fabric-game-$($v.game).zip"
$engineZip = Join-Path $dist "MTG-Fabric-engine-$($v.engine).zip"
$fullZip = Get-ChildItem $dist -Filter 'MTG-Fabric-20*.zip' | Sort-Object LastWriteTime -Descending | Select-Object -First 1
foreach ($f in $gameZip, $engineZip) { if (-not (Test-Path $f)) { throw "Missing $f. Run tools\package-windows.ps1 first." } }
$base = "https://github.com/$Repo/releases/download"

# gh prints progress and notes on stderr. When Unity runs this script, stderr is captured, and Windows PowerShell turns
# every captured stderr line into an error, which stops the script under ErrorActionPreference Stop even when gh
# succeeded. So gh's real result is its exit code; its messages are shown as plain text.
function Run-Gh { $old = $ErrorActionPreference; $ErrorActionPreference = 'Continue'; & gh.exe @args 2>&1 | ForEach-Object { Write-Host "  $_" }; $code = $LASTEXITCODE; $ErrorActionPreference = $old; $global:LASTEXITCODE = $code }
function Release-Exists($tag) { return (Quietly { gh release view $tag --repo $Repo }) -eq 0 }

Write-Host "1/3 Game $($v.game) ..."
$full = "MTG-Fabric-full-$($v.game).zip"
Copy-Item $fullZip.FullName (Join-Path $dist $full) -Force
if (Release-Exists "game-$($v.game)") {
    # A run that stopped halfway (e.g. after this release): upload its files again and carry on.
    Write-Host "  release exists: uploading its files again"
    Run-Gh release upload "game-$($v.game)" $gameZip (Join-Path $dist $full) --repo $Repo --clobber
    if ($LASTEXITCODE -ne 0) { throw "Couldn't upload the game files." }
} else {
    Run-Gh release create "game-$($v.game)" $gameZip (Join-Path $dist $full) --repo $Repo --title "Game $($v.game)" `
        --notes "Update: Settings > Updates in the game. New players: download $full, unzip, run MTG Fabric.exe."
    if ($LASTEXITCODE -ne 0) { throw "Couldn't create the game release." }
}

Write-Host "2/3 Engine $($v.engine) ..."
if (Release-Exists "engine-$($v.engine)") { Write-Host "  already published" }
else {
    Run-Gh release create "engine-$($v.engine)" $engineZip --repo $Repo --title "Engine $($v.engine)" --notes "Java runtime and Forge's card data."
    if ($LASTEXITCODE -ne 0) { throw "Couldn't create the engine release." }
}

Write-Host "3/3 latest.json ..."
$latest = [ordered]@{
    game   = [ordered]@{ version = $v.game; url = "$base/game-$($v.game)/$(Split-Path -Leaf $gameZip)"; size = (Get-Item $gameZip).Length }
    engine = [ordered]@{ version = $v.engine; url = "$base/engine-$($v.engine)/$(Split-Path -Leaf $engineZip)"; size = (Get-Item $engineZip).Length }
}
$file = Join-Path $dist 'latest.json'
# Without a byte-order mark: Windows PowerShell's "-Encoding utf8" adds one, which JSON readers may refuse.
[System.IO.File]::WriteAllText($file, ($latest | ConvertTo-Json), (New-Object System.Text.UTF8Encoding $false))
if (-not (Release-Exists 'updates')) {
    Run-Gh release create updates --repo $Repo --title 'Update check' --notes 'latest.json: what MTG Fabric checks for updates. Not a download.' --prerelease
    if ($LASTEXITCODE -ne 0) { throw "Couldn't create the updates release." }
}
Run-Gh release upload updates $file --repo $Repo --clobber
if ($LASTEXITCODE -ne 0) { throw "Couldn't upload latest.json." }

Write-Host "OK: published game $($v.game) (engine $($v.engine)). Friends: Settings > Updates > Check."
Write-Host "New players: https://github.com/$Repo/releases/tag/game-$($v.game)"
