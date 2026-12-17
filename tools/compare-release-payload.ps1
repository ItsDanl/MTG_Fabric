# Optional evidence for one newly packaged release; does not publish or alter files.
# Use after check-package.ps1. Supply the independently approved bridge SHA-256
# and dependency receipt SHA-256, not measurements sourced from the candidate ZIPs.
# Dependency receipt format: 74 UTF-8/ASCII lines of "64 hex digits  bare-name.jar".
# Included source/notices and Java legal files are compared as bytes, not certified.
# Match the three emitted ZIP digests to the approved check-package receipt and
# recheck those exact archives immediately before upload. This read-only proof
# does not lock files after returning or make publishing atomic.
param(
    [Parameter(Mandatory)][string]$FullZip,
    [Parameter(Mandatory)][string]$GameZip,
    [Parameter(Mandatory)][string]$EngineZip,
    [Parameter(Mandatory)][ValidatePattern('\A[0-9A-Fa-f]{64}\z')][string]$BridgeSha256,
    [Parameter(Mandatory)][string]$DependencyReceipt,
    [Parameter(Mandatory)][ValidatePattern('\A[0-9A-Fa-f]{64}\z')][string]$DependencyReceiptSha256
)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.IO.Compression
Add-Type -AssemblyName System.IO.Compression.FileSystem

$prefix = 'MTG Fabric/'
$bridge = $prefix + 'engine/bridge/target/mtg-bridge.jar'
$libPrefix = $prefix + 'engine/bridge/target/lib/'
$runtime = $prefix + 'engine/runtime/'
$build = $prefix + 'engine/build/'
$version = $prefix + 'version.json'
$requiredEngine = @(($runtime + 'bin/java.exe'), ($runtime + 'legal/java.base/LICENSE'),
    ($build + 'forge-gui/res/cardsfolder/cardsfolder.zip'))

function Same-Digest($left, $right) { [string]::Equals($left, $right, [StringComparison]::OrdinalIgnoreCase) }

