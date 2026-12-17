# Makes the zip you send to friends: dist\MTG-Fabric-<date>.zip
#
# Friends need NOTHING installed: the zip holds the game, its own Java runtime (made here with jlink) and Forge's data.
#
# Easiest: in Unity, menu  MTG Fabric > Make zip for friends  (does all of the below and opens the folder).
# By hand:
#   1. .\tools\build-bridge.ps1                (Java side)
#   2. In Unity: menu  MTG Fabric > Build Windows   (writes unity\Builds\Windows\MTG Fabric.exe)
#   3. (PowerShell, repo root)  .\tools\package-windows.ps1
#
# Layout of the package (the "engine" folder mirrors this repo, so the game finds everything the same way):
#   MTG Fabric\MTG Fabric.exe ...            the Unity game
#   MTG Fabric\engine\runtime\               Java (jlink image, ~80 MB)
#   MTG Fabric\engine\bridge\target\         mtg-bridge.jar + lib\ (Forge and libraries)
#   MTG Fabric\engine\bridge\test-decks\     starter decks
#   MTG Fabric\engine\build\forge-gui\res\   Forge's data, cards packed in one zip (make-forge-runtime.ps1)
#   MTG Fabric\engine\content\               our custom cards and boss emblems
#   MTG Fabric\engine\package.txt            marker: "this is a packaged game"
#   MTG Fabric\source\ and LICENSES\         GPL: Forge's licence, our Forge patches and bridge source
param(
    [string]$Jdk = $env:JAVA_HOME,
    [ValidatePattern('^[0-9]{8}-[0-9]{6}-[0-9]+$')][string]$RunId,
    [ValidateScript({ $_ -cmatch '\Ar[a-z0-9]{1,15}\z' })][string]$EngineRevision
)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
if ($EngineRevision -and !$RunId) {
    throw '-EngineRevision requires a new -RunId, not the reusable default dist folder.'
}
if ($EngineRevision -and (Test-Path -LiteralPath (Join-Path $root "dist\releases\$RunId"))) {
    throw '-EngineRevision requires an unused release output directory.'
}
Set-Location $root

$game = Join-Path $root 'unity\Builds\Windows'
$jar = Join-Path $root 'bridge\target\mtg-bridge.jar'
if (-not (Test-Path "$game\MTG Fabric.exe")) { throw "No Unity build. In Unity use the menu: MTG Fabric > Build Windows." }
if (-not (Test-Path $jar)) { throw "No bridge jar. Run .\tools\build-bridge.ps1 first." }
if (-not $Jdk -or -not (Test-Path "$Jdk\bin\jlink.exe")) {
    # No JAVA_HOME (e.g. started from Unity): use the JDK that "java" on the PATH belongs to.
    $java = Get-Command java.exe -ErrorAction SilentlyContinue
    if ($java) { $Jdk = Split-Path -Parent (Split-Path -Parent $java.Source) }
}
if (-not $Jdk -or -not (Test-Path "$Jdk\bin\jlink.exe")) { throw "jlink not found. Set JAVA_HOME to a JDK (17 or newer), or pass -Jdk <folder>." }

# Unity copies a stock launcher. Only the game assembly reflects changes to runtime code.
$newestCs = Get-ChildItem unity\Assets\MTGFabric\Scripts\Runtime -Recurse -Filter *.cs | Sort-Object LastWriteTime -Descending | Select-Object -First 1
if ($newestCs.LastWriteTime -gt (Get-Item "$game\MTG Fabric_Data\Managed\MTGFabric.Runtime.dll").LastWriteTime) {
    Write-Warning "The Unity build is older than $($newestCs.Name). Rebuild it (MTG Fabric > Build Windows) unless you know it's fine."
}

# Cards in one zip (fast startup on friends' PCs too).
& (Join-Path $PSScriptRoot 'make-forge-runtime.ps1')

