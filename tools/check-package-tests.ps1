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
$fixtureCommit = 'a' * 40
$fixtureTagObject = 'c' * 40
$gameVersion = '2026.12.31.235959'
$engineVersion = 'forge-fixture-java25.0.1'
$fullName = 'MTG-Fabric-2026-12-31.zip'
$gameName = "MTG-Fabric-game-$gameVersion.zip"
$engineName = "MTG-Fabric-engine-$engineVersion.zip"
$version = [ordered]@{ game = $gameVersion; engine = $engineVersion } | ConvertTo-Json -Compress
$forgePaths = @('ai', 'core', 'game', 'gui' | ForEach-Object { "engine/bridge/target/lib/forge-$_-$forgeVersion.jar" })
$bridge = 'engine/bridge/target/mtg-bridge.jar'
$noticeRoot = Join-Path (Split-Path -Parent $here) 'unity/Assets/MTGFabric/Resources'
$noticePaths = @{
    'LICENSES/Fonts.md' = 'Fonts/LICENSES.md'
    'LICENSES/Sounds.md' = 'Audio/LICENSES.md'
    'LICENSES/UI.md' = 'UI/LICENSES.md'
    'LICENSES/Mats.md' = 'Mats/LICENSES.md'
}
$sourcePaths = @('source/bridge/pom.xml', 'source/bridge/src/mtgbridge/human/HumanGameServer.java', 'source/patches/README.md',
    'source/patches/forge-0001-shared-turns-individual-life.patch', 'source/patches/forge-0002-max-life-loss-per-turn.patch',
    'source/patches/forge-0003-free-mulligan-commander.patch')
$licensePaths = @('LICENSES/NOTICE.txt', 'LICENSES/Forge-GPL-3.0.txt') + @($noticePaths.Keys) + $sourcePaths
$gamePaths = @('MTG Fabric.exe', 'MTG Fabric_Data/Managed/MTGFabric.Runtime.dll', $bridge, 'engine/package.txt') + $forgePaths + $licensePaths
$javaLicense = 'engine/runtime/legal/java.base/LICENSE'
$enginePaths = @('engine/runtime/bin/java.exe', $javaLicense, 'engine/build/forge-gui/res/cardsfolder/cardsfolder.zip', 'engine/runtime/release')
$checks = 0

function Write-Archive($Path, [string[]]$Entries, $EmptyEntry, $WrongNotice, $VersionJson = $version, [switch]$Repack, $OverrideName, $OverrideText) {
    $zip = [IO.Compression.ZipFile]::Open($Path, [IO.Compression.ZipArchiveMode]::Create)
    try {
        foreach ($entry in $Entries + 'version.json') {
            $level = if ($Repack) { [IO.Compression.CompressionLevel]::NoCompression } else { [IO.Compression.CompressionLevel]::Optimal }
            $member = $zip.CreateEntry("MTG Fabric/$entry", $level)
            if ($Repack) { $member.LastWriteTime = [DateTimeOffset]::Parse('2020-01-01T12:00:00Z') }
            if ($entry.EndsWith('/')) { continue }
            if ($entry -eq $EmptyEntry) { continue }
            if ($entry -ne $WrongNotice -and $noticePaths.ContainsKey($entry)) {
                $data = [IO.File]::ReadAllBytes((Join-Path $noticeRoot $noticePaths[$entry]))
                $stream = $member.Open()
                try { $stream.Write($data, 0, $data.Length) } finally { $stream.Dispose() }
                continue
            }
            $writer = [IO.StreamWriter]::new($member.Open())
            try {
                if ($entry -eq 'version.json') { $writer.Write($VersionJson) }
                elseif ($entry -ceq $OverrideName) { $writer.Write($OverrideText) }
                else { $writer.Write('fixture') }
            } finally { $writer.Dispose() }
        }
    } finally { $zip.Dispose() }
}

function New-Fixture($Case, $Archive, $Omit, $Empty, $Include, $WrongNotice) {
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
        Write-Archive (Join-Path $dist $name) $entries $(if ($name -eq $Archive) { $Empty }) $(if ($name -eq $Archive) { $WrongNotice })
    }
    $dist
}

