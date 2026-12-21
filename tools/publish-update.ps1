# Publishes the package made by package-windows.ps1 as an update on GitHub (public releases of this repo).
# Easiest: in Unity, menu  MTG Fabric > Publish update  (builds, packages, then runs this).
#
# What it does (needs the GitHub CLI "gh", signed in: winget install GitHub.cli, then gh auth login):
#   1. reads dist\MTG Fabric\version.json (game + engine versions)
#   2. release "game-<version>": the game update zip + the full zip (for new friends)
#   3. release "engine-<version>": the engine zip, only if that engine isn't published yet
#   4. release "updates": mutable latest.json (what friends' games check), advanced only after verification
# For an already-live engine, optionally supply the retained verified.json alongside its original engine archive.
param(
    [string]$Repo = 'ItsDanl/MTG_Fabric',
    [Parameter(Mandatory)][string]$Dist,
    [string]$PublishedEngineReceipt
)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
Set-Location $root

# Unity (and any window opened before gh was installed) keeps the PATH it started with, so gh may be missing from
# it: reload PATH from Windows' saved settings, and fall back to gh's usual install folder.
$env:Path = [Environment]::GetEnvironmentVariable('Path', 'Machine') + ';' + [Environment]::GetEnvironmentVariable('Path', 'User') + ';' + $env:Path
foreach ($dir in "$env:ProgramFiles\GitHub CLI", "$env:LOCALAPPDATA\Programs\GitHub CLI") { if (Test-Path (Join-Path $dir 'gh.exe')) { $env:Path += ';' + $dir } }
if (-not (Get-Command gh -ErrorAction SilentlyContinue)) { throw "GitHub CLI not found. Install it (winget install GitHub.cli), then run: gh auth login" }
# gh writes to stderr when something doesn't exist; with ErrorActionPreference Stop, PowerShell would treat that
# as a crash, so these checks look at the exit code only.
function Quietly([scriptblock]$cmd) { $old = $ErrorActionPreference; $ErrorActionPreference = 'Continue'; & $cmd 2>&1 | Out-Null; $code = $LASTEXITCODE; $ErrorActionPreference = $old; return $code }
if ((Quietly { gh auth status }) -ne 0) { throw "GitHub CLI isn't signed in. Run: gh auth login" }

$hashes = & "$PSScriptRoot\check-package.ps1" -Dist $Dist -PassThru
$v = Get-Content (Join-Path $dist 'MTG Fabric\version.json') -Raw | ConvertFrom-Json
$gameZip = Join-Path $dist "MTG-Fabric-game-$($v.game).zip"
$engineZip = Join-Path $dist "MTG-Fabric-engine-$($v.engine).zip"
$fullZip = Get-ChildItem -LiteralPath $dist -Filter 'MTG-Fabric-20*.zip' -File
foreach ($f in $gameZip, $engineZip) { if (-not (Test-Path $f)) { throw "Missing $f. Run tools\package-windows.ps1 first." } }
$base = "https://github.com/$Repo/releases/download"

# gh prints progress and notes on stderr. When Unity runs this script, stderr is captured, and Windows PowerShell turns
# every captured stderr line into an error, which stops the script under ErrorActionPreference Stop even when gh
# succeeded. So gh's real result is its exit code; its messages are shown as plain text.
function Run-Gh { $old = $ErrorActionPreference; $ErrorActionPreference = 'Continue'; & gh.exe @args 2>&1 | ForEach-Object { Write-Host "  $_" }; $code = $LASTEXITCODE; $ErrorActionPreference = $old; $global:LASTEXITCODE = $code }

# Windows PowerShell's ConvertFrom-Json can collapse repeated JSON names. Read
# the built-in .NET JSON XML infoset instead: one element per original property,
# preserving case, duplicates, and string/number/null before conversion.
Add-Type -AssemblyName System.Runtime.Serialization
. "$PSScriptRoot\verify-release-source.ps1"
$expectedCommit = Read-PackageSourceCommit (Join-Path $Dist 'verified.json')
function Read-ManifestObject([Xml.XmlElement]$node, [string[]]$allowed, [string]$label) {
    if (!$node -or $node.GetAttribute('type') -cne 'object') { throw "Invalid live manifest object: $label." }
    $members = @{}
    foreach ($member in $node.ChildNodes) {
        if ($member -isnot [Xml.XmlElement]) { throw "Invalid live manifest member: $label." }
        $name = if ($member.NamespaceURI -ceq 'item' -and $member.LocalName -ceq 'item') { $member.GetAttribute('item') }
            else { $member.LocalName }
        if ($allowed -cnotcontains $name) { throw "Unexpected or noncanonical live manifest key: $label.$name." }
        if ($members.ContainsKey($name)) { throw "Duplicate live manifest key: $label.$name." }
        $members.Add($name, $member)
    }
    return $members
}