$date = Get-Date -Format 'yyyy-MM-dd'
$dist = Join-Path $root 'dist'
if ($RunId) { $dist = Join-Path $dist "releases\$RunId" }
if ($EngineRevision) {
    # Reserve the fresh run even if another process created only an archive, not a staging tree.
    New-Item -ItemType Directory -Path (Split-Path -Parent $dist) -Force | Out-Null
    New-Item -ItemType Directory -Path $dist -ErrorAction Stop | Out-Null
}
$out = Join-Path $dist 'MTG Fabric'
$engine = Join-Path $out 'engine'
# Only ever deletes inside dist\ (a fresh package every time).
if (Test-Path $out) {
    if ($RunId -or (Resolve-Path -LiteralPath $out).Path -ne (Join-Path $root 'dist\MTG Fabric') -or
        ((Get-Item -LiteralPath $out).Attributes -band [IO.FileAttributes]::ReparsePoint)) { throw "Unexpected staging folder: $out" }
    Remove-Item -Recurse -Force -LiteralPath $out
}
New-Item -ItemType Directory -Force $engine | Out-Null

function Mirror($from, $to, [string[]]$extra = @()) {
    robocopy $from $to /MIR /NFL /NDL /NJH /NJS /NP @extra | Out-Null
    if ($LASTEXITCODE -ge 8) { throw "Copy failed: $from (robocopy exit $LASTEXITCODE)" }
}

Write-Host "1/5 Game ..."
# Sounds beside an existing player build are local overrides, not part of a release.
Mirror $game $out @('/XD', (Join-Path $game 'MTG Fabric_BurstDebugInformation_DoNotShip'), (Join-Path $game 'Sounds'))

