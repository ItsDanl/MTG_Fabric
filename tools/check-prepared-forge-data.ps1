# Standalone point-in-time check: after Unity, before packaging. Not a release runner.
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$CheckoutRoot,
    [Parameter(Mandatory)][string]$Manifest,
    [Parameter(Mandatory)][ValidatePattern('^[a-fA-F0-9]{64}$')][string]$ManifestSha256,
    [Parameter(Mandatory)][ValidatePattern('^[a-f0-9]{40}$')][string]$ForgeCommit,
    [Parameter(Mandatory)][ValidateRange(2,1000000)][int]$FileCount,
    [Parameter(Mandatory)][ValidateRange(1,[long]::MaxValue)][long]$LogicalBytes
)
$ErrorActionPreference = 'Stop'
function SafePath([string]$Path, [bool]$Directory) {
    if ($Path -notmatch '^[A-Za-z]:[\\/]') { throw 'Expected an absolute fixed-drive path.' }
    $full = [IO.Path]::GetFullPath($Path)
    if ($full.Substring(2).Contains(':') -or
        [IO.DriveInfo]::new([IO.Path]::GetPathRoot($full)).DriveType -ne [IO.DriveType]::Fixed) {
        throw 'Expected a regular local path, not a stream or network location.'
    }
    $entry = Get-Item -LiteralPath $full -Force
    if ($entry.PSIsContainer -ne $Directory) { throw 'Unexpected Forge path type.' }
    for ($p = $full; $p; $p = [IO.Path]::GetDirectoryName($p)) {
        if ((Get-Item -LiteralPath $p -Force).Attributes -band
            ([IO.FileAttributes]::ReparsePoint -bor [IO.FileAttributes]::Device -bor [IO.FileAttributes]::Offline)) {
            throw 'Forge inventory does not accept reparse, device or offline paths.'
        }
    }
    $full
}

