# Builds the Java side: Forge (once, into your local Maven repository ~/.m2) and our bridge.
#
# Usage (PowerShell, from the repo root):
#   .\tools\build-bridge.ps1            # build the bridge; builds Forge too if it isn't in ~/.m2 yet
#   .\tools\build-bridge.ps1 -Forge     # force a Forge rebuild (after updating vendor/forge or the patches)
#
# Output: bridge\target\mtg-bridge.jar + bridge\target\lib\*.jar  (Unity starts the server from these)
#
# Why "flatten": Forge's POMs use a ${revision} placeholder for their version. Without the flatten plugin,
# the POMs installed into ~/.m2 keep that placeholder and other projects (our bridge) can't resolve them.
# The plugin writes .flattened-pom.xml files next to Forge's POMs; it does not change Forge's sources.
param([switch]$Forge)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
Set-Location $root

$mvn = (Get-Command mvn -ErrorAction SilentlyContinue).Source
if (-not $mvn) { throw "Maven (mvn) not found on PATH. See docs/HANDOFF.md." }
if (-not (Test-Path "vendor/forge/pom.xml")) { throw "vendor/forge is missing. See docs/HANDOFF.md (B1)." }

$forgeInstalled = Test-Path "$env:USERPROFILE\.m2\repository\forge\forge-gui"
if ($Forge -or -not $forgeInstalled) {
    Write-Host "Building Forge (forge-core, forge-game, forge-ai, forge-gui). First time: several minutes..."
    Push-Location vendor/forge
    & $mvn -B -q -pl forge-gui -am -DskipTests -Dcheckstyle.skip org.codehaus.mojo:flatten-maven-plugin:1.7.0:flatten install
    $code = $LASTEXITCODE
    Pop-Location
    if ($code -ne 0) { throw "Forge build failed (exit $code)." }
}

Write-Host "Building the bridge..."
& $mvn -B -q -f bridge/pom.xml package
if ($LASTEXITCODE -ne 0) { throw "Bridge build failed (exit $LASTEXITCODE)." }
New-Item -ItemType Directory -Force build | Out-Null   # TeamBattleTest writes its game logs here
Write-Host "OK: bridge\target\mtg-bridge.jar"
