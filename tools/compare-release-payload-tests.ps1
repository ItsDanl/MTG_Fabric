# Offline fixtures only. No game build, external package, network, or publication.
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.IO.Compression
Add-Type -AssemblyName System.IO.Compression.FileSystem

$root = Join-Path ([IO.Path]::GetTempPath()) ("mtgfabric-release-comparison-" + [Guid]::NewGuid().ToString('N'))
[void][IO.Directory]::CreateDirectory($root)
$helper = Join-Path $PSScriptRoot 'compare-release-payload.ps1'
$utf8 = [Text.UTF8Encoding]::new($false)
$tag = 'MTG Fabric/'
$lib = $tag + 'engine/bridge/target/lib/'
$bridge = $tag + 'engine/bridge/target/mtg-bridge.jar'
$cards = $tag + 'engine/build/forge-gui/res/cardsfolder/cardsfolder.zip'
$java = $tag + 'engine/runtime/bin/java.exe'
$notice = $tag + 'LICENSES/Notice.md'
$source = $tag + 'source/bridge/source.txt'
$ver = $tag + 'version.json'
$count = 0

function Bytes-Hash([string]$text) {
    $memory = [IO.MemoryStream]::new($utf8.GetBytes($text))
    try { (Get-FileHash -Algorithm SHA256 -InputStream $memory).Hash } finally { $memory.Dispose() }
}
function Item($name,$value,[int]$attributes=0) { @{ Name = $name; Text = $value; Attributes = $attributes } }
function Write-Zip($path, $members, [switch]$Repacked) {
    $archive = [IO.Compression.ZipFile]::Open($path,[IO.Compression.ZipArchiveMode]::Create)
    try {
        $level = if ($Repacked) { [IO.Compression.CompressionLevel]::NoCompression } else { [IO.Compression.CompressionLevel]::Optimal }
        foreach ($member in $members) {
            $entry = $archive.CreateEntry($member.Name,$level)
            $entry.LastWriteTime = if ($Repacked) { [DateTimeOffset]::Parse('2021-01-01T12:00:00Z') } else { [DateTimeOffset]::Parse('2026-01-01T12:00:00Z') }
            $entry.ExternalAttributes = $member.Attributes
            if ($member.Name.EndsWith('/')) { continue }
            $stream = $entry.Open()
            try {
                $bytes = $utf8.GetBytes($member.Text)
                $stream.Write($bytes,0,$bytes.Length)
            } finally { $stream.Dispose() }
        }
    } finally { $archive.Dispose() }
}