# Exercise the real publisher with both CLI spellings intercepted in this scope.
# No gh process, network, account, real package, or deployment is involved.
function Test-Publisher($Case, $ExpectedError, [switch]$Resume, [switch]$Reuse, [switch]$ExistingGame, [switch]$ExistingEngine, $RetainedFolder = $retained) {
    $repoName = 'fixture/package'
    $download = "https://github.com/$repoName/releases/download"
    $publishedFull = "MTG-Fabric-full-$gameVersion.zip"
    $engineSource = if ($Reuse) { $RetainedFolder } else { $good }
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
        gameExists = $Resume -or $ExistingGame; engineExists = $Resume -or $Reuse -or $ExistingEngine
        gameCreates = 0; engineCreates = 0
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
        'missing-full' { $fake.game.assets = @($g) }
        'existing-conflict' { $g.digest = $bad }
        'draft' { $fake.game.draft = $true }
        'digest-array' { $g.digest = @($g.digest) }
        'wrong-new-engine' { $e.digest = $bad }
        'hashed-resume' {
            $fake.manifest.game.sha256 = $g.digest.Substring(7).ToUpperInvariant()
            $fake.manifest.engine.sha256 = $e.digest.Substring(7)
        }
        'wrong-hash-resume' {
            $fake.manifest.game.sha256 = $g.digest.Substring(7)
            $fake.manifest.engine.sha256 = $bad.Substring(7)
        }
        'partial-hashes' { $fake.manifest.game.sha256 = $g.digest.Substring(7) }
        'present-null-hash' { $fake.manifest.engine.sha256 = $null }
        'bad-hash-case-alias' { $fake.manifest.game.SHA256 = $g.digest.Substring(7) }
        { $_ -in 'racing-hashed-pair','hashes-vanish-during-resume' } {
            $fake.manifest.game.sha256 = $g.digest.Substring(7)
            $fake.manifest.engine.sha256 = $e.digest.Substring(7)
        }
    }

    # Send malformed versions as raw JSON, not dictionaries that erase
    # duplicate names or canonicalize case before the publisher sees them.
    function Mutate-ManifestText([string]$raw, [string]$mutation) {
        # Old-pointer mocks are compact; newly uploaded JSON uses either shell's
        # indent style. Mutating the field token itself avoids formatting assumptions.
        $gameField = '"game":'
        $engineField = '"engine":'
        $versionField = '"version":'
        switch ($mutation) {
            'duplicate-root' { return $raw.Replace($gameField, $gameField + '{},"game":') }
            'root-alias' { return $raw.Replace($gameField, $gameField + '{},"Game":') }
            'escaped-root-alias' { return $raw.Replace($engineField, '"\u0045ngine":') }
            'duplicate-part' { return $raw.Replace($versionField, $versionField + '"ignored","version":') }
            'part-alias' { return $raw.Replace($versionField, $versionField + '"ignored","Version":') }
            'duplicate-checksum' { return $raw.Replace('"sha256":', '"sha256":"ignored","sha256":') }
            'missing-size' { return $raw.Replace('"size":','"unsupported-size":') }
            'missing-url' { return $raw.Replace('"url":','"unsupported-url":') }
            'missing-sha' {
                $propertyStart = $raw.LastIndexOf('"sha256":', [StringComparison]::Ordinal)
                $comma = $raw.LastIndexOf(',', $propertyStart)
                $objectEnd = $raw.IndexOf('}', $propertyStart)
                return $raw.Remove($comma, $objectEnd - $comma)
            }
            'wrong-sha' { return $raw.Replace($fake.uploadedEngineHash,$bad.Substring(7)) }
            'legacy-format' { return ([char]0xFEFF + " `r`n" + $raw.Replace($gameField,'"\u0067ame":') + "`n") }
            'append-space' { return ($raw + ' ') }
            default { return $raw }
        }
    }
    function gh {
        $global:LASTEXITCODE = 0
        if ($args[0] -eq 'auth' -and $args[1] -eq 'status') { return }
        if ($args[0] -eq 'release' -and $args[1] -eq 'download' -and $args[2] -eq 'updates') {
            $fake.reads++
            if ($Case -eq 'source-live-concurrent' -and $fake.reads -eq 2) {
                $fake.manifest.game.version = $gameVersion
                $fake.manifest.engine.version = $engineVersion
                $fake.manifest.game.sha256 = $g.digest.Substring(7)
                $fake.manifest.engine.sha256 = $e.digest.Substring(7)
            }
            if ($Case -eq 'concurrent' -and $fake.reads -eq 2) { $fake.manifest.engine.version = 'forge-other-java17' }
            if ($Case -in 'racing-hashed-pair','hashes-vanish-during-resume' -and $fake.reads -eq 2) { $fake.manifest.engine.Remove('sha256'); $fake.manifest.game.Remove('sha256') }
            $destination = Join-Path $good 'published.json'
            if ($args -notcontains $destination) { throw 'Unexpected manifest destination.' }
            if ($fake.rawUploaded) {
                $raw = $fake.rawUploaded
                $mutation = if ($Case -eq 'wrong-checksum-readback') { 'wrong-sha' }
                    elseif ($Case -eq 'missing-checksum-readback') { 'missing-sha' }
                    elseif ($Case -like 'readback-*') { $Case.Substring(9) } else { '' }
            } else {
                $raw = $fake.manifest | ConvertTo-Json -Compress
                $mutation = if ($Case -like 'legacy-*') { $Case.Substring(7) } else { '' }
            }
            $sent = Mutate-ManifestText $raw $mutation
            if ($mutation -and $sent -ceq $raw) { throw "Fixture mutation did not alter input: $mutation." }
            [IO.File]::WriteAllText($destination, $sent, [Text.UTF8Encoding]::new($false))
            return
        }
        if ($args[0] -eq 'api' -and $args[2] -eq 'github.com') {
            if ($args[3] -ceq "repos/$repoName/git/ref/tags/game-$gameVersion") {
                if ($Case -eq 'source-missing') { $global:LASTEXITCODE = 1; return }
                if ($Case -eq 'source-annotated') {
                    return @{ ref = "refs/tags/game-$gameVersion"; object = @{ type = 'tag'; sha = $fixtureTagObject } } | ConvertTo-Json
                }
                $ref = if ($Case -eq 'source-default') { 'refs/heads/main' } else { "refs/tags/game-$gameVersion" }
                $commit = if ($Case -eq 'source-wrong' -or ($Case -eq 'source-race' -and $fake.writes) -or
                    ($Case -in 'source-live-relabel','source-live-concurrent' -and $fake.reads -ge 2)) { 'b' * 40 } else { $fixtureCommit }
                return @{ ref = $ref; object = @{ type = 'commit'; sha = $commit } } | ConvertTo-Json
            }
            if ($args[3] -ceq "repos/$repoName/git/tags/$fixtureTagObject" -and $Case -eq 'source-annotated') {
                return @{ sha = $fixtureTagObject; object = @{ type = 'commit'; sha = $fixtureCommit } } | ConvertTo-Json
            }
        }
        if ($args[0] -eq 'api' -and $args[2] -eq 'github.com' -and $args[3] -eq '--include') {
            $record = $null
            if ($args[4] -ceq "repos/$repoName/releases/tags/game-$gameVersion") {
                $fake.gameReads++
                if ($Case -eq 'unauthorized') { $global:LASTEXITCODE = 1; return "HTTP/2.0 403 Forbidden`n`n{}" }
                if ($fake.gameExists) { $record = $fake.game }
            } elseif ($args[4] -ceq "repos/$repoName/releases/tags/engine-$engineVersion") {
                $fake.engineReads++
                if ($Case -eq 'swapped' -and $fake.engineReads -gt 1) { $fake.engine.assets[0].digest = $bad }
                if ($fake.engineExists) { $record = $fake.engine }
            } else { throw 'Unexpected repository or release tag.' }
            if (!$record) {
                $global:LASTEXITCODE = 1
                return @('HTTP/2.0 404 Not Found', 'Content-Type: application/json', '', '{}')
            }
            return @('HTTP/2.0 200 OK', 'Content-Type: application/json', '', ($record | ConvertTo-Json -Depth 5))
        }

        throw 'Unexpected simulated gh call.'
    }

    function gh.exe {
        $global:LASTEXITCODE = 0
        $fake.writes++
        if ($args[0] -eq 'release' -and $args[1] -eq 'create') {
            if ($args -contains '--clobber') { throw 'Immutable artifact clobber.' }
            if ($args[2] -ceq "game-$gameVersion") {
                if ($args -notcontains '--verify-tag') { throw 'Game creation must not invent a tag.' }
                $fake.gameCreates++
                if ($fake.gameExists) { throw 'Attempted to replace an existing game release.' }
                $fake.gameExists = $true
                if ($Case -eq 'create-race') { $global:LASTEXITCODE = 1 }
                return
            }
            if ($args[2] -ceq "engine-$engineVersion") {
                $fake.engineCreates++
                if ($fake.engineExists) { throw 'Attempted to replace an existing engine release.' }
                $fake.engineExists = $true
                return
            }
        }
        if ($args[0] -eq 'release' -and $args[1] -eq 'upload' -and $args[2] -eq 'updates') {
            $fake.uploads++
            if (!$fake.gameReads -or !$fake.engineReads) { throw 'Premature manifest upload.' }
            $uploadedBytes = [IO.File]::ReadAllBytes($args[3])
            if (!$uploadedBytes.Length -or $uploadedBytes[0] -ne [byte][char]'{') { throw 'Expected a BOM-free UTF-8 manifest upload.' }
            $fake.rawUploaded = [Text.UTF8Encoding]::new($false, $true).GetString($uploadedBytes)
            $fake.manifest = $fake.rawUploaded | ConvertFrom-Json
            $fake.uploadedGameHash = $fake.manifest.game.sha256
            $fake.uploadedEngineHash = $fake.manifest.engine.sha256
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
    if ($Reuse) { $options.PublishedEngineReceipt = Join-Path $RetainedFolder 'verified.json' }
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
    $expectReadbackFailure = $Case -in 'wrong-checksum-readback','missing-checksum-readback' -or $Case -like 'readback-*'
    if ($Resume -or ($ExpectedError -and !$expectReadbackFailure)) {
        if ($fake.uploads -or [IO.File]::ReadAllText($latestPath) -cne 'unchanged') { throw "$Case modified latest.json." }
        if (($Resume -or $Case -in 'new-override','wrong-engine') -and $fake.writes) { throw "$Case wrote a release." }
    } else {
        if ($fake.uploads -ne 1) { throw "$Case did not publish exactly once." }
        if ($fake.uploadedGameHash -cne $g.digest.Substring(7) -or $fake.uploadedEngineHash -cne $e.digest.Substring(7)) {
            throw "$Case did not publish the exact measured game/engine hashes."
        }
    }
    if ($ExistingGame -and $fake.gameCreates) { throw "$Case wrote an immutable game release." }
    if ($ExistingEngine -and $fake.engineCreates) { throw "$Case wrote an immutable engine release." }
    if (($Case -in 'existing-conflict','missing-full','unauthorized','source-missing','source-default','source-wrong','source-live-relabel','source-live-concurrent' -or $Case -like 'payload-*') -and $fake.writes) { throw "$Case wrote before preflight." }
    if ($Case -eq 'create-race' -and ($fake.gameCreates -ne 1 -or $fake.engineCreates -ne 0 -or $fake.writes -ne 1)) {
        throw 'Creation race did not fail without mutating existing assets.'
    }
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
    & $validator -Dist $good -Prepare -SourceCommit $fixtureCommit
    & $validator -Dist $good
    $checks += 2

    function New-EngineFixture($Case, [string[]]$Entries, $VersionJson, $OverrideName, $OverrideText) {
        $folder = Join-Path $work $Case
        [void][IO.Directory]::CreateDirectory($folder)
        $archive = Join-Path $folder $engineName
        Write-Archive $archive $Entries -VersionJson $VersionJson -Repack -OverrideName $OverrideName -OverrideText $OverrideText
        @{ $engineName = (Get-FileHash -Algorithm SHA256 -LiteralPath $archive).Hash } |
            ConvertTo-Json | Set-Content -LiteralPath (Join-Path $folder 'verified.json') -Encoding UTF8
        $folder
    }
    $priorVersion = [ordered]@{ engine = $engineVersion; game = '2026.12.30.235959' } | ConvertTo-Json
    # Different member order, timestamp, compression, directory records and historical game version.
    $repackedEntries = @('engine/', 'engine/runtime/') + @($enginePaths | Sort-Object -Descending)
    $retained = New-EngineFixture 'earlier-engine' $repackedEntries $priorVersion
    $retainedHash = (Get-FileHash -Algorithm SHA256 -LiteralPath (Join-Path $retained $engineName)).Hash
    if ($retainedHash -ceq (Get-FileHash -Algorithm SHA256 -LiteralPath (Join-Path $good $engineName)).Hash) {
        throw 'Expected genuinely repacked engine bytes.'
    }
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
    Test-Publisher 'hashed-resume' -Resume
    Test-Publisher 'hashes-vanish-during-resume' '*checksum presence differs*' -Resume
    Test-Publisher 'wrong-hash-resume' '*engine.sha256 differs*' -Resume
    Test-Publisher 'partial-hashes' '*both update checksums or neither*' -Resume
    Test-Publisher 'present-null-hash' '*Invalid live manifest field: engine.sha256*' -Resume
    Test-Publisher 'bad-hash-case-alias' '*noncanonical live manifest key: game.SHA256*' -Resume
    Test-Publisher 'racing-hashed-pair' '*checksum presence differs*' -ExistingGame -ExistingEngine
    Test-Publisher 'wrong-checksum-readback' '*differs from the exact uploaded bytes*'
    Test-Publisher 'missing-checksum-readback' '*differs from the exact uploaded bytes*'
    Test-Publisher 'legacy-legacy-format' -Resume
    Test-Publisher 'legacy-duplicate-root' '*Duplicate live manifest key: root.game*' -Resume
    Test-Publisher 'legacy-root-alias' '*noncanonical live manifest key: root.Game*' -Resume
    Test-Publisher 'legacy-escaped-root-alias' '*noncanonical live manifest key: root.Engine*' -Resume
    Test-Publisher 'legacy-duplicate-part' '*Duplicate live manifest key: *.version*' -Resume
    Test-Publisher 'legacy-part-alias' '*noncanonical live manifest key: *.Version*' -Resume
    Test-Publisher 'legacy-missing-url' '*noncanonical live manifest key: *.unsupported-url*' -Resume
    Test-Publisher 'legacy-missing-size' '*noncanonical live manifest key: *.unsupported-size*' -Resume
    Test-Publisher 'readback-duplicate-root' '*differs from the exact uploaded bytes*'
    Test-Publisher 'readback-root-alias' '*differs from the exact uploaded bytes*'
    Test-Publisher 'readback-duplicate-part' '*differs from the exact uploaded bytes*'
    Test-Publisher 'readback-part-alias' '*differs from the exact uploaded bytes*'
    Test-Publisher 'readback-duplicate-checksum' '*differs from the exact uploaded bytes*'
    Test-Publisher 'readback-missing-url' '*differs from the exact uploaded bytes*'
    Test-Publisher 'readback-append-space' '*differs from the exact uploaded bytes*'

    # Existing exact assets are reused, and one of two simultaneous creation
    # attempts may lose without re-uploading or advancing the mutable pointer.
    Test-Publisher 'source-missing' '*Cannot verify remote source tag*'
    Test-Publisher 'source-default' '*Unexpected remote source ref*'
    Test-Publisher 'source-wrong' '*does not match the verified build commit*'
    Test-Publisher 'source-annotated'
    Test-Publisher 'source-race' '*does not match the verified build commit*'
    Test-Publisher 'source-live-relabel' '*does not match the verified build commit*' -Resume
    Test-Publisher 'source-live-concurrent' '*does not match the verified build commit*' -ExistingGame -ExistingEngine
    Test-Publisher 'existing-match' -ExistingGame -ExistingEngine
    Test-Publisher 'existing-conflict' '*SHA-256*' -ExistingGame -ExistingEngine
    Test-Publisher 'missing-full' '*exactly one*' -ExistingGame -ExistingEngine
    Test-Publisher 'create-race' '*existing assets were not replaced*'
    Test-Publisher 'unauthorized' '*Could not verify*'

    # Compatibility: a retained directory can carry just its original engine ZIP
    # and verified.json. The full validator rejects it; the publisher still checks the engine.
    Expect-Failed $retained '*version.json*'
    Test-Publisher 'earlier-engine-only' -Reuse -ExistingGame -ExistingEngine
    $legacy = New-EngineFixture 'minute-engine' $enginePaths ($priorVersion.Replace('235959','0047'))
    Test-Publisher 'minute-engine' -Reuse -RetainedFolder $legacy
    $invalidTime = New-EngineFixture 'bad-minute-engine' $enginePaths ($priorVersion.Replace('235959','2460'))
    Test-Publisher 'bad-minute-engine' '*version mismatch*' -Reuse -RetainedFolder $invalidTime

    $missingPayload = @($enginePaths | Where-Object { $_ -cne 'engine/runtime/release' })
    $casePayload = @($enginePaths | ForEach-Object { $_ -creplace '/release\z','/Release' })
    $payloadCases = [ordered]@{
        'payload-added' = New-EngineFixture 'extra-member' ($enginePaths + 'engine/runtime/extra.txt') $priorVersion
        'payload-missing' = New-EngineFixture 'missing-member' $missingPayload $priorVersion
        'payload-size-twin' = New-EngineFixture 'equal-size-content' $enginePaths $priorVersion 'engine/runtime/release' 'changed'
        'payload-case' = New-EngineFixture 'case-path' $casePayload $priorVersion
    }
    foreach ($case in $payloadCases.Keys) {
        Test-Publisher $case '*distinct engine version*' -Reuse -RetainedFolder $payloadCases[$case]
    }
    $unexpectedMeta = [ordered]@{ engine = $engineVersion; game = '2026.12.30.235959'; extra = 'not ignored' } | ConvertTo-Json
    $metaFolder = New-EngineFixture 'unexpected-metadata' $enginePaths $unexpectedMeta
    Test-Publisher 'payload-version' '*version mismatch*' -Reuse -RetainedFolder $metaFolder

    # PowerShell's collection comparison must not let an empty array impersonate a saved hash.
    $retainedReceipt = Join-Path $retained 'verified.json'
    $invalid = Get-Content -Raw -LiteralPath $retainedReceipt | ConvertFrom-Json
    $invalid.$engineName = @()
    $invalid | ConvertTo-Json | Set-Content -LiteralPath $retainedReceipt -Encoding UTF8
    Test-Publisher 'malformed-retained' '*valid SHA-256*' -Resume -Reuse

    # Compute synthetic receipts from scratch to prove that matching hashes alone
    # cannot bypass retained-engine structure checks. Production never prepares them.
    $cases = [ordered]@{
        'missing-legal' = @($enginePaths | Where-Object { $_ -notlike '*/LICENSE' })
        'outside' = $enginePaths + 'engine/content/devtests/hidden.txt'
        'traversal' = $enginePaths + 'engine/runtime/../escape.txt'
        'device-name' = $enginePaths + 'engine/runtime/CON.txt'
        'duplicate-path' = $enginePaths + 'engine/runtime/BIN/JAVA.EXE'
        'file-directory-collision' = $enginePaths + 'engine/runtime/bin'
    }
    $messages = @{
        'missing-legal' = '*missing or empty*'
        'outside' = '*outside*'
        'traversal' = '*Unsafe Windows path*'
        'device-name' = '*Unsafe Windows path*'
        'duplicate-path' = '*Duplicate Windows path*'
        'file-directory-collision' = '*File/directory collision*'
    }
    foreach ($case in $cases.Keys) {
        $folder = Join-Path $work $case
        [void][IO.Directory]::CreateDirectory($folder)
        $archive = Join-Path $folder $engineName
        Write-Archive $archive $cases[$case]
        $syntheticReceipt = Join-Path $folder 'verified.json'
        @{ $engineName = (Get-FileHash -Algorithm SHA256 -LiteralPath $archive).Hash } |
            ConvertTo-Json | Set-Content -LiteralPath $syntheticReceipt -Encoding UTF8
        $problem = $null
        try { & "$here\check-retained-engine.ps1" -Receipt $syntheticReceipt -EngineVersion $engineVersion | Out-Null }
        catch { $problem = $_.Exception.Message }
        if (!$problem -or $problem -notlike $messages[$case]) { throw "Retained $case unexpectedly passed or failed at '$problem'." }
        $checks++
    }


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

    # Every Forge-bearing artifact carries source and notices. Java's own legal text travels with Java.
    $i = 0
    foreach ($name in $fullName, $gameName) {
        foreach ($file in $licensePaths) {
            $i++
            $bad = New-Fixture "missing-notice-$i" -Archive $name -Omit $file
            Expect-Failed $bad "$name missing $file*" -Prepare
        }
    }
    foreach ($name in $fullName, $engineName) {
        $i++
        $bad = New-Fixture "missing-legal-$i" -Archive $name -Omit $javaLicense
        Expect-Failed $bad "$name missing $javaLicense*" -Prepare
    }
    $empty = New-Fixture 'empty-ui-notice' -Archive $fullName -Empty 'LICENSES/UI.md'
    Expect-Failed $empty "$fullName has empty LICENSES/UI.md*" -Prepare
    $changed = New-Fixture 'changed-mats-notice' -Archive $gameName -WrongNotice 'LICENSES/Mats.md'
    Expect-Failed $changed "$gameName does not match repository notice LICENSES/Mats.md*" -Prepare
    $sounds = New-Fixture 'local-sounds' -Archive $gameName -Include 'sOuNdS\fixture.wav'
    Expect-Failed $sounds "$gameName contains excluded folder Sounds*" -Prepare
    $qa = New-Fixture 'local-qa' -Archive $fullName -Include 'engine/content/DEVTESTS/saved/fixture.txt'
    Expect-Failed $qa "$fullName contains excluded folder engine/content/devtests*" -Prepare

    # Distinct ZIP spellings can refer to the same Windows destination. Reject ambiguity before a receipt.
    $duplicate = New-Fixture 'duplicate-notice' -Archive $fullName -Include 'LICENSES/UI.md'
    Expect-Failed $duplicate "$fullName contains duplicate Windows member names*" -Prepare
    $duplicateCase = New-Fixture 'duplicate-notice-case' -Archive $gameName -Include 'licenses/MATS.md'
    Expect-Failed $duplicateCase "$gameName contains duplicate Windows member names*" -Prepare
    $duplicateSeparator = New-Fixture 'duplicate-notice-separator' -Archive $fullName -Include 'LICENSES\Fonts.md'
    Expect-Failed $duplicateSeparator "$fullName contains duplicate Windows member names*" -Prepare
    $noncanonical = New-Fixture 'noncanonical-source' -Archive $gameName -Omit 'source/bridge/pom.xml' -Include 'source/bridge/POM.XML'
    Expect-Failed $noncanonical "$gameName uses noncanonical spelling for source/bridge/pom.xml*" -Prepare
    $noncanonicalDirectory = New-Fixture 'noncanonical-directory' -Archive $gameName -Omit 'engine/package.txt' -Include 'engine/package.txt/'
    Expect-Failed $noncanonicalDirectory "$gameName uses noncanonical spelling for engine/package.txt*" -Prepare
    $javaAlias = New-Fixture 'unintended-java' -Archive $gameName -Include 'engine/RUNTIME/bin/JAVA.EXE'
    Expect-Failed $javaAlias 'Game download unexpectedly contains the Java runtime*' -Prepare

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
