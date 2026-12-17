# Run with Windows PowerShell 5.1 or PowerShell 7; no dependencies or release access.
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.IO.Compression
Add-Type -AssemblyName System.IO.Compression.FileSystem

$here = [IO.Path]::GetFullPath($PSScriptRoot)
$validator = Join-Path $here 'check-package.ps1'
[xml]$pom = Get-Content -LiteralPath (Join-Path (Split-Path -Parent $here) 'bridge/pom.xml') -Raw
$forgeVersion = [string]$pom.project.properties.'forge.version'
$parent = [IO.Path]::GetFullPath([IO.Path]::GetTempPath())
$prefix = 'mtgfabric-check-package-'
$work = Join-Path $parent ($prefix + [Guid]::NewGuid().ToString('N'))
[IO.Directory]::CreateDirectory($work) | Out-Null
$gameVersion = '2026.12.31.235959'
$engineVersion = 'forge-fixture-java25.0.1'
$fullName = 'MTG-Fabric-2026-12-31.zip'
$gameName = "MTG-Fabric-game-$gameVersion.zip"
$engineName = "MTG-Fabric-engine-$engineVersion.zip"
$version = [ordered]@{ game = $gameVersion; engine = $engineVersion } | ConvertTo-Json -Compress
$forgePaths = @('ai', 'core', 'game', 'gui' | ForEach-Object { "engine/bridge/target/lib/forge-$_-$forgeVersion.jar" })
$bridge = 'engine/bridge/target/mtg-bridge.jar'
$gamePaths = @('MTG Fabric.exe', 'MTG Fabric_Data/Managed/MTGFabric.Runtime.dll', $bridge, 'engine/package.txt') + $forgePaths
$enginePaths = @('engine/runtime/bin/java.exe', 'engine/build/forge-gui/res/cardsfolder/cardsfolder.zip')
$checks = 0

function Write-Archive($Path, [string[]]$Entries, $EmptyEntry) {
    $zip = [IO.Compression.ZipFile]::Open($Path, [IO.Compression.ZipArchiveMode]::Create)
    try {
        foreach ($entry in $Entries + 'version.json') {
            $member = $zip.CreateEntry("MTG Fabric/$entry")
            if ($entry -eq $EmptyEntry) { continue }
            $writer = [IO.StreamWriter]::new($member.Open())
            try {
                if ($entry -eq 'version.json') { $writer.Write($version) }
                else { $writer.Write('fixture') }
            } finally { $writer.Dispose() }
        }
    } finally { $zip.Dispose() }
}

function New-Fixture($Case, $Archive, $Omit, $Empty, $Include) {
    $dist = Join-Path $work $Case
    $staging = Join-Path $dist 'MTG Fabric'
    [IO.Directory]::CreateDirectory($staging) | Out-Null
    [IO.File]::WriteAllText((Join-Path $staging 'version.json'), $version)
    $paths = [ordered]@{}
    $paths[$fullName] = $gamePaths + $enginePaths
    $paths[$gameName] = $gamePaths
    $paths[$engineName] = $enginePaths
    foreach ($name in $paths.Keys) {
        $entries = $paths[$name]
        if ($name -eq $Archive) {
            $entries = $entries | Where-Object { $_ -ne $Omit }
            if ($Include) { $entries = @($entries) + $Include }
        }
        Write-Archive (Join-Path $dist $name) $entries $(if ($name -eq $Archive) { $Empty })
    }
    $dist
}