function Parse-LiveManifest([byte[]]$bytes) {
    # This manifest contains two small objects. Bound input and use strict UTF-8;
    # the legacy publisher may include one UTF-8 BOM or different formatting.
    if (!$bytes.Length -or $bytes.Length -gt 65536) { throw 'Unexpected live manifest length.' }
    $encoding = [Text.UTF8Encoding]::new($false, $true)
    $text = $encoding.GetString($bytes)
    if ($text[0] -eq [char]0xFEFF) { $text = $text.Substring(1) }
    if (!$text) { throw 'Empty live manifest.' }
    $quota = [Xml.XmlDictionaryReaderQuotas]::new()
    $quota.MaxDepth = 8
    $quota.MaxStringContentLength = 65536
    $reader = [Runtime.Serialization.Json.JsonReaderWriterFactory]::CreateJsonReader($encoding.GetBytes($text), $quota)
    try {
        $document = [Xml.XmlDocument]::new()
        $document.XmlResolver = $null
        $document.Load($reader)
    } finally { $reader.Dispose() }

    $root = Read-ManifestObject $document.DocumentElement @('game','engine') 'root'
    $result = @{}
    foreach ($part in 'game','engine') {
        $fields = Read-ManifestObject $root[$part] @('version','url','size','sha256') $part
        $item = [ordered]@{}
        foreach ($field in 'version','url','sha256') {
            if ($field -ceq 'sha256' -and !$fields.ContainsKey($field)) { continue }
            $value = $fields[$field]
            if (!$value -or $value.GetAttribute('type') -cne 'string' -or !$value.InnerText) {
                throw "Invalid live manifest field: $part.$field."
            }
            $item[$field] = $value.InnerText
        }
        $size = 0L
        $number = $fields['size']
        if (!$number -or $number.GetAttribute('type') -cne 'number' -or
            ![long]::TryParse($number.InnerText, [Globalization.NumberStyles]::None, [Globalization.CultureInfo]::InvariantCulture, [ref]$size) -or $size -le 0) {
            throw "Invalid live manifest field: $part.size."
        }
        $item['size'] = $size
        $result[$part] = [pscustomobject]$item
    }
    return [pscustomobject]$result
}

function Read-LiveManifest([byte[]]$ExpectedUpload = $null) {
    $path = Join-Path $dist 'published.json'
    & gh release download updates --repo $Repo --pattern latest.json --output $path --clobber
    if ($LASTEXITCODE) { throw 'Cannot check the current update. Retry when GitHub is available.' }
    $bytes = [IO.File]::ReadAllBytes($path)
    if ($ExpectedUpload) {
        if ($bytes.Length -ne $ExpectedUpload.Length) { throw 'Live latest.json differs from the exact uploaded bytes.' }
        for ($i = 0; $i -lt $bytes.Length; $i++) {
            if ($bytes[$i] -ne $ExpectedUpload[$i]) { throw 'Live latest.json differs from the exact uploaded bytes.' }
        }
    }
    $data = Parse-LiveManifest $bytes
    if ([string]::CompareOrdinal($data.game.version, $v.game) -gt 0) { throw 'A newer update is already live. Build again.' }
    return $data
}

# One authenticated REST request distinguishes a missing release (HTTP 404) from
# query failure. Existing tags are immutable; a failed create never falls back to upload.
function Read-Release($tag, [switch]$AllowMissing) {
    $old = $ErrorActionPreference
    try {
        $ErrorActionPreference = 'Continue'
        $response = & gh api --hostname github.com --include "repos/$Repo/releases/tags/$tag" 2>&1
        $code = $LASTEXITCODE
    } finally { $ErrorActionPreference = $old }
    $http = (@($response | Where-Object { $_ -is [string] }) -join "`n") -replace "`r`n", "`n"
    $separator = $http.IndexOf("`n`n", [StringComparison]::Ordinal)
    if ($separator -lt 0) { throw "Could not verify $tag (no HTTP response)." }
    $status = ($http.Substring(0, $separator) -split "`n", 2)[0]
    if ($AllowMissing -and $status -cmatch '\AHTTP/\d+(?:\.\d+)? 404(?: .*)?\z') { return $null }
    if ($code -ne 0 -or $status -cnotmatch '\AHTTP/\d+(?:\.\d+)? 200(?: .*)?\z') { throw "Could not verify $tag." }
    $release = $http.Substring($separator + 2) | ConvertFrom-Json
    if ($release.tag_name -isnot [string] -or $release.tag_name -cne $tag -or
        $release.draft -isnot [bool] -or $release.draft) { throw "Expected the published release $tag." }
    return $release
}

