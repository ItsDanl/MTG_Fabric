# Run with Windows PowerShell 5.1 or PowerShell 7; no dependencies or release access.
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.IO.Compression
Add-Type -AssemblyName System.IO.Compression.FileSystem

$here = [IO.Path]::GetFullPath($PSScriptRoot)
$validator = Join-Path $here 'check-package.ps1'
[xml]$pom = Get-Content -LiteralPath (Join-Path (Split-Path -Parent $here) 'bridge/pom.xml') -Raw
$forgeVersion = [string]$pom.project.properties.'forge.version'
$parent = [IO.Path]::GetFullPath([IO.Path]::GetTempPath())
$prefix = 'mtgfabric-check-package-'
$work = Join-Path $parent ($prefix + [Guid]::NewGuid().ToString('N'))
[IO.Directory]::CreateDirectory($work) | Out-Null
$gameVersion = '2026.12.31.235959'
$engineVersion = 'forge-fixture-java25.0.1'
$fullName = 'MTG-Fabric-2026-12-31.zip'
$gameName = "MTG-Fabric-game-$gameVersion.zip"
$engineName = "MTG-Fabric-engine-$engineVersion.zip"
$version = [ordered]@{ game = $gameVersion; engine = $engineVersion } | ConvertTo-Json -Compress
$forgePaths = @('ai', 'core', 'game', 'gui' | ForEach-Object { "engine/bridge/target/lib/forge-$_-$forgeVersion.jar" })
$bridge = 'engine/bridge/target/mtg-bridge.jar'
$noticeRoot = Join-Path (Split-Path -Parent $here) 'unity/Assets/MTGFabric/Resources'
$noticePaths = @{
    'LICENSES/Fonts.md' = 'Fonts/LICENSES.md'
    'LICENSES/Sounds.md' = 'Audio/LICENSES.md'
    'LICENSES/UI.md' = 'UI/LICENSES.md'
    'LICENSES/Mats.md' = 'Mats/LICENSES.md'
}
$sourcePaths = @('source/bridge/pom.xml', 'source/bridge/src/mtgbridge/human/HumanGameServer.java', 'source/patches/README.md',
    'source/patches/forge-0001-shared-turns-individual-life.patch', 'source/patches/forge-0002-max-life-loss-per-turn.patch',
    'source/patches/forge-0003-free-mulligan-commander.patch')
$licensePaths = @('LICENSES/NOTICE.txt', 'LICENSES/Forge-GPL-3.0.txt') + @($noticePaths.Keys) + $sourcePaths
$gamePaths = @('MTG Fabric.exe', 'MTG Fabric_Data/Managed/MTGFabric.Runtime.dll', $bridge, 'engine/package.txt') + $forgePaths + $licensePaths
$javaLicense = 'engine/runtime/legal/java.base/LICENSE'
$enginePaths = @('engine/runtime/bin/java.exe', $javaLicense, 'engine/build/forge-gui/res/cardsfolder/cardsfolder.zip')
$checks = 0

function Write-Archive($Path, [string[]]$Entries, $EmptyEntry, $WrongNotice) {
    $zip = [IO.Compression.ZipFile]::Open($Path, [IO.Compression.ZipArchiveMode]::Create)
    try {
        foreach ($entry in $Entries + 'version.json') {
            $member = $zip.CreateEntry("MTG Fabric/$entry")
            if ($entry -eq $EmptyEntry) { continue }
            if ($entry -ne $WrongNotice -and $noticePaths.ContainsKey($entry)) {
                $data = [IO.File]::ReadAllBytes((Join-Path $noticeRoot $noticePaths[$entry]))
                $stream = $member.Open()
                try { $stream.Write($data, 0, $data.Length) } finally { $stream.Dispose() }
                continue
            }
            $writer = [IO.StreamWriter]::new($member.Open())
            try {
                if ($entry -eq 'version.json') { $writer.Write($version) }
                else { $writer.Write('fixture') }
            } finally { $writer.Dispose() }
        }
    } finally { $zip.Dispose() }
}

function New-Fixture($Case, $Archive, $Omit, $Empty, $Include, $WrongNotice) {
    $dist = Join-Path $work $Case
    $staging = Join-Path $dist 'MTG Fabric'
    [IO.Directory]::CreateDirectory($staging) | Out-Null
    [IO.File]::WriteAllText((Join-Path $staging 'version.json'), $version)
    $paths = [ordered]@{}
    $paths[$fullName] = $gamePaths + $enginePaths
    $paths[$gameName] = $gamePaths
    $paths[$engineName] = $enginePaths
    foreach ($name in $paths.Keys) {
        $entries = $paths[$name]
        if ($name -eq $Archive) {
            $entries = $entries | Where-Object { $_ -ne $Omit }
            if ($Include) { $entries = @($entries) + $Include }
        }
        Write-Archive (Join-Path $dist $name) $entries $(if ($name -eq $Archive) { $Empty }) $(if ($name -eq $Archive) { $WrongNotice })
    }
    $dist
}

function Expect-Failed($Dist, $MessagePattern, [switch]$Prepare) {
    $message = $null
    try { & $validator -Dist $Dist -Prepare:$Prepare }
    catch { $message = $_.Exception.Message }
    if (!$message -or $message -notlike $MessagePattern) {
        throw "Expected failure like '$MessagePattern', got '$message'."
    }
    if ($Prepare -and (Test-Path -LiteralPath (Join-Path $Dist 'verified.json'))) {
        throw 'A broken archive was marked as verified.'
    }
    $script:checks++
}