Write-Host "2/5 Java runtime (jlink) ..."
# java.se = every standard Java module Forge might touch (AWT image classes, XML, SQL types, scripting...);
# jdk.unsupported for libraries that use sun.misc.Unsafe; jdk.zipfs/jdk.charsets for zip files and text encodings.
& "$Jdk\bin\jlink.exe" --add-modules java.se,jdk.unsupported,jdk.zipfs,jdk.charsets `
    --strip-debug --no-header-files --no-man-pages --output (Join-Path $engine 'runtime')
if ($LASTEXITCODE -ne 0) { throw "jlink failed (exit $LASTEXITCODE). Try another JDK: -Jdk 'C:\Program Files\Eclipse Adoptium\jdk-21...'" }

Write-Host "3/5 Engine: bridge, Forge data, custom cards, decks ..."
New-Item -ItemType Directory -Force "$engine\bridge\target" | Out-Null
Copy-Item $jar "$engine\bridge\target\"
Mirror (Join-Path $root 'bridge\target\lib') "$engine\bridge\target\lib"
Mirror (Join-Path $root 'build\forge-gui') "$engine\build\forge-gui"
$content = Join-Path $root 'content'
# Developer board fixtures and locally saved QA boards are not necessary for ordinary play.
Mirror $content "$engine\content" @('/XD', (Join-Path $content 'devtests'))
Mirror (Join-Path $root 'bridge\test-decks') "$engine\bridge\test-decks" @('/XF', 'test-*')   # test-* decks are for automated tests only
Set-Content "$engine\package.txt" "MTG Fabric package $date. The game uses this folder as its engine (see ForgeServerSettings.FindRoot)."

Write-Host "4/5 Licences and source (GPL) ..."
$lic = Join-Path $out 'LICENSES'
New-Item -ItemType Directory -Force $lic | Out-Null
Copy-Item (Join-Path $root 'vendor\forge\LICENSE') (Join-Path $lic 'Forge-GPL-3.0.txt')
Copy-Item (Join-Path $root 'unity\Assets\MTGFabric\Resources\Fonts\LICENSES.md') (Join-Path $lic 'Fonts.md')
Copy-Item (Join-Path $root 'unity\Assets\MTGFabric\Resources\Audio\LICENSES.md') (Join-Path $lic 'Sounds.md')
Copy-Item (Join-Path $root 'unity\Assets\MTGFabric\Resources\UI\LICENSES.md') (Join-Path $lic 'UI.md')
Copy-Item (Join-Path $root 'unity\Assets\MTGFabric\Resources\Mats\LICENSES.md') (Join-Path $lic 'Mats.md')
$forgeCommit = (Get-Content (Join-Path $root 'vendor\forge\.git\HEAD') -Raw).Trim()
@"
MTG Fabric is a free, non-commercial game made for friends. It is not affiliated with Wizards of the Coast.
Magic: The Gathering card names and text are property of Wizards of the Coast. Card images are downloaded
from Scryfall (https://scryfall.com) on first use; none are included.

Rules engine: Forge (https://github.com/Card-Forge/forge), GPL-3.0 (Forge-GPL-3.0.txt), commit $forgeCommit,
with the small changes in ..\source\patches. Our bridge to Forge is in ..\source\bridge (also GPL-3.0).
Java runtime in engine\runtime: OpenJDK, GPL-2.0 with the Classpath Exception (see engine\runtime\legal).
Bundled fonts, sounds, UI art and playmats: see Fonts.md, Sounds.md, UI.md and Mats.md.
Local sound overrides and developer test boards are not distributed.
"@ | Set-Content (Join-Path $lic 'NOTICE.txt')
$src = Join-Path $out 'source'
Mirror (Join-Path $root 'patches') "$src\patches"
Mirror (Join-Path $root 'bridge\src') "$src\bridge\src"
Copy-Item (Join-Path $root 'bridge\pom.xml') "$src\bridge\"
Copy-Item (Join-Path $root 'docs\FRIENDS-README.txt') (Join-Path $out 'README.txt')
Copy-Item (Join-Path $root 'docs\TAILSCALE.md') (Join-Path $out 'TAILSCALE.md')
# "Collect logs.cmd": puts every log in one zip on the Desktop, even when the game won't start (tools\collect-logs.ps1).
Copy-Item (Join-Path $PSScriptRoot 'collect-logs.ps1') (Join-Path $engine 'collect-logs.ps1')
Copy-Item (Join-Path $PSScriptRoot 'Collect logs.cmd') (Join-Path $out 'Collect logs.cmd')

# Versions (Settings > Updates compares them with the newest release; see Updater.cs and publish-update.ps1):
#   game   = when this package was made (UTC), sortable: 2026.12.08.093000
#   engine = Forge's commit + optional immutable artifact revision + the actual Java runtime's version
$gameVersion = [DateTime]::UtcNow.ToString('yyyy.MM.dd.HHmmss')
$javaVersion = ((Get-Content (Join-Path $engine 'runtime\release') | Where-Object { $_ -like 'JAVA_VERSION=*' }) -replace 'JAVA_VERSION=|"', '')
. "$PSScriptRoot\package-identity.ps1"
$identityArgs = @{ Date = $date; GameVersion = $gameVersion; ForgeCommit = $forgeCommit; JavaVersion = $javaVersion }
if ($EngineRevision) { $identityArgs.EngineRevision = $EngineRevision }
$identity = Get-FabricPackageIdentity @identityArgs
$identity.Version | ConvertTo-Json | Set-Content (Join-Path $out 'version.json')

Write-Host "5/5 Zipping ..."
# Three zips: the full game (new friends), and the two update parts (Settings > Updates):
#   game   = everything but the Java runtime and Forge's card data
#   engine = exactly those two folders (+ version.json)
$zip = Join-Path $dist $identity.FullArchive
$gameZip = Join-Path $dist $identity.GameArchive
$engineZip = Join-Path $dist $identity.EngineArchive
# Windows' built-in tar writes standard zip files (-a picks the format from the .zip name) and is much faster than Compress-Archive.
Push-Location $dist
tar.exe -a -c -f $zip 'MTG Fabric'
$code = $LASTEXITCODE
if ($code -eq 0) { tar.exe -a -c -f $gameZip --exclude 'MTG Fabric/engine/runtime' --exclude 'MTG Fabric/engine/build' 'MTG Fabric'; $code = $LASTEXITCODE }
if ($code -eq 0) { tar.exe -a -c -f $engineZip 'MTG Fabric/engine/runtime' 'MTG Fabric/engine/build' 'MTG Fabric/version.json'; $code = $LASTEXITCODE }
Pop-Location
if ($code -ne 0) { throw "Zipping failed (exit $code)." }

foreach ($z in $zip, $gameZip, $engineZip) { Write-Host ("  {0} ({1} MB)" -f (Split-Path -Leaf $z), [math]::Round((Get-Item $z).Length / 1MB)) }
Write-Host "OK: game $gameVersion, engine $($identity.Version.engine). Test it: unzip somewhere else, run MTG Fabric.exe, start a game."
