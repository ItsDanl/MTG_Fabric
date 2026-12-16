param(
    [Parameter(Mandatory = $true)]
    [string]$ForgeGuiDirectory
)

$ErrorActionPreference = 'Stop'
$repo = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '../..')).Path
$source = Join-Path (Resolve-Path -LiteralPath $ForgeGuiDirectory).Path 'res'
if (!(Test-Path -LiteralPath (Join-Path $source 'cardsfolder/cardsfolder.zip')) -or
    !(Test-Path -LiteralPath (Join-Path $source 'formats/Sanctioned/Standard.txt'))) {
    throw 'Pass the prepared pinned Forge asset directory (build/forge-gui).'
}

# Disposable profile and assets. Never start HumanGameServer or write to the installed Forge profile.
$name = [Guid]::NewGuid().ToString('N')
$scratch = Join-Path $repo "build/offline-standard-proof/$name"
$assets = Join-Path $scratch 'forge-gui'
$tmp = Join-Path $scratch 'java-tmp'
$classes = Join-Path $scratch 'classes'
$profile = @{
    APPDATA = Join-Path $scratch 'roaming'
    LOCALAPPDATA = Join-Path $scratch 'local'
    USERPROFILE = Join-Path $scratch 'home'
    HOME = Join-Path $scratch 'home'
}
foreach ($dir in (@($assets, $tmp, $classes) + @($profile.Values))) {
    [void][IO.Directory]::CreateDirectory($dir)
}
& robocopy $source (Join-Path $assets 'res') /E /R:0 /W:0 /NFL /NDL /NJH /NJS
if ($LASTEXITCODE -gt 7) { throw "Could not copy the pinned Forge resources: $LASTEXITCODE" }

& mvn -q -o -f (Join-Path $repo 'bridge/pom.xml') package
if ($LASTEXITCODE -ne 0) { throw 'Could not build the local bridge. Install the pinned Forge modules before running this proof.' }
$jar = Join-Path $repo 'bridge/target/mtg-bridge.jar'
$fixture = Join-Path $PSScriptRoot 'mtgbridge/human/OfflineStandardProofTest.java'
& javac --release 17 -encoding UTF-8 -cp $jar -d $classes $fixture
if ($LASTEXITCODE -ne 0) { throw 'Could not compile the offline fixture.' }

$saved = @{}
foreach ($key in $profile.Keys) {
    $saved[$key] = [Environment]::GetEnvironmentVariable($key, 'Process')
    [Environment]::SetEnvironmentVariable($key, $profile[$key], 'Process')
}
Push-Location -LiteralPath $scratch
try {
    $log = Join-Path $scratch 'OfflineStandardProof.log'
    $jvm = @("-Duser.home=$($profile.HOME)", "-Djava.io.tmpdir=$tmp", '-Dfile.encoding=UTF-8', '-Djava.awt.headless=true')
    & java @jvm -cp "$classes;$jar" mtgbridge.human.OfflineStandardProofTest $assets $scratch |
        Tee-Object -FilePath $log
    if ($LASTEXITCODE -ne 0) { throw "Offline Standard proof failed. Log: $log" }
    Write-Output "Proof log: $log"
}
finally {
    Pop-Location
    foreach ($key in $saved.Keys) {
        [Environment]::SetEnvironmentVariable($key, $saved[$key], 'Process')
    }
}
