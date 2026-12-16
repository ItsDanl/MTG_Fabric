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
$catalogPath = 'engine/build/forge-gui/res/formats/Sanctioned/Standard.txt'
$gamePaths = @('MTG Fabric.exe', 'MTG Fabric_Data/Managed/MTGFabric.Runtime.dll', $bridge, 'engine/package.txt') + $forgePaths
$enginePaths = @('engine/runtime/bin/java.exe', 'engine/build/forge-gui/res/cardsfolder/cardsfolder.zip')
$serverClass = 'mtgbridge/human/LocalStandardServer.class'
$boundsClass = 'mtgbridge/human/LocalStandardDeckBounds.class'
$classes = @($serverClass, $boundsClass)
$checks = 0

# The tiny text fixture is exactly Forge's sanctioned Standard.txt at 24b9d966
# (Card-Forge/forge, GPL-3.0). It does not require a vendor checkout or release archive.
$catalog = @'
[format]
Name:Standard
Order:101
Subtype:Standard
Type:Sanctioned
Sets:WOE, LCI, MKM, OTJ, BIG, BLB, DSK, FDN, DFT, TDM, FIN, EOE, SPM, TLA, ECL, TMT, SOS, MSH, HOB, FRA, TRK
Banned:Abuelo's Awakening; Badgermole Cub; Cori-Steel Cutter; Gran-Gran; Heartfire Hero; Hopeless Nightmare; Monstrous Rage; Proft's Eidetic Memory; Screaming Nemesis; Stormchaser's Talent; This Town Ain't Big Enough; Up the Beanstalk; Vivi Ornitier
'@
$lf = [string][char]10
$crlf = [string][char]13 + $lf
$catalog = $catalog.Replace($crlf, $lf) + $lf
$catalogBytes = [Text.Encoding]::UTF8.GetBytes($catalog)

function New-SyntheticJar([string[]]$Names, [string]$OversizeMember, [string]$EmptyMember) {
    $memory = [IO.MemoryStream]::new()
    try {
        $jar = [IO.Compression.ZipArchive]::new($memory, [IO.Compression.ZipArchiveMode]::Create, $true)
        try {
            foreach ($name in $Names) {
                $class = $jar.CreateEntry($name)
                $output = $class.Open()
                # Deliberately not executable Java bytecode: the validator reads only metadata.
                try {
                    $size = if ($name -ceq $OversizeMember) { 1MB + 1 } elseif ($name -ceq $EmptyMember) { 0 } else { 16 }
                    $body = [byte[]]::new($size)
                    $output.Write($body, 0, $body.Length)
                } finally { $output.Dispose() }
            }
        } finally { $jar.Dispose() }
        return ,$memory.ToArray()
    } finally { $memory.Dispose() }
}

function Write-Archive($Path, [string[]]$Entries, $EmptyEntry, [hashtable]$Members, [string]$VersionJson) {
    $zip = [IO.Compression.ZipFile]::Open($Path, [IO.Compression.ZipArchiveMode]::Create)
    try {
        foreach ($entry in $Entries + 'version.json') {
            $member = $zip.CreateEntry("MTG Fabric/$entry")
            if ($entry -eq $EmptyEntry) { continue }
            if ($Members.ContainsKey($entry)) {
                $body = $Members[$entry]
                $stream = $member.Open()
                try { $stream.Write($body, 0, $body.Length) } finally { $stream.Dispose() }
            } else {
                $writer = [IO.StreamWriter]::new($member.Open())
                try {
                    if ($entry -eq 'version.json') { $writer.Write($VersionJson) }
                    else { $writer.Write('fixture') }
                } finally { $writer.Dispose() }
            }
        }
    } finally { $zip.Dispose() }
}

function New-Fixture($Case, $Archive, $Omit, $Empty, $Include, [switch]$Standard, [hashtable]$Overrides, [string]$InsideVersion) {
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
        $values = @{}
        $archiveVersion = $version
        if ($Standard) {
            if ($name -ne $engineName) { $values[$bridge] = $validBridge }
            if ($name -ne $gameName) {
                $entries = @($entries) + $catalogPath
                $values[$catalogPath] = $catalogBytes
            }
        }
        if ($name -eq $Archive) {
            $entries = $entries | Where-Object { $_ -cne $Omit }
            if ($Include) { $entries = @($entries) + $Include }
            if ($Overrides) { foreach ($key in $Overrides.Keys) { $values[$key] = $Overrides[$key] } }
            if ($InsideVersion) { $archiveVersion = $InsideVersion }
        }
        Write-Archive (Join-Path $dist $name) $entries $(if ($name -eq $Archive) { $Empty }) $values $archiveVersion
    }
    $dist
}