try {
    $good = New-Fixture 'complete'
    & $validator -Dist $good -Prepare
    & $validator -Dist $good
    $checks += 2

    # All five Java artifacts are required independently in full installers and game-only updates.
    $i = 0
    foreach ($name in $fullName, $gameName) {
        foreach ($file in @($bridge) + $forgePaths) {
            $i++
            $bad = New-Fixture "missing-$i" -Archive $name -Omit $file
            Expect-Failed $bad "$name missing $file*" -Prepare
        }
    }

    $one = $forgePaths[0]
    $empty = New-Fixture 'empty-forge' -Archive $gameName -Empty $one
    Expect-Failed $empty "$gameName *$one*" -Prepare
    $wrong = New-Fixture 'wrong-version' -Archive $fullName -Omit $one -Include 'engine/bridge/target/lib/forge-ai-0.0.0.jar'
    Expect-Failed $wrong "$fullName missing $one*" -Prepare

    # Every Forge-bearing artifact carries source and notices. Java's own legal text travels with Java.
    $i = 0
    foreach ($name in $fullName, $gameName) {
        foreach ($file in $licensePaths) {
            $i++
            $bad = New-Fixture "missing-notice-$i" -Archive $name -Omit $file
            Expect-Failed $bad "$name missing $file*" -Prepare
        }
    }
    foreach ($name in $fullName, $engineName) {
        $i++
        $bad = New-Fixture "missing-legal-$i" -Archive $name -Omit $javaLicense
        Expect-Failed $bad "$name missing $javaLicense*" -Prepare
    }
    $empty = New-Fixture 'empty-ui-notice' -Archive $fullName -Empty 'LICENSES/UI.md'
    Expect-Failed $empty "$fullName has empty LICENSES/UI.md*" -Prepare
    $changed = New-Fixture 'changed-mats-notice' -Archive $gameName -WrongNotice 'LICENSES/Mats.md'
    Expect-Failed $changed "$gameName does not match repository notice LICENSES/Mats.md*" -Prepare
    $sounds = New-Fixture 'local-sounds' -Archive $gameName -Include 'sOuNdS\fixture.wav'
    Expect-Failed $sounds "$gameName contains excluded folder Sounds*" -Prepare
    $qa = New-Fixture 'local-qa' -Archive $fullName -Include 'engine/content/DEVTESTS/saved/fixture.txt'
    Expect-Failed $qa "$fullName contains excluded folder engine/content/devtests*" -Prepare

    # Distinct ZIP spellings can refer to the same Windows destination. Reject ambiguity before a receipt.
    $duplicate = New-Fixture 'duplicate-notice' -Archive $fullName -Include 'LICENSES/UI.md'
    Expect-Failed $duplicate "$fullName contains duplicate Windows member names*" -Prepare
    $duplicateCase = New-Fixture 'duplicate-notice-case' -Archive $gameName -Include 'licenses/MATS.md'
    Expect-Failed $duplicateCase "$gameName contains duplicate Windows member names*" -Prepare
    $duplicateSeparator = New-Fixture 'duplicate-notice-separator' -Archive $fullName -Include 'LICENSES\Fonts.md'
    Expect-Failed $duplicateSeparator "$fullName contains duplicate Windows member names*" -Prepare
    $noncanonical = New-Fixture 'noncanonical-source' -Archive $gameName -Omit 'source/bridge/pom.xml' -Include 'source/bridge/POM.XML'
    Expect-Failed $noncanonical "$gameName uses noncanonical spelling for source/bridge/pom.xml*" -Prepare
    $noncanonicalDirectory = New-Fixture 'noncanonical-directory' -Archive $gameName -Omit 'engine/package.txt' -Include 'engine/package.txt/'
    Expect-Failed $noncanonicalDirectory "$gameName uses noncanonical spelling for engine/package.txt*" -Prepare
    $javaAlias = New-Fixture 'unintended-java' -Archive $gameName -Include 'engine/RUNTIME/bin/JAVA.EXE'
    Expect-Failed $javaAlias 'Game download unexpectedly contains the Java runtime*' -Prepare

    # The engine archive intentionally need not include Forge JARs. The old hash check still rejects
    # an otherwise-valid game archive changed after -Prepare.
    $changedGame = [IO.Compression.ZipFile]::Open((Join-Path $good $gameName), [IO.Compression.ZipArchiveMode]::Update)
    try {
        $entry = $changedGame.CreateEntry('MTG Fabric/extra-fixture.txt')
        $writer = [IO.StreamWriter]::new($entry.Open())
        try { $writer.Write('changed since verification') } finally { $writer.Dispose() }
    } finally { $changedGame.Dispose() }
    Expect-Failed $good "$gameName changed since packaging*"

    Write-Host "Package validator: $checks checks passed (temporary fixtures only)."
} finally {
    # Only remove the fresh test directory directly under the system temporary folder.
    $resolved = (Resolve-Path -LiteralPath $work).Path
    if ([IO.Path]::GetDirectoryName($resolved) -eq $parent.TrimEnd([IO.Path]::DirectorySeparatorChar) -and
        [IO.Path]::GetFileName($resolved).StartsWith($prefix) -and
        -not ((Get-Item -LiteralPath $resolved).Attributes -band [IO.FileAttributes]::ReparsePoint)) {
        Remove-Item -LiteralPath $resolved -Force -Recurse
    }
}