function Read-Pins([string]$path) {
    $item = Get-Item -LiteralPath $path
    if ($item -isnot [IO.FileInfo] -or $item.Length -gt 32768) { throw 'Invalid dependency receipt file.' }
    $handle = [IO.File]::Open($item.FullName, 'Open', 'Read', 'Read')
    try {
        $digest = (Get-FileHash -Algorithm SHA256 -InputStream $handle).Hash
        if (!(Same-Digest $digest $DependencyReceiptSha256)) { throw 'Dependency receipt SHA-256 differs from the independent pin.' }
        $handle.Position = 0
        $utf8 = [Text.UTF8Encoding]::new($false, $true)
        $reader = [IO.StreamReader]::new($handle, $utf8, $true, 1024, $true)
        $pins = [Collections.Generic.Dictionary[string,string]]::new([StringComparer]::Ordinal)
        $windows = [Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
        try {
            while (!$reader.EndOfStream) {
                $line = $reader.ReadLine()
                if ($line -cnotmatch '\A([0-9A-Fa-f]{64})  ([A-Za-z0-9][A-Za-z0-9._+-]*[.]jar)\z') {
                    throw 'Invalid dependency receipt record; expected SHA-256 and a bare JAR filename.'
                }
                $name = $Matches[2]
                if (!$windows.Add($name)) { throw 'Duplicate Windows dependency filename in receipt.' }
                $pins.Add($libPrefix + $name, $Matches[1])
            }
        } finally { $reader.Dispose() }
        if ($pins.Count -ne 74) { throw 'Expected exactly 74 independently pinned bridge dependencies.' }
        return @{ Digest = $digest; Entries = $pins }
    } finally { $handle.Dispose() }
}

function Scope-Of([string]$member) {
    foreach ($folder in $runtime,$build,$libPrefix) {
        if ($member.StartsWith($folder, [StringComparison]::OrdinalIgnoreCase) -and
            !$member.StartsWith($folder, [StringComparison]::Ordinal)) { throw 'Noncanonical release subtree spelling.' }
    }
    if ($member.StartsWith($runtime, [StringComparison]::Ordinal) -or
        $member.StartsWith($build, [StringComparison]::Ordinal)) { return 'engine' }
    return 'game'
}

function Read-Zip([string]$path, [string]$part) {
    $item = Get-Item -LiteralPath $path
    if ($item -isnot [IO.FileInfo] -or $item.Extension -ine '.zip') { throw "Invalid $part ZIP path." }
    $handle = [IO.File]::Open($item.FullName, 'Open', 'Read', 'Read')
    try {
        $digest = (Get-FileHash -Algorithm SHA256 -InputStream $handle).Hash
        $handle.Position = 0
        $zip = [IO.Compression.ZipArchive]::new($handle, [IO.Compression.ZipArchiveMode]::Read, $true)
        try {
            $paths = [Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
            $spelling = [Collections.Generic.Dictionary[string,string]]::new([StringComparer]::OrdinalIgnoreCase)
            $parents = [Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
            $files = [Collections.Generic.Dictionary[string,string]]::new([StringComparer]::Ordinal)
            foreach ($entry in $zip.Entries) {
                $raw = $entry.FullName
                $directory = $raw.EndsWith('/', [StringComparison]::Ordinal)
                $member = if ($directory) { $raw.Substring(0,$raw.Length - 1) } else { $raw }
                $unixType = ($entry.ExternalAttributes -shr 16) -band 0xF000
                $windowsType = $entry.ExternalAttributes -band 0xFFFF
                $regularType = if ($directory) { 0x4000 } else { 0x8000 }
                if ($member -match '[\\:\x00-\x1F*?"<>|]' -or ($windowsType -band 0x400) -or
                    (($windowsType -band 0x10) -and !$directory) -or ($unixType -and $unixType -ne $regularType)) {
                    throw "Unsafe $part ZIP member type or spelling."
                }
                if (!$member.StartsWith($prefix, [StringComparison]::Ordinal) -and
                    (!$directory -or $member -cne 'MTG Fabric')) { throw "Member outside canonical $part ZIP root." }
                $parent = ''
                foreach ($segment in $member.Split('/')) {
                    if (!$segment -or $segment -match '[. ]$' -or
                        $segment -match '\A(?:CON|PRN|AUX|NUL|CONIN\$|CONOUT\$|COM[1-9\u00B9\u00B2\u00B3]|LPT[1-9\u00B9\u00B2\u00B3]) *(?:\.|\z)') {
                        throw "Unsafe Windows member path in $part ZIP."
                    }
                    if ($parent) { $null = $parents.Add($parent) }
                    $parent = if ($parent) { "$parent/$segment" } else { $segment }
                    if ($spelling.ContainsKey($parent)) {
                        if ($spelling[$parent] -cne $parent) { throw "Aliased Windows parent or member in $part ZIP." }
                    } else { $spelling.Add($parent, $parent) }
                }
                if (!$paths.Add($member)) { throw "Duplicate Windows member in $part ZIP." }
                $scope = Scope-Of $member
                if ($directory) {
                    $null = $parents.Add($member)
                    if ($entry.Length -ne 0) { throw "Directory record unexpectedly contains data in $part ZIP." }
                    continue
                }
                if ($part -ne 'full' -and $member -cne $version -and $scope -ne $part) {
                    throw "Member is outside its expected split in $part ZIP."
                }
                # Stream bytes; never extract or buffer an entire executable/card archive.
                $stream = $entry.Open()
                try { $hash = (Get-FileHash -Algorithm SHA256 -InputStream $stream).Hash }
                finally { $stream.Dispose() }
                $files.Add($member, $hash)
            }
            if ($parents.Overlaps($files.Keys)) { throw "File/directory collision in $part ZIP." }
            if (!$files.ContainsKey($version)) { throw "Missing canonical version.json in $part ZIP." }
            foreach ($name in $requiredEngine) {
                if ($part -ne 'game' -and (!$files.ContainsKey($name) -or $zip.GetEntry($name).Length -le 0)) {
                    throw "Missing required nonempty $part engine member: $name."
                }
            }
            if ($part -ne 'engine' -and (!$files.ContainsKey($bridge) -or $zip.GetEntry($bridge).Length -le 0)) {
                throw "Missing required nonempty $part bridge."
            }
            return @{ Digest = $digest; Entries = $files; Spelling = $spelling; Directories = $parents }
        } finally { $zip.Dispose() }
    } finally { $handle.Dispose() }
}

function Confirm-ComparablePaths($left, $right, [string]$roles) {
    # The updater expands the splits separately, then copies into one Windows
    # tree. A zero-byte directory record is not harmless if it shadows a file
    # written by the other split (or a canonical file in the full installer).
    foreach ($path in $left.Spelling.Keys) {
        if (!$right.Spelling.ContainsKey($path)) { continue }
        if ($left.Spelling[$path] -cne $right.Spelling[$path]) {
            throw "Aliased Windows member or parent across $roles ZIPs: $path."
        }
        if ($left.Directories.Contains($path) -ne $right.Directories.Contains($path)) {
            throw "File/directory collision across $roles ZIPs: $path."
        }
    }
}
$pins = Read-Pins $DependencyReceipt
$full = Read-Zip $FullZip 'full'
$game = Read-Zip $GameZip 'game'
$engine = Read-Zip $EngineZip 'engine'
Confirm-ComparablePaths $game $engine 'game/engine'
Confirm-ComparablePaths $full $game 'full/game'
Confirm-ComparablePaths $full $engine 'full/engine'

foreach ($package in @($full,$game)) {
    if (!(Same-Digest $package.Entries[$bridge] $BridgeSha256)) {
        throw 'Packaged bridge SHA-256 differs from the independent pin.'
    }
    $count = 0
    foreach ($entry in $package.Entries.GetEnumerator()) {
        if (!$entry.Key.StartsWith($libPrefix, [StringComparison]::Ordinal)) { continue }
        if (!$pins.Entries.ContainsKey($entry.Key) -or !(Same-Digest $entry.Value $pins.Entries[$entry.Key])) {
            throw "Noncanonical, unpinned or changed bridge library: $($entry.Key)."
        }
        $count++
    }
    if ($count -ne $pins.Entries.Count) { throw 'Packaged bridge libraries are missing from full or game ZIP.' }
}
foreach ($part in @($game,$engine)) {
    foreach ($entry in $part.Entries.GetEnumerator()) {
        if (!$full.Entries.ContainsKey($entry.Key) -or !(Same-Digest $entry.Value $full.Entries[$entry.Key])) {
            throw "Full and split ZIP payloads differ: $($entry.Key)."
        }
    }
}
# version.json intentionally appears in both split archives. Split scopes are
# disjoint for all other files, established before comparing with the full ZIP.
if ($full.Entries.Count -ne ($game.Entries.Count + $engine.Entries.Count - 1)) {
    throw 'Full and split ZIP payloads differ: a full ZIP member is absent from the splits.'
}

[pscustomobject][ordered]@{
    FullZipSha256 = $full.Digest
    GameZipSha256 = $game.Digest
    EngineZipSha256 = $engine.Digest
    BridgeSha256 = $BridgeSha256.ToUpperInvariant()
    DependencyReceiptSha256 = $pins.Digest
    LibraryCount = $pins.Entries.Count
    FullFileCount = $full.Entries.Count
    GameFileCount = $game.Entries.Count
    EngineFileCount = $engine.Entries.Count
}