function Expect-Failed($Dist, $MessagePattern, [switch]$Prepare, [switch]$RequireLocalStandard) {
    $message = $null
    try { & $validator -Dist $Dist -Prepare:$Prepare -RequireLocalStandard:$RequireLocalStandard }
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
    Expect-Failed $good "$fullName has an invalid Local Standard bridge JAR*" -RequireLocalStandard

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

    # The engine archive intentionally need not include Forge JARs. The old hash check still rejects
    # an otherwise-valid game archive changed after -Prepare.
    $changedGame = [IO.Compression.ZipFile]::Open((Join-Path $good $gameName), [IO.Compression.ZipArchiveMode]::Update)
    try {
        $entry = $changedGame.CreateEntry('MTG Fabric/extra-fixture.txt')
        $writer = [IO.StreamWriter]::new($entry.Open())
        try { $writer.Write('changed since verification') } finally { $writer.Dispose() }
    } finally { $changedGame.Dispose() }
    Expect-Failed $good "$gameName changed since packaging*"

    # Full + game need the launcher JAR. Full + engine need the loose pinned catalogue.
    # Exercise both LF and CRLF without using an actual package or even compiled class bytes.
    $validBridge = New-SyntheticJar $classes
    $canonical = New-Fixture 'local-standard' -Standard -Archive $engineName -Overrides @{
        $catalogPath = [Text.Encoding]::UTF8.GetBytes($catalog.Replace($lf, $crlf))
    }
    & $validator -Dist $canonical -Prepare -RequireLocalStandard
    & $validator -Dist $canonical -RequireLocalStandard
    $checks += 2

    $i = 0
    foreach ($name in $fullName, $gameName) {
        $i++
        foreach ($class in $classes) {
            $short = Split-Path -Leaf $class
            $missing = New-Fixture "standard-jar-$i-missing-$short" -Standard -Archive $name -Overrides @{
                $bridge = New-SyntheticJar @($classes | Where-Object { $_ -cne $class })
            }
            Expect-Failed $missing "$name bridge JAR missing $class*" -Prepare -RequireLocalStandard
            $duplicate = New-Fixture "standard-jar-$i-duplicate-$short" -Standard -Archive $name -Overrides @{
                $bridge = New-SyntheticJar ($classes + $class)
            }
            Expect-Failed $duplicate "$name bridge JAR must contain exactly one canonical $class*" -Prepare -RequireLocalStandard
        }
        $alias = New-Fixture "standard-jar-$i-alias" -Standard -Archive $name -Overrides @{
            $bridge = New-SyntheticJar ($classes + $serverClass.ToUpperInvariant())
        }
        Expect-Failed $alias "$name bridge JAR must contain exactly one canonical $serverClass*" -Prepare -RequireLocalStandard
        $emptyClass = New-Fixture "standard-jar-$i-empty" -Standard -Archive $name -Overrides @{
            $bridge = New-SyntheticJar $classes -EmptyMember $boundsClass
        }
        Expect-Failed $emptyClass "$name bridge JAR has an invalid size for $boundsClass*" -Prepare -RequireLocalStandard
        $largeClass = New-Fixture "standard-jar-$i-oversize-class" -Standard -Archive $name -Overrides @{
            $bridge = New-SyntheticJar $classes -OversizeMember $serverClass
        }
        Expect-Failed $largeClass "$name bridge JAR has an invalid size for $serverClass*" -Prepare -RequireLocalStandard
        $largeJar = New-Fixture "standard-jar-$i-oversize" -Standard -Archive $name -Overrides @{
            $bridge = [byte[]]::new(4MB + 1)
        }
        Expect-Failed $largeJar "$name has an invalid size for MTG Fabric/$bridge*" -Prepare -RequireLocalStandard
        $dupJar = New-Fixture "standard-jar-$i-outer-duplicate" -Standard -Archive $name -Include $bridge
        Expect-Failed $dupJar "$name must contain exactly one canonical MTG Fabric/$bridge*" -Prepare -RequireLocalStandard
    }

    $i = 0
    foreach ($name in $fullName, $engineName) {
        $i++
        $missingCatalog = New-Fixture "standard-pin-$i-missing" -Standard -Archive $name -Omit $catalogPath
        Expect-Failed $missingCatalog "$name missing MTG Fabric/$catalogPath*" -Prepare -RequireLocalStandard
        $wrongCatalog = New-Fixture "standard-pin-$i-wrong" -Standard -Archive $name -Overrides @{
            $catalogPath = [Text.Encoding]::UTF8.GetBytes($catalog.Replace('Name:Standard', 'Name:Commander'))
        }
        Expect-Failed $wrongCatalog "$name Standard catalog does not match the reviewed Forge pin*" -Prepare -RequireLocalStandard
        $dupCatalog = New-Fixture "standard-pin-$i-duplicate" -Standard -Archive $name -Include $catalogPath
        Expect-Failed $dupCatalog "$name must contain exactly one canonical MTG Fabric/$catalogPath*" -Prepare -RequireLocalStandard
        $aliasCatalog = New-Fixture "standard-pin-$i-alias" -Standard -Archive $name -Include $catalogPath.ToUpperInvariant()
        Expect-Failed $aliasCatalog "$name must contain exactly one canonical MTG Fabric/$catalogPath*" -Prepare -RequireLocalStandard
        $largeCatalog = New-Fixture "standard-pin-$i-oversize" -Standard -Archive $name -Overrides @{
            $catalogPath = [byte[]]::new(16KB + 1)
        }
        Expect-Failed $largeCatalog "$name has an invalid size for MTG Fabric/$catalogPath*" -Prepare -RequireLocalStandard
    }

    $staleVersion = [ordered]@{ game = $gameVersion; engine = 'forge-other-java25.0.1' } | ConvertTo-Json -Compress
    $stale = New-Fixture 'standard-wrong-engine-version' -Standard -Archive $engineName -InsideVersion $staleVersion
    Expect-Failed $stale "$engineName version mismatch*" -Prepare -RequireLocalStandard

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
