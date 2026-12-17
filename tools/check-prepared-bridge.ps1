# release.ps1 -CommanderLocal -PreparedBridgeReceipt <external-prepared-inputs.json> -PreparedBridgeReceiptSha256 <independent-sha256>
# The JSON's fixed sibling libraries.sha256 is independently pinned. Place only verified
# prepared bridge inputs in the checkout. This is a point-in-time check, not process
# isolation, hard-link detection, or a guarantee against subsequent changes.
# Read-only verification. The receipt's staged paths are informational, not dereferenced.
function Assert-PreparedBridge([string]$Root, [string]$Receipt, [string]$ReceiptSha256,
    [string]$ApprovedTree, [string]$ApprovedCommit, [string]$ApprovedJar, [string]$ApprovedPins) {
    function CheckedPath([string]$Path, [bool]$Directory) {
        if ($Path -notmatch '^[A-Za-z]:[\\/]') { throw 'Prepared bridge paths must be absolute local drive paths.' }
        $full = [IO.Path]::GetFullPath($Path)
        if ($full.Substring(2).Contains(':')) { throw 'Alternate streams are not supported.' }
        if ([IO.DriveInfo]::new([IO.Path]::GetPathRoot($full)).DriveType -ne [IO.DriveType]::Fixed) {
            throw 'Prepared bridge paths must be on a fixed local drive.'
        }
        $item = Get-Item -LiteralPath $full -Force
        if ($item.PSIsContainer -ne $Directory) { throw 'Unexpected prepared bridge path type.' }
        for ($next = $full; $next; $next = [IO.Path]::GetDirectoryName($next)) {
            if ((Get-Item -LiteralPath $next -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) {
                throw 'Reparse points are not supported in prepared bridge paths.'
            }
        }
        $full
    }
    function Assert-Sha([string]$Path, [string]$Expected) {
        if ($Expected -notmatch '^[A-Fa-f0-9]{64}$' -or
            (Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash -ne $Expected) {
            throw 'Prepared bridge SHA-256 mismatch.'
        }
    }
    $rootPath = CheckedPath $Root $true
    $receiptPath = CheckedPath $Receipt $false
    if ($receiptPath.StartsWith($rootPath.TrimEnd('\','/') + '\', [StringComparison]::OrdinalIgnoreCase)) {
        throw 'Supply a separately pinned receipt outside the checkout.'
    }
    Assert-Sha $receiptPath $ReceiptSha256
    $data = Get-Content -LiteralPath $receiptPath -Raw | ConvertFrom-Json
    if ($data.BridgeTree -ne $ApprovedTree -or $data.BridgeCommit -ne $ApprovedCommit -or
        $data.JarSHA256 -ne $ApprovedJar -or $data.LibraryManifestSHA256 -ne $ApprovedPins -or $data.LibraryCount -ne 74) {
        throw 'Prepared receipt does not match the approved bridge, tree and dependency pins.'
    }
    $tree = & git -C $rootPath rev-parse 'HEAD:bridge'
    if ($LASTEXITCODE -ne 0 -or $tree -ne $ApprovedTree) { throw 'Prepared bridge source tree mismatch.' }
    $tracked = @(& git -C $rootPath ls-files -v -- bridge)
    if ($LASTEXITCODE -ne 0 -or @($tracked | Where-Object { $_ -cnotmatch '^H ' }).Count -ne 0) {
        throw 'Prepared bridge tracked sources must be visible to Git integrity checks.'
    }
    & git -C $rootPath diff --quiet HEAD -- bridge
    if ($LASTEXITCODE -ne 0) { throw 'Prepared bridge has modified tracked sources.' }
    $loose = @(& git -C $rootPath ls-files --others --exclude-standard -- bridge)
    if ($LASTEXITCODE -ne 0 -or $loose.Count -ne 0) { throw 'Unexpected untracked bridge sources.' }
    # The packager mirrors these owned trees from disk, not from Git's index.
    foreach ($prefix in 'bridge/src','bridge/test-decks') {
        $folder = CheckedPath (Join-Path $rootPath $prefix) $true
        $files = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
        $dirs = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
        $owned = @(& git -C $rootPath -c core.quotePath=false ls-tree -r HEAD -- $prefix)
        if ($LASTEXITCODE -ne 0 -or !$owned.Count) { throw 'Missing tracked prepared bridge mirror tree.' }
        foreach ($record in $owned) {
            if ($record -cnotmatch '^100(?:644|755) blob [a-f0-9]{40}\t([A-Za-z0-9_./+ -]+)$') {
                throw 'Unexpected tracked mirror path or file mode.'
            }
            $relative = $Matches[1]
            if (!$relative.StartsWith($prefix + '/', [StringComparison]::Ordinal) -or !$files.Add($relative)) {
                throw 'Invalid or duplicate tracked mirror path.'
            }
            $dir = $relative.Substring(0, $relative.LastIndexOf('/'))
            while ($dir -cne $prefix) {
                [void]$dirs.Add($dir)
                $dir = $dir.Substring(0, $dir.LastIndexOf('/'))
            }
        }
        $stack = [Collections.Generic.Stack[string]]::new()
        $stack.Push($folder)
        while ($stack.Count -gt 0) {
            $parent = $stack.Pop()
            foreach ($entry in (Get-ChildItem -LiteralPath $parent -Force)) {
                if ($entry.Attributes -band [IO.FileAttributes]::ReparsePoint) {
                    throw 'Reparse points are not supported in prepared bridge mirrors.'
                }
                $relative = $entry.FullName.Substring($rootPath.Length + 1).Replace('\','/')
                if ($entry.PSIsContainer) {
                    if (!$dirs.Remove($relative)) { throw 'Unexpected physical directory in prepared bridge mirror.' }
                    $stack.Push($entry.FullName)
                } elseif (!$files.Remove($relative)) { throw 'Unexpected physical file in prepared bridge mirror.' }
            }
        }
        if ($files.Count -or $dirs.Count) { throw 'Missing tracked member in prepared bridge mirror.' }
    }
    $pinsPath = CheckedPath (Join-Path (Split-Path -Parent $receiptPath) 'libraries.sha256') $false
    Assert-Sha $pinsPath $ApprovedPins
    $pins = @{}
    foreach ($line in (Get-Content -LiteralPath $pinsPath)) {
        if ($line -notmatch '^([a-fA-F0-9]{64})  ([a-zA-Z0-9][a-zA-Z0-9._+-]*\.jar)$') { throw 'Invalid dependency pin.' }
        if ($pins.ContainsKey($Matches[2])) { throw 'Duplicate dependency pin.' }
        $pins[$Matches[2]] = $Matches[1]
    }
    if ($pins.Count -ne 74) { throw 'Expected exactly 74 dependency pins.' }
    $target = CheckedPath (Join-Path $rootPath 'bridge\target') $true
    Assert-Sha (CheckedPath (Join-Path $target 'mtg-bridge.jar') $false) $ApprovedJar
    $lib = CheckedPath (Join-Path $target 'lib') $true
    $actual = @(Get-ChildItem -LiteralPath $lib -Force)
    if ($actual.Count -ne $pins.Count) { throw 'Unexpected prepared dependency count.' }
    $bytes = [long]0
    foreach ($entry in $actual) {
        if ($entry.Name -cnotin $pins.Keys) { throw 'Unexpected prepared dependency member.' }
        Assert-Sha (CheckedPath $entry.FullName $false) $pins[$entry.Name]
        $bytes += $entry.Length
    }
    if ($bytes -ne $data.LibraryBytes) { throw 'Prepared library byte total mismatch.' }
}
