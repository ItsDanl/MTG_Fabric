$ErrorActionPreference = 'Stop'
. "$PSScriptRoot\check-prepared-bridge.ps1"
$parent = [IO.Path]::GetFullPath([IO.Path]::GetTempPath())
$work = Join-Path $parent ('mtg-prepared-bridge-test-' + [guid]::NewGuid().ToString('N'))
$root = Join-Path $work 'synthetic'
$lib = Join-Path $root 'bridge\target\lib'
$receipt = Join-Path $work 'synthetic.json'
$pins = Join-Path $work 'libraries.sha256'
$jar = Join-Path $root 'bridge\target\mtg-bridge.jar'
$count = 0
function Hash($f) { (Get-FileHash -LiteralPath $f -Algorithm SHA256).Hash }
function Verify($sha) { Assert-PreparedBridge $root $receipt $sha $tree $commit $jarHash $pinHash }
function Reject($expected, [scriptblock]$test) {
    $message = $null
    try { & $test } catch { $message = $_.Exception.Message }
    if (!$message -or !$message.Contains($expected)) { throw "Expected rejection '$expected'; got '$message'." }
    $script:count++
}
try {
    [void][IO.Directory]::CreateDirectory($lib)
    Set-Content -LiteralPath (Join-Path $root '.gitignore') -Value @('bridge/target/','*.ignore')
    [void][IO.Directory]::CreateDirectory((Join-Path $root 'bridge\src'))
    [void][IO.Directory]::CreateDirectory((Join-Path $root 'bridge\test-decks'))
    [IO.File]::WriteAllText((Join-Path $root 'bridge\test-decks\stock.txt'),'1 Forest')
    $source = Join-Path $root 'bridge\src\Synthetic.java'
    Set-Content -LiteralPath $source -Value 'class Synthetic {}'
    & git -C $root init -q
    if ($LASTEXITCODE) { throw 'Synthetic git init failed' }
    & git -C $root add -- .gitignore bridge/src/Synthetic.java bridge/test-decks/stock.txt
    if ($LASTEXITCODE) { throw 'Synthetic git add failed' }
    & git -C $root -c core.hooksPath=NUL -c commit.gpgSign=false -c user.name=Fixture -c user.email=fixture@example.invalid commit -qm 'Synthetic source'
    if ($LASTEXITCODE) { throw 'Synthetic git commit failed' }
    $tree = & git -C $root rev-parse 'HEAD:bridge'
    $commit = & git -C $root rev-parse HEAD
    [IO.File]::WriteAllText($jar, 'synthetic bridge')
    $jarHash = Hash $jar
    $total = 0
    $rows = foreach ($i in 1..74) {
        $name = 'test-{0:D2}.jar' -f $i
        $file = Join-Path $lib $name
        [IO.File]::WriteAllText($file, "synthetic $i")
        $total += (Get-Item -LiteralPath $file).Length
        "$(Hash $file)  $name"
    }
    [IO.File]::WriteAllLines($pins,[string[]]$rows)
    $pinHash = Hash $pins
    $payload = @{ BridgeTree=$tree; BridgeCommit=$commit; JarSHA256=$jarHash; LibraryManifestSHA256=$pinHash;
        LibraryCount=74; LibraryBytes=$total }
    $payload | ConvertTo-Json | Set-Content -LiteralPath $receipt
    $receiptHash = Hash $receipt
    Verify $receiptHash
    $count++
    Reject 'SHA-256 mismatch' { Verify ('A' * 64) }
    Reject 'does not match the approved' { Assert-PreparedBridge $root $receipt $receiptHash ('0' * 40) $commit $jarHash $pinHash }
    [IO.File]::AppendAllText($source, 'changed')
    Reject 'modified tracked sources' { Verify $receiptHash }
    & git -C $root restore -- bridge/src/Synthetic.java
    if ($LASTEXITCODE) { throw 'Synthetic restore failed' }
    & git -C $root update-index --assume-unchanged bridge/src/Synthetic.java
    if ($LASTEXITCODE) { throw 'Synthetic index setup failed' }
    Reject 'must be visible' { Verify $receiptHash }
    & git -C $root update-index --no-assume-unchanged bridge/src/Synthetic.java
    if ($LASTEXITCODE) { throw 'Synthetic index restore failed' }
    $extra = Join-Path $root 'bridge\Untracked.java'
    [IO.File]::WriteAllText($extra,'extra')
    Reject 'untracked bridge sources' { Verify $receiptHash }
    [IO.File]::Delete($extra)
    [IO.File]::AppendAllText($jar,'changed')
    Reject 'SHA-256 mismatch' { Verify $receiptHash }
    [IO.File]::WriteAllText($jar,'synthetic bridge')
    $member = Join-Path $lib 'test-01.jar'
    [IO.File]::AppendAllText($member,'changed')
    Reject 'SHA-256 mismatch' { Verify $receiptHash }
    [IO.File]::WriteAllText($member,'synthetic 1')
    foreach ($treeName in 'src','test-decks') {
        $extraMirror = Join-Path $root "bridge\$treeName\extra.ignore"
        [IO.File]::WriteAllText($extraMirror,'ignored, still physically packaged')
        Reject 'Unexpected physical file' { Verify $receiptHash }
        [IO.File]::Delete($extraMirror)
        $dirMirror = Join-Path $root "bridge\$treeName\empty.ignore"
        [void][IO.Directory]::CreateDirectory($dirMirror)
        Reject 'Unexpected physical directory' { Verify $receiptHash }
        [IO.Directory]::Delete($dirMirror)
    }
    Verify $receiptHash
    $count++
    $extraLib = Join-Path $lib 'extra.jar'
    [IO.File]::WriteAllText($extraLib,'extra')
    Reject 'dependency count' { Verify $receiptHash }
    [IO.File]::Delete($extraLib)
    [IO.File]::AppendAllText($pins,'changed')
    Reject 'SHA-256 mismatch' { Verify $receiptHash }
    "Prepared bridge: $count checks passed (synthetic local files only)."
} finally {
    if (Test-Path -LiteralPath $work) {
        $resolved = (Resolve-Path -LiteralPath $work).Path
        if ($resolved -cne $work -or (Split-Path -Parent $resolved).TrimEnd('\') -cne $parent.TrimEnd('\') -or
            (Split-Path -Leaf $resolved) -notmatch '^mtg-prepared-bridge-test-[A-Fa-f0-9]{32}$' -or
            ((Get-Item -LiteralPath $resolved).Attributes -band [IO.FileAttributes]::ReparsePoint)) {
            throw 'Refusing to clean unexpected synthetic directory.'
        }
        Remove-Item -LiteralPath $resolved -Recurse -Force
    }
}