function Compare-Fixture($case, $expected, $replaceIn, $replaceName, $replaceItem, [switch]$WrongPin, [switch]$WrongReceipt, [string]$ReceiptShape) {
    $folder = Join-Path $root $case
    [void][IO.Directory]::CreateDirectory($folder)
    $names = @{ full = Join-Path $folder 'full.zip'; game = Join-Path $folder 'game.zip'; engine = Join-Path $folder 'engine.zip' }
    $contents = @{ full = @($gameMembers) + @($engineMembers | Where-Object Name -CNE $ver); game = $gameMembers; engine = $engineMembers }
    if ($replaceIn) {
        $contents[$replaceIn] = @($contents[$replaceIn] | Where-Object Name -CNE $replaceName)
        if ($replaceItem) { $contents[$replaceIn] += $replaceItem }
    }
    Write-Zip $names.full $contents.full
    Write-Zip $names.game @(@(Item 'MTG Fabric/' '') + @($contents.game | Sort-Object Name -Descending)) -Repacked
    Write-Zip $names.engine @(@(Item 'MTG Fabric/engine/runtime/' '') + @($contents.engine | Sort-Object Name -Descending)) -Repacked

    $lines = if ($ReceiptShape -eq 'duplicate') { @($pinLines[0..72]) + $pinLines[0].ToUpperInvariant().Replace('.JAR','.jar') }
        elseif ($ReceiptShape -eq 'short') { @($pinLines[0..72]) } else { $pinLines }
    $receipt = Join-Path $folder 'dependency-input.sha256'
    $receiptText = ($lines -join "`n") + "`n"
    [IO.File]::WriteAllText($receipt,$receiptText,$utf8)
    $pinHash = if ($WrongReceipt) { 'F' * 64 } else { Bytes-Hash $receiptText }
    $bridgeHash = if ($WrongPin) { 'F' * 64 } else { Bytes-Hash 'bridge exact' }

    $proof = $null
    $problem = $null
    try {
        $proof = & $helper -FullZip $names.full -GameZip $names.game -EngineZip $names.engine `
            -BridgeSha256 $bridgeHash -DependencyReceipt $receipt -DependencyReceiptSha256 $pinHash
    } catch { $problem = $_.Exception.Message }
    if ($case -eq 'aliased-lib-directory') {
        if ($proof -or ($problem -notlike '*Noncanonical release subtree*' -and $problem -notlike '*Aliased Windows parent*')) { throw "Expected subtree or Windows alias rejection, got '$problem'." }
    } elseif ($expected) {
        if (!$problem -or $problem -notlike $expected -or $proof) {
            throw "$case expected '$expected' but got '$problem'."
        }
    } else {
        if ($problem -or !$proof -or $proof.LibraryCount -ne 74 -or
            $proof.FullFileCount -ne ($proof.GameFileCount + $proof.EngineFileCount - 1) -or
            $proof.BridgeSha256 -cne $bridgeHash -or $proof.DependencyReceiptSha256 -cne $pinHash) {
            throw "$case lacked complete comparison evidence: $problem."
        }
        foreach ($part in 'full','game','engine') {
            if ($proof."$($part)ZipSha256" -cne (Get-FileHash -Algorithm SHA256 -LiteralPath $names[$part]).Hash) {
                throw "$case evidence did not bind the $part ZIP bytes."
            }
        }
    }
    $script:count++
}

try {
    $gameMembers = @( (Item $bridge 'bridge exact'), (Item $notice 'notice'), (Item $source 'source'),
        (Item $ver '{"game":"2026.12.16.235959","engine":"forge-fixture-java25"}') )
    $engineMembers = @( (Item $java 'java payload'), (Item $cards 'card payload'),
        (Item ($tag + 'engine/runtime/legal/java.base/LICENSE') 'java legal'), $gameMembers[-1] )
    $pinLines = @(1..74 | ForEach-Object {
        $name = 'fixture-{0:d2}.jar' -f $_
        $text = "library payload $name"
        $gameMembers += Item ($lib+$name) $text
        "$((Bytes-Hash $text))  $name"
    })
    $first = $lib + 'fixture-01.jar'
    Compare-Fixture 'repacked-identical'
    Compare-Fixture 'canonical-opposite-directory-placeholder' -replaceIn game -replaceName 'unused' -replaceItem (Item ($tag+'engine/runtime/') '')
    Compare-Fixture 'game-dir-shadows-engine-file' '*File/directory collision across game/engine*' game 'unused' (Item ($java+'/') '')
    Compare-Fixture 'engine-dir-shadows-game-file' '*File/directory collision across game/engine*' engine 'unused' (Item ($bridge+'/') '')
    Compare-Fixture 'game-parent-shadows-engine-file' '*File/directory collision across game/engine*' game 'unused' (Item ($java+'/empty/') '')
    Compare-Fixture 'engine-dir-aliases-game-file' '*Aliased Windows member or parent across game/engine*' engine 'unused' (Item ($bridge.Replace('mtg-bridge.jar','MTG-Bridge.jar')+'/') '')
    Compare-Fixture 'game-dir-aliases-engine-parent' '*Aliased Windows member or parent across game/engine*' game 'unused' (Item ($tag+'engine/runtime/Bin/') '')
    Compare-Fixture 'wrong-bridge-pin' '*bridge SHA-256 differs*' -WrongPin
    Compare-Fixture 'wrong-receipt-pin' '*receipt SHA-256 differs*' -WrongReceipt
    Compare-Fixture 'duplicate-pins' '*Duplicate Windows dependency*' -ReceiptShape duplicate
    Compare-Fixture 'missing-pin' '*exactly 74*' -ReceiptShape short
    Compare-Fixture 'missing-lib' '*libraries are missing*' game $first
    Compare-Fixture 'wrong-same-size-lib' '*unpinned or changed*' full $first (Item $first 'library payload fixture-71.jar')
    Compare-Fixture 'extra-lib' '*unpinned or changed*' game 'unused' (Item ($lib+'extra.jar') 'extra')
    Compare-Fixture 'aliased-lib-directory' '*' game 'unused' (Item ($lib.Replace('/lib/','/LIB/')+'other.jar') 'alias')
    Compare-Fixture 'aliased-relative-parent' '*Aliased Windows parent*' full 'unused' (Item ($tag+'licenses/Contents.txt') 'canonical notice')

    Compare-Fixture 'duplicate-lib' '*Duplicate Windows member*' full 'unused' (Item $first 'duplicate')
    Compare-Fixture 'wrong-case-lib' '*Aliased Windows member or parent across full/game*' game $first (Item ($lib+'Fixture-01.jar') 'library payload fixture-01.jar')
    Compare-Fixture 'changed-java-same-length' '*Full and split ZIP payloads differ*' engine $java (Item $java 'java payloae')
    Compare-Fixture 'changed-cards-same-length' '*Full and split ZIP payloads differ*' engine $cards (Item $cards 'card payloae')
    Compare-Fixture 'missing-legal' '*Missing required nonempty*' engine ($tag+'engine/runtime/legal/java.base/LICENSE')
    Compare-Fixture 'changed-notice' '*Full and split ZIP payloads differ*' game $notice (Item $notice 'noticy')
    Compare-Fixture 'missing-source-from-split' '*a full ZIP member is absent*' game $source
    Compare-Fixture 'changed-split-version' '*Full and split ZIP payloads differ*' engine $ver (Item $ver '{}')
    Compare-Fixture 'engine-in-game' '*outside its expected split*' game 'unused' (Item $java 'java payload')
    Compare-Fixture 'escaping-path' '*Unsafe Windows member path*' engine 'unused' (Item ($tag+'engine/runtime/../escape') 'data')
    Compare-Fixture 'symbolic-link' '*Unsafe engine ZIP member type*' engine 'unused' (Item ($tag+'engine/runtime/link') 'target' (0xA000 -shl 16))
    Write-Host "Release payload comparison: $count checks passed (synthetic ZIPs only)."
} finally {
    $item = Get-Item -LiteralPath $root
    if ($item.Parent.FullName -eq [IO.Path]::GetTempPath().TrimEnd([char]92,[char]47) -and
        $item.Name.StartsWith('mtgfabric-release-comparison-', [StringComparison]::Ordinal) -and
        !($item.Attributes -band [IO.FileAttributes]::ReparsePoint)) { Remove-Item -LiteralPath $item.FullName -Recurse -Force }
}
