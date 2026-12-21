# Verify only the explicitly retained engine archive. Its old game/full archives are
# not being distributed by this update and need not meet today's content checklist.
param(
    [Parameter(Mandatory)][string]$Receipt,
    [Parameter(Mandatory)][ValidatePattern('\Aforge-[\w.-]+-java[\w.+-]+\z')][string]$EngineVersion,
    [string]$CurrentArchive,
    [string]$CurrentHash
)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.IO.Compression.FileSystem
$record = Get-Item -LiteralPath $Receipt
if ($record -isnot [IO.FileInfo] -or $record.Name -cne 'verified.json') { throw 'Expected a retained verified.json.' }

$name = "MTG-Fabric-engine-$EngineVersion.zip"
$saved = Get-Content -LiteralPath $record.FullName -Raw | ConvertFrom-Json
$property = @($saved.PSObject.Properties | Where-Object { $_.Name -ceq $name })
if ($property.Count -ne 1) { throw 'Retained receipt is for a different engine.' }
$expected = $property[0].Value
if ($expected -isnot [string] -or $expected -cnotmatch '\A[0-9A-Fa-f]{64}\z') {
    throw 'Retained engine receipt needs one valid SHA-256.'
}
$archive = Get-Item -LiteralPath (Join-Path $record.DirectoryName $name)
if ($archive -isnot [IO.FileInfo] -or $archive.Name -cne $name) { throw 'Expected the original retained engine ZIP.' }
function Read-VerifiedEngine([IO.FileInfo]$item, [string]$expectedHash, [string]$mismatchMessage, [bool]$comparePayload) {
    # Hash and parse the same open bytes; a stale hash from a closed handle never
    # authorizes a different file.
    $handle = [IO.File]::Open($item.FullName, [IO.FileMode]::Open, [IO.FileAccess]::Read, [IO.FileShare]::Read)
    try {
        $hash = (Get-FileHash -Algorithm SHA256 -InputStream $handle).Hash
        if (![string]::Equals($expectedHash, $hash, [StringComparison]::OrdinalIgnoreCase)) { throw $mismatchMessage }
        $handle.Position = 0
        $zip = [IO.Compression.ZipArchive]::new($handle, [IO.Compression.ZipArchiveMode]::Read, $true)
        try {
            $paths = [Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
            $files = [Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
            $parents = [Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
            $payload = [Collections.Generic.Dictionary[string,string]]::new([StringComparer]::Ordinal)
            foreach ($entry in $zip.Entries) {
                # Define one Windows-safe path per entry; do not normalize ambiguous archive names.
                $raw = $entry.FullName
                $directory = $raw.EndsWith('/', [StringComparison]::Ordinal)
                $member = if ($directory) { $raw.Substring(0, $raw.Length - 1) } else { $raw }
                $unixType = ($entry.ExternalAttributes -shr 16) -band 0xF000
                $windows = $entry.ExternalAttributes -band 0xFFFF
                if ($member -match '[\\:\x00-\x1F*?"<>|]' -or ($windows -band 0x400) -or
                    (($windows -band 0x10) -and !$directory) -or
                    ($unixType -ne 0 -and ($unixType -ne $(if ($directory) { 0x4000 } else { 0x8000 })))) {
                    throw 'Unsafe path or entry type in the retained engine ZIP.'
                }

                $segments = $member.Split('/')
                $parent = ''
                foreach ($segment in $segments) {
                    if (!$segment -or $segment -match '[. ]$' -or
                        $segment -match '\A(?:CON|PRN|AUX|NUL|COM[1-9\u00B9\u00B2\u00B3]|LPT[1-9\u00B9\u00B2\u00B3]) *(?:\.|\z)') {
                        throw 'Unsafe Windows path in the retained engine ZIP.'
                    }
                    if ($parent) { $null = $parents.Add($parent) }
                    $parent = if ($parent) { "$parent/$segment" } else { $segment }
                }
                $inEngine = $member.StartsWith('MTG Fabric/engine/runtime/', [StringComparison]::Ordinal) -or
                    $member.StartsWith('MTG Fabric/engine/build/', [StringComparison]::Ordinal)
                $ancestor = $directory -and $member -cin 'MTG Fabric','MTG Fabric/engine','MTG Fabric/engine/runtime','MTG Fabric/engine/build'
                if (!$inEngine -and !$ancestor -and ($directory -or $member -cne 'MTG Fabric/version.json')) {
                    throw 'Unexpected content outside the retained engine ZIP scope.'
                }
                if (!$paths.Add($member)) { throw 'Duplicate Windows path in the retained engine ZIP.' }
                if (!$directory) {
                    $null = $files.Add($member)
                    if ($comparePayload -and $member -cne 'MTG Fabric/version.json') {
                        $stream = $entry.Open()
                        try { $digest = (Get-FileHash -Algorithm SHA256 -InputStream $stream).Hash }
                        finally { $stream.Dispose() }
                        $payload.Add($member, $digest)
                    }
                }
            }
            if ($files.Overlaps($parents)) { throw 'File/directory collision in the retained engine ZIP.' }
            foreach ($member in 'engine/runtime/bin/java.exe','engine/runtime/legal/java.base/LICENSE',
                                'engine/build/forge-gui/res/cardsfolder/cardsfolder.zip','version.json') {
                $entry = $zip.GetEntry("MTG Fabric/$member")
                if (!$entry -or $entry.Length -le 0) { throw "Retained engine ZIP missing or empty: $member." }
            }
            $versionEntry = $zip.GetEntry('MTG Fabric/version.json')
            if ($versionEntry.Length -gt 65536) { throw 'Engine ZIP version metadata is too large.' }
            $reader = [IO.StreamReader]::new($versionEntry.Open())
            try { $inside = $reader.ReadToEnd() | ConvertFrom-Json } finally { $reader.Dispose() }
            # The package contract has exactly these two strings. Ignore only the game
            # version value, not unrecognized metadata or a different engine identifier.
            $fields = @($inside.PSObject.Properties | ForEach-Object { $_.Name })
            # Early published engines used minute precision. New packages still require seconds.
            $formats = [string[]]@('yyyy.MM.dd.HHmmss')
            if ($item.FullName -ceq $archive.FullName) { $formats += 'yyyy.MM.dd.HHmm' }
            $timestamp = [datetime]::MinValue
            if ($fields.Count -ne 2 -or $fields -cnotcontains 'game' -or $fields -cnotcontains 'engine' -or
                $inside.game -isnot [string] -or ![datetime]::TryParseExact($inside.game, [string[]]$formats,
                    [Globalization.CultureInfo]::InvariantCulture, [Globalization.DateTimeStyles]::None, [ref]$timestamp) -or
                $inside.engine -isnot [string] -or $inside.engine -cne $EngineVersion) {
                throw 'Retained engine ZIP version mismatch.'
            }
            return @{ Hash = $hash; Payload = $payload }
        } finally { $zip.Dispose() }
    } finally { $handle.Dispose() }
}

$old = Read-VerifiedEngine $archive $expected "$name changed since packaging. Use the original retained engine ZIP." ([bool]$CurrentArchive)
if ($CurrentArchive) {
    # The full current package was already checked. Tie this read to its measured ZIP.
    $current = Get-Item -LiteralPath $CurrentArchive
    if ($current -isnot [IO.FileInfo] -or $current.Name -cne $name -or $CurrentHash -cnotmatch '\A[0-9A-Fa-f]{64}\z') {
        throw 'Current engine ZIP changed after package verification.'
    }
    $new = Read-VerifiedEngine $current $CurrentHash 'Current engine ZIP changed after package verification.' $true
    $different = $old.Payload.Count -ne $new.Payload.Count
    foreach ($entry in $old.Payload.GetEnumerator()) {
        if ($different -or !$new.Payload.ContainsKey($entry.Key) -or $new.Payload[$entry.Key] -cne $entry.Value) {
            $different = $true
            break
        }
    }
    if ($different) { throw 'Retained engine payload differs from the current package. Use a distinct engine version.' }
}
return @{ Archive = $archive; Hashes = @{ $name = $old.Hash } }