function Confirm-Asset($assets, $tag, $name, [IO.FileInfo]$archive, $hashes) {
    $matchesByName = @($assets | Where-Object { $_.name -is [string] -and $_.name -ceq $name })
    if ($matchesByName.Count -ne 1) { throw "Expected exactly one release asset: $name. Use a new version if the existing tag is incomplete." }
    $asset = $matchesByName[0]
    if ($asset.state -isnot [string] -or $asset.state -cne 'uploaded' -or
        $asset.browser_download_url -isnot [string] -or $asset.browser_download_url -cne "$base/$tag/$name" -or
        ($asset.size -isnot [long] -and $asset.size -isnot [int]) -or $asset.size -le 0 -or $asset.size -ne $archive.Length) {
        throw "Upload incomplete, wrong URL or wrong size: $name. Do not replace an existing release asset."
    }
    # The full zip is renamed for GitHub. Its original filename is the receipt key.
    $expected = $hashes[$archive.Name]
    if ($expected -isnot [string] -or $expected -cnotmatch '\A[0-9A-Fa-f]{64}\z' -or
        $asset.digest -isnot [string] -or
        ![string]::Equals($asset.digest, "sha256:$expected", [StringComparison]::OrdinalIgnoreCase)) {
        throw "Missing or mismatched SHA-256: $name. Check the verified package or retained engine receipt. Do not replace an existing release asset."
    }
    return $asset.size
}

# The old pointer may have no checksum fields. A new pointer carries both;
# a present invalid or incomplete pair is never treated as legacy metadata.
function Read-ManifestHashes($manifest) {
    $hashes = @{}
    foreach ($part in 'game','engine') {
        $entry = $manifest.$part
        $keys = if ($entry -is [Collections.IDictionary]) { @($entry.Keys) }
            else { @($entry.PSObject.Properties.Name) }
        $keysByName = @($keys | Where-Object { $_ -ieq 'sha256' })
        if (!$keysByName.Count) { continue }
        $hash = $entry.sha256
        if ($keysByName.Count -ne 1 -or $keysByName[0] -cne 'sha256' -or
            $hash -isnot [string] -or $hash -cnotmatch '\A[0-9A-Fa-f]{64}\z') {
            throw "Invalid live manifest: $part.sha256."
        }
        $hashes[$part] = $hash
    }
    if ($hashes.Count -eq 1) { throw 'Live manifest requires both update checksums or neither.' }
    return $hashes
}

function Confirm-Manifest($actual, $expected, [switch]$AllowLegacy) {
    $actualHashes = Read-ManifestHashes $actual
    $expectedHashes = Read-ManifestHashes $expected
    if ($actualHashes.Count -ne $expectedHashes.Count -and !($AllowLegacy -and !$actualHashes.Count)) {
        throw 'Check the live manifest: checksum presence differs.'
    }
    foreach ($part in 'game','engine') {
        foreach ($field in 'version','url','size') {
            $value = $actual.$part.$field
            $valid = if ($field -eq 'size') { $value -is [long] -or $value -is [int] } else { $value -is [string] }
            if (!$valid -or $value -cne $expected.$part.$field) { throw "Check the live manifest: $part.$field differs." }
        }
        if ($actualHashes.Count -and ![string]::Equals($actualHashes[$part], $expectedHashes[$part], [StringComparison]::OrdinalIgnoreCase)) {
            throw "Check the live manifest: $part.sha256 differs."
        }
    }
}

$previous = Read-LiveManifest
$previousHashes = Read-ManifestHashes $previous
$alreadyLive = $previous.game.version -ceq $v.game
if ($alreadyLive -and $previous.engine.version -cne $v.engine) { throw 'Version collision. Build again.' }
$gameTag = "game-$($v.game)"
$engineTag = "engine-$($v.engine)"
Assert-GameSourceTag $Repo $gameTag $expectedCommit
$gameArchive = Get-Item -LiteralPath $gameZip
$engineArchive = Get-Item -LiteralPath $engineZip
$engineHashes = $hashes
$full = "MTG-Fabric-full-$($v.game).zip"

