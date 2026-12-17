$ErrorActionPreference='Stop'
$parent=[IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\')
$work=Join-Path $parent ('mtg-forge-data-test-'+[guid]::NewGuid().ToString('N'))
$root=Join-Path $work 'checkout'
$cache=Join-Path $root 'build\forge-gui'
$manifest=Join-Path $work 'synthetic.tsv'
$forge='abcdef0123456789abcdef0123456789abcdef01'
$checker=Join-Path $PSScriptRoot 'check-prepared-forge-data.ps1'
$count=0
function Sha($p) { (Get-FileHash -LiteralPath $p -Algorithm SHA256).Hash }
function Verify([string]$hash=(Sha $manifest),[string]$pin=$forge) {
    & $checker -CheckoutRoot $root -Manifest $manifest -ManifestSha256 $hash -ForgeCommit $pin -FileCount 3 -LogicalBytes $size
}
function Reject($expected,[scriptblock]$run) {
    $failure=$null
    try { & $run | Out-Null } catch { $failure=$_.Exception.Message }
    if (!$failure -or !$failure.Contains($expected)) { throw "Expected '$expected', received '$failure'." }
    $script:count++
}
try {
    [void][IO.Directory]::CreateDirectory((Join-Path $cache 'res\cardsfolder'))
    $contents=[ordered]@{ 'forge-commit.txt'=($forge+[char]13+[char]10); 'res/cardsfolder/cardsfolder.zip'='fake zip'; 'res/notes.txt'='marker' }
    $size=0
    $lines=foreach($name in $contents.Keys) {
        $file=Join-Path $cache $name
        [IO.File]::WriteAllText($file,$contents[$name])
        $len=(Get-Item -LiteralPath $file).Length
        $size+=$len
        $name+[char]9+(Sha $file)+[char]9+$len
    }
    $original=[string]::Join([char]10,[string[]]$lines)+[char]10
    [IO.File]::WriteAllText($manifest,$original)
    Verify | Out-Null
    $count++
    Reject 'manifest SHA256 mismatch' { Verify ('A' * 64) }
    Reject 'marker commit mismatch' { Verify (Sha $manifest) ('a' * 40) }
    $note=Join-Path $cache 'res\notes.txt'
    [IO.File]::WriteAllText($note,'MARKER')
    Reject 'file SHA256 mismatch' { Verify }
    [IO.File]::AppendAllText($note,'+')
    Reject 'file length mismatch' { Verify }
    [IO.File]::Delete($note)
    Reject 'pinned Forge cache member is missing' { Verify }
    [IO.File]::WriteAllText($note,'marker')
    $extra=Join-Path $cache 'res\extra'
    [IO.File]::WriteAllText($extra,'hidden')
    [IO.File]::SetAttributes($extra,[IO.FileAttributes]::Hidden)
    Reject 'Unexpected physical Forge file' { Verify }
    [IO.File]::Delete($extra)
    [void][IO.Directory]::CreateDirectory($extra)
    Reject 'Unexpected physical Forge directory' { Verify }
    [IO.Directory]::Delete($extra)
    [IO.File]::WriteAllText($manifest,$original.Replace('res/notes.txt','res/nul.txt'))
    Reject 'Unsafe Windows member name' { Verify }
    [IO.File]::WriteAllText($manifest,$original.Replace('res/notes.txt','res/notes/../notes.txt'))
    Reject 'Unsafe Windows member name' { Verify }
    [IO.File]::WriteAllText($manifest,$original)
    [IO.File]::Delete($note)
    $upper = Join-Path $cache 'res\NOTES.txt'
    [IO.File]::WriteAllText($upper,'marker')
    Reject 'Unexpected physical Forge file' { Verify }
    [IO.File]::Delete($upper)
    [IO.File]::WriteAllText($note,'marker')
    Verify | Out-Null
    $count++
    "Prepared Forge cache: $count synthetic cases passed, no real data read."
} finally {
    if (Test-Path -LiteralPath $work) {
        $resolved=(Resolve-Path -LiteralPath $work).Path
        if ($resolved -cne $work -or (Split-Path -Parent $resolved) -cne $parent -or
            (Split-Path -Leaf $resolved) -notmatch '^mtg-forge-data-test-[a-f0-9]{32}$' -or
            ((Get-Item -LiteralPath $resolved).Attributes -band [IO.FileAttributes]::ReparsePoint)) { throw 'Unexpected synthetic cleanup path.' }
        Remove-Item -LiteralPath $resolved -Recurse -Force
    }
}