# Exercise the real publisher with both CLI spellings intercepted in this scope.
# No gh process, network, account, real package, or deployment is involved.
function Test-Publisher($Case, $ExpectedError, [switch]$Resume, [switch]$Reuse) {
    $repoName = 'fixture/package'
    $download = "https://github.com/$repoName/releases/download"
    $publishedFull = "MTG-Fabric-full-$gameVersion.zip"
    $engineSource = if ($Reuse) { $retained } else { $good }
    function Asset($folder, $local, $remote, $tag) {
        $item = Get-Item -LiteralPath (Join-Path $folder $local)
        return @{
            name = $remote; state = 'uploaded'; size = $item.Length
            digest = "sha256:$((Get-FileHash -LiteralPath $item.FullName -Algorithm SHA256).Hash.ToLowerInvariant())"
            browser_download_url = "$download/$tag/$remote"
        }
    }
    $g = Asset $good $gameName $gameName "game-$gameVersion"
    $f = Asset $good $fullName $publishedFull "game-$gameVersion"
    $e = Asset $engineSource $engineName $engineName "engine-$engineVersion"
    $fake = @{
        game = @{ tag_name = "game-$gameVersion"; draft = $false; assets = @($g,$f) }
        engine = @{ tag_name = "engine-$engineVersion"; draft = $false; assets = @($e) }
        manifest = @{
            game = @{ version = $gameVersion; size = $g.size; url = $g.browser_download_url }
            engine = @{ version = $engineVersion; size = $e.size; url = $e.browser_download_url }
        }
        writes = 0; uploads = 0; gameReads = 0; engineReads = 0; reads = 0
    }
    if (!$Resume) { $fake.manifest.game.version = '2024.01.01.010101' }
    if (!$Reuse -and !$Resume) { $fake.manifest.engine.version = 'forge-old-java17' }
    $bad = 'sha256:' + ('0' * 64)
    switch ($Case) {
        'wrong-game' { $g.digest = $bad }
        'wrong-full' { $f.digest = $bad }
        'missing' { $e.Remove('digest') }
        'duplicate' { $fake.game.assets += $g }
        'wrong-url' { $fake.manifest.game.url += '/other' }
        'wrong-engine' { $e.digest = $bad }
        'new-override' { $fake.manifest.engine.version = 'forge-old-java17' }
        'wrong-size' { $g.size++ }
        'partial' { $f.state = 'starter' }
        'draft' { $fake.game.draft = $true }
        'digest-array' { $g.digest = @($g.digest) }
        'wrong-new-engine' { $e.digest = $bad }
    }

    function gh {
        $global:LASTEXITCODE = 0
        if ($args[0] -eq 'auth' -and $args[1] -eq 'status') { return }
        if ($args[0] -eq 'release' -and $args[1] -eq 'view') { $global:LASTEXITCODE = 1; return }
        if ($args[0] -eq 'release' -and $args[1] -eq 'download' -and $args[2] -eq 'updates') {
            $fake.reads++
            if ($Case -eq 'concurrent' -and $fake.reads -eq 2) { $fake.manifest.engine.version = 'forge-other-java17' }
            $destination = Join-Path $good 'published.json'
            if ($args -notcontains $destination) { throw 'Unexpected manifest destination.' }
            [IO.File]::WriteAllText($destination, ($fake.manifest | ConvertTo-Json))
            return
        }
        if ($args[0] -eq 'api' -and $args[2] -eq 'github.com') {
            if ($args[3] -ceq "repos/$repoName/releases/tags/game-$gameVersion") {
                $fake.gameReads++
                return ($fake.game | ConvertTo-Json -Depth 5)
            }
            if ($args[3] -ceq "repos/$repoName/releases/tags/engine-$engineVersion") {
                $fake.engineReads++
                if ($Case -eq 'swapped' -and $fake.engineReads -gt 1) { $fake.engine.assets[0].digest = $bad }
                return ($fake.engine | ConvertTo-Json -Depth 5)
            }
        }
        throw 'Unexpected simulated gh call.'
    }

    function gh.exe {
        $global:LASTEXITCODE = 0
        $fake.writes++
        if ($args[0] -eq 'release' -and $args[1] -eq 'create') { return }
        if ($args[0] -eq 'release' -and $args[1] -eq 'upload' -and $args[2] -eq 'updates') {
            $fake.uploads++
            if (!$fake.gameReads -or !$fake.engineReads) { throw 'Premature manifest upload.' }
            $fake.manifest = Get-Content -LiteralPath $args[3] -Raw | ConvertFrom-Json
            return
        }
        throw 'Unexpected simulated write.'
    }

    foreach ($command in 'gh','gh.exe') {
        if ((Get-Command $command).CommandType -ne 'Function') { throw "No mock for $command." }
    }
    $latestPath = Join-Path $good 'latest.json'
    [IO.File]::WriteAllText($latestPath, 'unchanged')
    $options = @{ Dist = $good; Repo = $repoName }
    if ($Reuse) { $options.PublishedEngineReceipt = Join-Path $retained 'verified.json' }
    $oldPath = $env:Path
    $oldCode = $global:LASTEXITCODE
    $problem = $null
    Push-Location
    try { & "$here\publish-update.ps1" @options 6>$null }
    catch { $problem = $_.Exception.Message }
    finally { Pop-Location; $env:Path = $oldPath; $global:LASTEXITCODE = $oldCode }
    if (($ExpectedError -and $problem -notlike $ExpectedError) -or (!$ExpectedError -and $problem)) {
        throw "Publisher $Case (resume=$Resume): expected '$ExpectedError', got '$problem'."
    }
    if ($Resume -or $ExpectedError) {
        if ($fake.uploads -or [IO.File]::ReadAllText($latestPath) -cne 'unchanged') { throw "$Case modified latest.json." }
        if (($Resume -or $Case -in 'new-override','wrong-engine') -and $fake.writes) { throw "$Case wrote a release." }
    } elseif ($fake.uploads -ne 1) { throw "$Case did not publish exactly once." }
    if (!$ExpectedError -and (!$fake.gameReads -or !$fake.engineReads)) { throw "$Case skipped verification." }
    $script:checks++
}