$root = (SafePath $CheckoutRoot $true).TrimEnd('\','/')
$cache = SafePath (Join-Path $root 'build\forge-gui') $true
$pins = SafePath $Manifest $false
if ($pins.StartsWith($root + '\', [StringComparison]::OrdinalIgnoreCase)) {
    throw 'Supply independently pinned Forge metadata outside the checkout.'
}
if ((Get-Item -LiteralPath $pins).Length -gt 134217728) { throw 'Forge manifest is too large.' }
$sha = [Security.Cryptography.SHA256]::Create()
try {
    $raw = [IO.File]::ReadAllBytes($pins)
    $digest = [BitConverter]::ToString($sha.ComputeHash($raw)).Replace('-','')
    if ($digest -ne $ManifestSha256) { throw 'Forge manifest SHA256 mismatch.' }
    $text = [Text.UTF8Encoding]::new($false,$true).GetString($raw)
    if (!$text.EndsWith([string][char]10) -or $text.Contains([string][char]13)) { throw 'Expected canonical LF manifest.' }
    $records = $text.Substring(0,$text.Length-1).Split([char]10)
    if ($records.Count -ne $FileCount) { throw 'Forge manifest file count mismatch.' }
    $files = [Collections.Generic.Dictionary[string,object]]::new([StringComparer]::Ordinal)
    $dirs = [Collections.Generic.Dictionary[string,string]]::new([StringComparer]::OrdinalIgnoreCase)
    $seen = [Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
    $previous = ''
    $total = [long]0
    foreach ($record in $records) {
        if ($record -cnotmatch '^([^\t]+)\t([0-9A-F]{64})\t(0|[1-9][0-9]*)$') { throw 'Malformed Forge manifest record.' }
        $path = $Matches[1]
        $hash = $Matches[2]
        $length = [long]::Parse($Matches[3], [Globalization.CultureInfo]::InvariantCulture)
        if ([StringComparer]::Ordinal.Compare($previous,$path) -ge 0 -or !$seen.Add($path)) {
            throw 'Unsorted, duplicate or case-aliased Forge manifest path.'
        }
        $previous = $path
        $pieces = $path.Split('/')
        $dir = ''
        for ($i=0; $i -lt $pieces.Count; $i++) {
            $piece = $pieces[$i]
            if (!$piece -or $piece -match '[\x00-\x1f\x7f<>:"\\|?*]|[. ]$|~[0-9]+(?:\.|$)' -or
                $piece -match '^(CON|PRN|AUX|NUL|CONIN\$|CONOUT\$|COM[0-9\u00b9\u00b2\u00b3]|LPT[0-9\u00b9\u00b2\u00b3])(?:\.|$)') {
                throw 'Unsafe Windows member name in Forge manifest.'
            }
            $dir = if ($dir) { "$dir/$piece" } else { $piece }
            if ($i -lt $pieces.Count - 1) {
                if ($dirs.ContainsKey($dir) -and $dirs[$dir] -cne $dir) { throw 'Case-aliased Forge directory.' }
                $dirs[$dir] = $dir
            }
        }
        $files.Add($path, [pscustomobject]@{ Hash=$hash; Length=$length })
        $total += $length
    }
    if ($total -ne $LogicalBytes) { throw 'Forge manifest byte total mismatch.' }
    foreach ($dir in $dirs.Keys) {
        if ($seen.Contains($dir)) { throw 'Forge file/directory path collision.' }
    }
    $markerPath = 'forge-commit.txt'
    $cardsPath = 'res/cardsfolder/cardsfolder.zip'
    if (!$files.ContainsKey($markerPath) -or !$files.ContainsKey($cardsPath) -or $files[$cardsPath].Length -le 0) {
        throw 'Manifest must include the Forge pin marker and nonempty packed cards.'
    }
    if ($files[$markerPath].Length -ne 42) { throw 'Unexpected Forge marker size.' }
    $stack = [Collections.Generic.Stack[string]]::new()
    $stack.Push($cache)
    while ($stack.Count) {
        foreach ($entry in (Get-ChildItem -LiteralPath $stack.Pop() -Force)) {
            if ($entry.Attributes -band ([IO.FileAttributes]::ReparsePoint -bor [IO.FileAttributes]::Device -bor [IO.FileAttributes]::Offline)) {
                throw 'Unexpected reparse, device or offline Forge cache member.'
            }
            $relative = $entry.FullName.Substring($cache.Length + 1).Replace('\','/')
            if ($entry.PSIsContainer) {
                if (!$dirs.ContainsKey($relative) -or $dirs[$relative] -cne $relative) {
                    throw "Unexpected physical Forge directory: $relative"
                }
                [void]$dirs.Remove($relative)
                $stack.Push($entry.FullName)
                continue
            }
            if (!$files.ContainsKey($relative)) { throw "Unexpected physical Forge file: $relative" }
            $wanted = $files[$relative]
            $stream = [IO.File]::Open($entry.FullName, 'Open', 'Read', 'Read')
            try {
                if ($stream.Length -ne $wanted.Length) { throw "Forge file length mismatch: $relative" }
                $hash = [BitConverter]::ToString($sha.ComputeHash($stream)).Replace('-','')
                if ($hash -cne $wanted.Hash) { throw "Forge file SHA256 mismatch: $relative" }
                if ($relative -ceq $markerPath) {
                    $stream.Position = 0
                    $marker = New-Object byte[] 42
                    if ($stream.Read($marker,0,42) -ne 42 -or
                        [Text.Encoding]::ASCII.GetString($marker) -cne ($ForgeCommit + [char]13 + [char]10)) {
                        throw 'Forge marker commit mismatch.'
                    }
                }
            } finally { $stream.Dispose() }
            [void]$files.Remove($relative)
        }
    }
    if ($files.Count -or $dirs.Count) { throw 'A pinned Forge cache member is missing.' }
    "Prepared Forge cache verified: $FileCount files, $LogicalBytes logical bytes, manifest SHA256 $digest, Forge $ForgeCommit."
} finally { $sha.Dispose() }