# A rebuilt ZIP includes the new game's version.json. Only the already-live engine
# can use a separately revalidated retained receipt and its original engine archive.
$liveEngine = $previous.engine.version -ceq $v.engine
if ($PublishedEngineReceipt) {
    if (!$liveEngine) { throw 'A new engine must use this build''s verified package.' }
    $retained = & "$PSScriptRoot\check-retained-engine.ps1" -Receipt $PublishedEngineReceipt -EngineVersion $v.engine `
        -CurrentArchive $engineArchive.FullName -CurrentHash $hashes[$engineArchive.Name]
    $engineArchive = $retained.Archive
    $engineHashes = $retained.Hashes
}

# Check all existing immutable artifacts before any release creation. Absence is
# allowed only for not-yet-live versions. Wrong/partial releases require a new version.
$gameRelease = Read-Release $gameTag -AllowMissing:(!$alreadyLive)
$engineRelease = Read-Release $engineTag -AllowMissing:(!$liveEngine)
if ($gameRelease) {
    $gameSize = Confirm-Asset $gameRelease.assets $gameTag $gameArchive.Name $gameArchive $hashes
    $null = Confirm-Asset $gameRelease.assets $gameTag $full $fullZip $hashes
}
if ($engineRelease) {
    $engineSize = Confirm-Asset $engineRelease.assets $engineTag $engineArchive.Name $engineArchive $engineHashes
}

if (!$gameRelease) {
    Write-Host "1/3 Game $($v.game) ..."
    Copy-Item -LiteralPath $fullZip.FullName -Destination (Join-Path $dist $full) -Force
    Assert-GameSourceTag $Repo $gameTag $expectedCommit
    Run-Gh release create $gameTag $gameZip (Join-Path $dist $full) --repo $Repo --verify-tag --title "Game $($v.game)" `
        --notes "In Settings, click Update. Older versions may show Check first on the Game row. New players: download $full, unzip, run MTG Fabric.exe."
    if ($LASTEXITCODE -ne 0) { throw 'Could not create the game release. A conflicting or incomplete tag requires a new version; existing assets were not replaced.' }
}
if (!$engineRelease) {
    Write-Host "2/3 Engine $($v.engine) ..."
    Run-Gh release create $engineTag $engineZip --repo $Repo --title "Engine $($v.engine)" --notes "Java runtime and Forge's card data."
    if ($LASTEXITCODE -ne 0) { throw 'Could not create the engine release. Existing assets were not replaced.' }
}

# Recheck all three immutable artifacts after any write, before accepting a resume
# or touching the mutable pointer. No distribution is atomic across GitHub releases.
if (!$gameRelease -or !$engineRelease) {
    $gameAssets = (Read-Release $gameTag).assets
    $gameSize = Confirm-Asset $gameAssets $gameTag $gameArchive.Name $gameArchive $hashes
    $null = Confirm-Asset $gameAssets $gameTag $full $fullZip $hashes
    $engineSize = Confirm-Asset (Read-Release $engineTag).assets $engineTag $engineArchive.Name $engineArchive $engineHashes
}

$latest = [ordered]@{
    game   = [ordered]@{ version = $v.game; url = "$base/$gameTag/$($gameArchive.Name)"; size = $gameSize; sha256 = $hashes[$gameArchive.Name].ToLowerInvariant() }
    engine = [ordered]@{ version = $v.engine; url = "$base/$engineTag/$($engineArchive.Name)"; size = $engineSize; sha256 = $engineHashes[$engineArchive.Name].ToLowerInvariant() }
}
$current = Read-LiveManifest
if ($alreadyLive -or $current.game.version -ceq $v.game) {
    Confirm-Manifest $current $latest -AllowLegacy:(!$previousHashes.Count)
    Assert-GameSourceTag $Repo $gameTag $expectedCommit
    Write-Host "Game $($v.game) is already live and verified."
    return
}

# A concurrent publisher may have changed the source manifest while the assets were uploading.
Confirm-Manifest $current $previous
Write-Host "3/3 latest.json ..."
$file = Join-Path $dist 'latest.json'
# Without a byte-order mark: Windows PowerShell's "-Encoding utf8" adds one, which JSON readers may refuse.
$uploadBytes = [Text.UTF8Encoding]::new($false).GetBytes(($latest | ConvertTo-Json))
Assert-GameSourceTag $Repo $gameTag $expectedCommit
[IO.File]::WriteAllBytes($file, $uploadBytes)
Assert-GameSourceTag $Repo $gameTag $expectedCommit
Run-Gh release upload updates $file --repo $Repo --clobber
if ($LASTEXITCODE -ne 0) { throw "Couldn't upload latest.json." }
Confirm-Manifest (Read-LiveManifest -ExpectedUpload $uploadBytes) $latest
Assert-GameSourceTag $Repo $gameTag $expectedCommit

Write-Host "OK: published game $($v.game) (engine $($v.engine)). Friends: Settings > Update."
Write-Host "New players: https://github.com/$Repo/releases/tag/game-$($v.game)"