function Expect-Failed($Dist, $MessagePattern, [switch]$Prepare) {
    $message = $null
    try { & $validator -Dist $Dist -Prepare:$Prepare }
    catch { $message = $_.Exception.Message }
    if (!$message -or $message -notlike $MessagePattern) {
        throw "Expected failure like '$MessagePattern', got '$message'."
    }
    if ($Prepare -and (Test-Path -LiteralPath (Join-Path $Dist 'verified.json'))) {
        throw 'A broken archive was marked as verified.'
    }
    $script:checks++
}

try {
    $good = New-Fixture 'complete'
    & $validator -Dist $good -Prepare
    & $validator -Dist $good
    $checks += 2

    $retained = New-Fixture 'earlier-engine' -Archive $engineName -Include 'engine/earlier.txt'
    & $validator -Dist $retained -Prepare
    foreach ($resume in $true, $false) {
        Test-Publisher 'match' -Resume:$resume
        Test-Publisher 'retained' -Resume:$resume -Reuse
        Test-Publisher 'wrong-game' '*SHA-256*' -Resume:$resume
        Test-Publisher 'wrong-full' '*SHA-256*' -Resume:$resume
        Test-Publisher 'missing' '*SHA-256*' -Resume:$resume
        Test-Publisher 'wrong-engine' '*SHA-256*' -Resume:$resume -Reuse
    }
    Test-Publisher 'new-override' '*new engine*' -Reuse
    Test-Publisher 'swapped' '*SHA-256*' -Reuse
    Test-Publisher 'wrong-url' '*game.url differs*' -Resume
    Test-Publisher 'duplicate' '*exactly one*'
    Test-Publisher 'wrong-size' '*wrong size*'
    Test-Publisher 'partial' '*incomplete*'
    Test-Publisher 'draft' '*published release*'
    Test-Publisher 'digest-array' '*SHA-256*'
    Test-Publisher 'wrong-new-engine' '*SHA-256*'
    Test-Publisher 'concurrent' '*engine.version differs*'

    # PowerShell's collection comparison must not let an empty array impersonate a saved hash.
    $retainedReceipt = Join-Path $retained 'verified.json'
    $invalid = Get-Content -Raw -LiteralPath $retainedReceipt | ConvertFrom-Json
    $invalid.$engineName = @()
    $invalid | ConvertTo-Json | Set-Content -LiteralPath $retainedReceipt -Encoding UTF8
    Test-Publisher 'malformed-retained' '*changed since packaging*' -Resume -Reuse

    # All five Java artifacts are required independently in full installers and game-only updates.
    $i = 0
    foreach ($name in $fullName, $gameName) {
        foreach ($file in @($bridge) + $forgePaths) {
            $i++
            $bad = New-Fixture "missing-$i" -Archive $name -Omit $file
            Expect-Failed $bad "$name missing $file*" -Prepare
        }
    }

    $one = $forgePaths[0]
    $empty = New-Fixture 'empty-forge' -Archive $gameName -Empty $one
    Expect-Failed $empty "$gameName *$one*" -Prepare
    $wrong = New-Fixture 'wrong-version' -Archive $fullName -Omit $one -Include 'engine/bridge/target/lib/forge-ai-0.0.0.jar'
    Expect-Failed $wrong "$fullName missing $one*" -Prepare

    # The engine archive intentionally need not include Forge JARs. The old hash check still rejects
    # an otherwise-valid game archive changed after -Prepare.
    $changedGame = [IO.Compression.ZipFile]::Open((Join-Path $good $gameName), [IO.Compression.ZipArchiveMode]::Update)
    try {
        $entry = $changedGame.CreateEntry('MTG Fabric/extra-fixture.txt')
        $writer = [IO.StreamWriter]::new($entry.Open())
        try { $writer.Write('changed since verification') } finally { $writer.Dispose() }
    } finally { $changedGame.Dispose() }
    Expect-Failed $good "$gameName changed since packaging*"

    Write-Host "Package validator: $checks checks passed (temporary fixtures only)."
} finally {
    # Only remove the fresh test directory directly under the system temporary folder.
    $resolved = (Resolve-Path -LiteralPath $work).Path
    if ([IO.Path]::GetDirectoryName($resolved) -eq $parent.TrimEnd([IO.Path]::DirectorySeparatorChar) -and
        [IO.Path]::GetFileName($resolved).StartsWith($prefix) -and
        -not ((Get-Item -LiteralPath $resolved).Attributes -band [IO.FileAttributes]::ReparsePoint)) {
        Remove-Item -LiteralPath $resolved -Force -Recurse
    }
}
