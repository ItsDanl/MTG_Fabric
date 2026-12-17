# Verify only the explicitly retained engine archive. Its old game/full archives are
# not being distributed by this update and need not meet today's content checklist.
param(
    [Parameter(Mandatory)][string]$Receipt,
    [Parameter(Mandatory)][ValidatePattern('\Aforge-[\w.-]+-java[\w.+-]+\z')][string]$EngineVersion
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
$hash = (Get-FileHash -Algorithm SHA256 -LiteralPath $archive.FullName).Hash
if (![string]::Equals($expected, $hash, [StringComparison]::OrdinalIgnoreCase)) {
    throw "$name changed since packaging. Use the original retained engine ZIP."
}

$zip = [IO.Compression.ZipFile]::OpenRead($archive.FullName)
try {
    $paths = [Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
    $files = [Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
    $parents = [Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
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
        if (!$directory) { $null = $files.Add($member) }
    }
    if ($files.Overlaps($parents)) { throw 'File/directory collision in the retained engine ZIP.' }
    foreach ($member in 'engine/runtime/bin/java.exe','engine/runtime/legal/java.base/LICENSE',
                        'engine/build/forge-gui/res/cardsfolder/cardsfolder.zip','version.json') {
        $entry = $zip.GetEntry("MTG Fabric/$member")
        if (!$entry -or $entry.Length -le 0) { throw "Retained engine ZIP missing or empty: $member." }
    }
    $reader = [IO.StreamReader]::new($zip.GetEntry('MTG Fabric/version.json').Open())
    try { $inside = $reader.ReadToEnd() | ConvertFrom-Json } finally { $reader.Dispose() }
    if ($inside.game -isnot [string] -or $inside.game -cnotmatch '\A[0-9]{4}\.[0-9]{2}\.[0-9]{2}\.[0-9]{6}\z' -or
        $inside.engine -isnot [string] -or $inside.engine -cne $EngineVersion) {
        throw 'Retained engine ZIP version mismatch.'
    }
} finally { $zip.Dispose() }
return @{ Archive = $archive; Hashes = @{ $name = $hash } }
