param(
    [Parameter(Mandatory)][string]$Dist,
    [switch]$Prepare,
    [switch]$RequireLocalStandard
)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.IO.Compression.FileSystem

function Get-UniqueStandardMember($Zip, [string]$Name, [string]$Container) {
    # Exact, canonical paths only. Also reject case or separator aliases that could
    # collide when the package is unpacked on Windows.
    $members = @($Zip.Entries | Where-Object {
        [string]::Equals($_.FullName.Replace('\', '/'), $Name, [StringComparison]::OrdinalIgnoreCase)
    } | Select-Object -First 2)
    if ($members.Count -eq 0) { throw "$Container missing $Name" }
    if ($members.Count -ne 1 -or $members[0].FullName -cne $Name) {
        throw "$Container must contain exactly one canonical $Name"
    }
    $members[0]
}

function Read-BoundedStandardMember($Entry, [int]$Limit, [string]$Container) {
    if ($Entry.Length -le 0 -or $Entry.Length -gt $Limit -or
        $Entry.CompressedLength -le 0 -or $Entry.CompressedLength -gt ($Limit + 64KB)) {
        throw "$Container has an invalid size for $($Entry.FullName)"
    }

    # ZipArchive needs seekable input to inspect the nested JAR. Do not let it copy
    # an unbounded decompressed stream into memory or write any member to disk.
    $bytes = [byte[]]::new([int]$Entry.Length)
    $data = $Entry.Open()
    try {
        $offset = 0
        while ($offset -lt $bytes.Length) {
            $count = $data.Read($bytes, $offset, $bytes.Length - $offset)
            if ($count -le 0) { throw "$Container has a truncated $($Entry.FullName)" }
            $offset += $count
        }
        if ($data.ReadByte() -ne -1) { throw "$Container has an invalid size for $($Entry.FullName)" }
    } finally { $data.Dispose() }
    return ,$bytes
}

function Assert-StandardBridge($Zip, [string]$Path, [string]$Container) {
    $entry = Get-UniqueStandardMember $Zip $Path $Container
    $bytes = Read-BoundedStandardMember $entry 4MB $Container
    $buffer = [IO.MemoryStream]::new($bytes, $false)
    try {
        try { $bridge = [IO.Compression.ZipArchive]::new($buffer, [IO.Compression.ZipArchiveMode]::Read, $true) }
        catch { throw "$Container has an invalid Local Standard bridge JAR" }
        try {
            if ($bridge.Entries.Count -gt 4096) { throw "$Container has too many Local Standard bridge JAR entries" }
            foreach ($name in 'LocalStandardServer', 'LocalStandardDeckBounds') {
                $member = Get-UniqueStandardMember $bridge "mtgbridge/human/$name.class" "$Container bridge JAR"
                # Match the local launcher. Inspect only class-entry metadata, never class data.
                if ($member.Length -lt 8 -or $member.Length -gt 1MB -or
                    $member.CompressedLength -le 0 -or $member.CompressedLength -gt $bytes.Length) {
                    throw "$Container bridge JAR has an invalid size for $($member.FullName)"
                }
            }
        } finally { $bridge.Dispose() }
    } finally { $buffer.Dispose() }
}

function Assert-StandardCatalog($Zip, [string]$Path, [string]$Container) {
    $entry = Get-UniqueStandardMember $Zip $Path $Container
    $bytes = Read-BoundedStandardMember $entry 16KB $Container
    # Keep this reviewed vendor/forge 24b9d966 pin and CRLF handling in sync with
    # BundledStandardCatalog.readPinned and LocalStandardChild.CheckCatalog.
    $pin = '9FEDC0D18436FB8C5AB4BBCBDC6346AC41CDE1549E7D0BC16EB358E7FB4F855F'
    $utf8 = [Text.Encoding]::UTF8
    $lf = [string][char]10
    $canonical = $utf8.GetBytes($utf8.GetString($bytes).Replace(([string][char]13 + $lf), $lf))
    $sha = [Security.Cryptography.SHA256]::Create()
    try { $digest = [BitConverter]::ToString($sha.ComputeHash($canonical)).Replace('-', '') }
    finally { $sha.Dispose() }
    if ($digest -cne $pin) { throw "$Container Standard catalog does not match the reviewed Forge pin" }
}

$v = Get-Content -LiteralPath "$Dist\MTG Fabric\version.json" -Raw | ConvertFrom-Json
if ($v.game -notmatch '^\d{4}\.\d{2}\.\d{2}\.\d{6}$' -or $v.engine -notmatch '^forge-[\w.-]+-java[\w.+-]+$') {
    throw 'Invalid package version. Rebuild before publishing.'
}
$full = @(Get-ChildItem -LiteralPath $Dist -Filter 'MTG-Fabric-20*.zip' -File)
if ($full.Count -ne 1) { throw "Expected one full archive in $Dist." }
# The full installer and game update carry the bridge and its Forge modules; the engine
# update carries only Java and Forge data. Use Maven's pin, not any stale JAR in target/lib.
[xml]$bridgePom = Get-Content -LiteralPath (Join-Path (Split-Path -Parent $PSScriptRoot) 'bridge/pom.xml') -Raw
$forgeVersion = [string]$bridgePom.project.properties.'forge.version'
if ($forgeVersion -notmatch '^[\w.-]+$') { throw 'Invalid Forge version in bridge/pom.xml.' }
$forgeLibraries = 'ai', 'core', 'game', 'gui' | ForEach-Object { "engine/bridge/target/lib/forge-$_-$forgeVersion.jar" }
$bridgePath = 'engine/bridge/target/mtg-bridge.jar'
$catalogPath = 'engine/build/forge-gui/res/formats/Sanctioned/Standard.txt'
$game = @('MTG Fabric.exe','MTG Fabric_Data/Managed/MTGFabric.Runtime.dll',$bridgePath,'engine/package.txt') + $forgeLibraries
$engine = @('engine/runtime/bin/java.exe','engine/build/forge-gui/res/cardsfolder/cardsfolder.zip')
$gameName = "MTG-Fabric-game-$($v.game).zip"
$engineName = "MTG-Fabric-engine-$($v.engine).zip"
$archives = [ordered]@{
    $full[0].Name = $game + $engine
    $gameName = $game
    $engineName = $engine
}
$receipt = "$Dist\verified.json"
$hashes = [ordered]@{}
foreach ($name in $archives.Keys) {
    $path = Join-Path $Dist $name
    $zip = [IO.Compression.ZipFile]::OpenRead($path)
    try {
        foreach ($file in $archives[$name]) {
            $entry = $zip.GetEntry("MTG Fabric/$file")
            if (!$entry) { throw "$name missing $file" }
            if ($entry.Length -le 0) { throw "$name has empty $file" }
        }
        if ($name -like 'MTG-Fabric-game-*' -and $zip.GetEntry('MTG Fabric/engine/runtime/bin/java.exe')) {
            throw 'Game download unexpectedly contains the Java runtime.'
        }
        $reader = [IO.StreamReader]::new($zip.GetEntry('MTG Fabric/version.json').Open())
        try { $inside = $reader.ReadToEnd() | ConvertFrom-Json } finally { $reader.Dispose() }
        if ($inside.game -ne $v.game -or $inside.engine -ne $v.engine) { throw "$name version mismatch" }
        if ($RequireLocalStandard) {
            # Each update ZIP carries only its half; the full installer carries both.
            if ($name -ne $engineName) { Assert-StandardBridge $zip "MTG Fabric/$bridgePath" $name }
            if ($name -ne $gameName) { Assert-StandardCatalog $zip "MTG Fabric/$catalogPath" $name }
        }
    } finally { $zip.Dispose() }
    $hashes[$name] = (Get-FileHash -Algorithm SHA256 -LiteralPath $path).Hash
}
if ($Prepare) {
    $hashes | ConvertTo-Json | Set-Content -LiteralPath $receipt -Encoding UTF8 -ErrorAction Stop
} else {
    $saved = Get-Content -LiteralPath $receipt -Raw | ConvertFrom-Json
    foreach ($name in $archives.Keys) {
        if ($saved.$name -ne $hashes[$name]) { throw "$name changed since packaging. Rebuild before publishing." }
    }
}
if ($RequireLocalStandard) { Write-Host 'Checked the bundled Local Standard bridge classes and pinned Forge catalog.' }
Write-Host "Checked game $($v.game), engine $($v.engine) and full installer."
