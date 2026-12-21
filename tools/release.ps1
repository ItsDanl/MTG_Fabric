# Local by default. -Publish explicitly enables GitHub writes.
[CmdletBinding()]
param(
    [switch]$Publish,
    [switch]$Interactive,
    [ValidatePattern('^[0-9]{8}-[0-9]{6}-[0-9]+$')][string]$Resume,
    [string]$Unity = $env:MTGFABRIC_UNITY,
    [string]$PublishedEngineReceipt,
    [string]$PreparedBridgeReceipt,
    [ValidatePattern('^[A-Fa-f0-9]{64}$')][string]$PreparedBridgeReceiptSha256,
    [switch]$CommanderLocal,
    [ValidateScript({ $_ -cmatch '\Ar[a-z0-9]{1,15}\z' })][string]$EngineRevision
)
$ErrorActionPreference = 'Stop'
if ($EngineRevision -and ($Resume -or $Interactive -or $PublishedEngineReceipt)) {
    throw '-EngineRevision requires a fresh non-interactive build and cannot use a retained engine receipt.'
}
$root = Split-Path -Parent $PSScriptRoot
Set-Location $root
if ($CommanderLocal) {
    if ($Publish -or $Interactive -or $Resume -or $PublishedEngineReceipt) {
        throw '-CommanderLocal is a fresh local build only. Publication requires separate multiplayer and release verification.'
    }
    Write-Warning 'Use an authorized disposable graphical Windows profile. This preset does not isolate the processes or verify online multiplayer.'
}
$prepared = $PSBoundParameters.ContainsKey('PreparedBridgeReceipt') -or
    $PSBoundParameters.ContainsKey('PreparedBridgeReceiptSha256')
if ($prepared -and (!$CommanderLocal -or !$PreparedBridgeReceipt -or !$PreparedBridgeReceiptSha256)) {
    throw 'Prepared bridge verification requires -CommanderLocal, an external receipt and its independently supplied SHA-256.'
}
if ($Interactive -and !$Resume -and (Test-Path 'dist\releases')) {
    $recent = Get-ChildItem -LiteralPath 'dist\releases' -Directory |
        Where-Object { $_.Name -match '^\d{8}-\d{6}-\d+$' -and (Test-Path -LiteralPath "$($_.FullName)\verified.json") } |
        Sort-Object Name -Descending | Select-Object -First 1
    if ($recent) {
        Write-Host "Last verified package: $($recent.Name). Reusing it excludes later edits."
        $choice = Read-Host 'Press Enter to build fresh, or type R to reuse that package'
        if ($choice -eq 'R') { $Resume = $recent.Name }
        elseif ($choice) { throw 'Cancelled. Use Enter or R.' }
    }
}
$run = if ($Resume) { $Resume } else { [DateTime]::UtcNow.ToString('yyyyMMdd-HHmmss') + "-$PID" }
$dist = Join-Path $root "dist\releases\$run"
$logs = Join-Path $root "build\release\$run"

# A local dirty build still works, but cannot produce a publishable source pin.
function Read-CleanSourceCommit {
    if (!(Get-Command git -ErrorAction SilentlyContinue)) { return }
    $commit = @(git rev-parse --verify HEAD 2>$null)
    if ($LASTEXITCODE -ne 0 -or $commit.Count -ne 1 -or $commit[0] -cnotmatch '^[a-f0-9]{40}$') { return }
    $changes = @(git status --porcelain=v1 --untracked-files=normal)
    if ($LASTEXITCODE -ne 0 -or $changes.Count) { return }
    return $commit[0]
}

function Invoke-UnityStep([string]$Name, [string]$Options, [switch]$Windowed) {
    Write-Host "Running $Name ... See $logs\$Name.log"
    $arguments = "-projectPath ""$root\unity"" -logFile ""$logs\$Name.log"" $Options"
    if (!$Windowed) { $arguments = "-batchmode $arguments" }
    $style = if ($Windowed) { 'Normal' } else { 'Hidden' }
    $timeoutMs = if ($Windowed) { 1800000 } else { 1200000 }
    $process = Start-Process -WindowStyle $style -FilePath $Unity -ArgumentList $arguments -PassThru
    if (!$process.WaitForExit($timeoutMs)) { throw "$Name timed out. Check Unity PID $($process.Id) and $logs\$Name.log." }
    if ($process.ExitCode -ne 0) { throw "$Name failed ($($process.ExitCode)). Close Unity if open. See $logs\$Name.log" }
}

function Invoke-UnityTests([string]$Mode, [string]$Filter = '') {
    $xml = "$logs\$Mode.xml"
    # PlayMode tests play real games: silence Unity for them only. The file is restored before the Windows build.
    $audio = "$root\unity\ProjectSettings\AudioManager.asset"
    $sound = [IO.File]::ReadAllBytes($audio)
    try {
        if ($Mode -eq 'PlayMode') {
            [IO.File]::WriteAllText($audio, [Text.Encoding]::UTF8.GetString($sound).Replace('m_DisableAudio: 0', 'm_DisableAudio: 1'))
        }
        Invoke-UnityStep $Mode "-runTests -testPlatform $Mode -testResults ""$xml"" $Filter"
    } finally { if ($Mode -eq 'PlayMode') { [IO.File]::WriteAllBytes($audio, $sound) } }
    $result = ([xml](Get-Content -LiteralPath $xml -Raw)).'test-run'
    $minimum = if ($Mode -eq 'PlayMode') { 4 } else { 1 }
    if ($result.result -ne 'Passed' -or [int]$result.passed -lt $minimum) { throw "Check $xml" }
    Write-Host "$Mode passed ($($result.passed))"
}

New-Item -ItemType Directory -Force -Path "$root\build" | Out-Null
$lock = [IO.File]::Open("$root\build\release.lock",'OpenOrCreate','ReadWrite','None')
$priorArt = [Environment]::GetEnvironmentVariable('MTGFABRIC_QA_CACHE_ONLY_ART', 'Process')
try {
    if ($CommanderLocal) { $env:MTGFABRIC_QA_CACHE_ONLY_ART = '1' }
    if ($prepared) {
        . "$PSScriptRoot\check-prepared-bridge.ps1"
        $bridgeArgs = @($root, $PreparedBridgeReceipt, $PreparedBridgeReceiptSha256,
            '33e7e7a2d10366549f6831517b05c3be9d0c912d', 'b171c43485e07cc0153585ef4a66e63555d120a2',
            '12ADF9CC70AA8FB58174C7EB662A4C5F73BA8D02A379DD92CB43A7BB8B363864',
            '1AE0BDA22CBA5E64D551DCE95BF119BB8F22435C5958974253CA568980CBDE1E')
        Assert-PreparedBridge @bridgeArgs
        Write-Host 'Verified local prepared bridge: Maven skipped; Unity QA, build and package verification are unchanged.'
    }
    if ($Publish) {
        & gh auth status --active --hostname github.com
        if ($LASTEXITCODE) { throw 'Sign in with gh auth login first.' }
    }
    if (!$Resume) {
        $sourceCommit = Read-CleanSourceCommit
        $version = (Get-Content unity\ProjectSettings\ProjectVersion.txt -First 1).Split(' ')[-1]
        if (!$Unity) {
            $Unity = @("D:\Unity\$version\Editor\Unity.exe", "$env:ProgramFiles\Unity\Hub\Editor\$version\Editor\Unity.exe") |
                Where-Object { Test-Path -LiteralPath $_ } | Select-Object -First 1
        }
        if (!$Unity -or !(Test-Path -LiteralPath $Unity)) { throw "Set MTGFABRIC_UNITY to the Unity $version executable." }
        New-Item -ItemType Directory -Path $logs -Force | Out-Null
        $env:MTGFABRIC_SCREENSHOTS = ''
        if (!$prepared) { & "$PSScriptRoot\build-bridge.ps1" }
        Invoke-UnityTests EditMode
        if ($CommanderLocal) {
            . "$PSScriptRoot\commander-release-plan.ps1"
            $plan = Get-CommanderReleasePlan -LogDirectory $logs
            Write-Host 'Commander local PlayMode uses a graphical editor. It is not an isolation or four-human check.'
            if (Test-Path -LiteralPath $plan.ResultPath) { throw 'Commander local PlayMode results already exist.' }
            Invoke-UnityStep $plan.Step $plan.Options -Windowed
            Assert-CommanderReleaseResults -Plan $plan -Results ([xml](Get-Content -LiteralPath $plan.ResultPath -Raw))
            Write-Host "Commander local PlayMode passed ($($plan.Cases.Count); four seats are one local player plus three bots)."
        } else {
            Invoke-UnityTests PlayMode '-testFilter "SagittarsCanBlockTwice;FloatingManaAndIntruderAlarm;LongDecisionKeepsBothAnswersCompact;AttacksAndBlocksThroughTheUi"'
        }
        Invoke-UnityStep Windows '-quit -executeMethod MTGFabric.EditorTools.BuildWindows.Run'
        if (!(Select-String -SimpleMatch '[MTG Fabric] Build Succeeded' -Path "$logs\Windows.log" -Quiet)) { throw 'No successful Windows build recorded.' }
        $packageArgs = @{ RunId = $run }
        if ($EngineRevision) { $packageArgs.EngineRevision = $EngineRevision }
        & "$PSScriptRoot\package-windows.ps1" @packageArgs
    }
    $receiptArgs = @{ Dist = $dist; Prepare = !$Resume }
    if (!$Resume -and $sourceCommit -and (Read-CleanSourceCommit) -ceq $sourceCommit) {
        $receiptArgs.SourceCommit = $sourceCommit
    }
    & "$PSScriptRoot\check-package.ps1" @receiptArgs
    if ($CommanderLocal) {
        Write-Host 'Local candidate built and checked; no release acceptance or authorization.'
        Write-Host "Local candidate $run in $dist"
        Write-Host 'Release still requires four-human Commander acceptance, native visual review, package and update verification, and separate authorization.'
    } else {
        Write-Host "Verified release $run in $dist"
        Write-Host "To publish this exact package: .\tools\release.ps1 -Resume $run -Publish"
    }
    if ($Interactive) {
        $Publish = (Read-Host 'Publish publicly to ItsDanl/MTG_Fabric on GitHub? Type YES to publish, or Enter to keep local') -eq 'YES'
    }
    if ($Publish) { & "$PSScriptRoot\publish-update.ps1" -Dist $dist -PublishedEngineReceipt $PublishedEngineReceipt }
    else { Write-Host 'Local only. No update was published.' }
} finally {
    try { if ($CommanderLocal) { [Environment]::SetEnvironmentVariable('MTGFABRIC_QA_CACHE_ONLY_ART', $priorArt, 'Process') } }
    finally { $lock.Dispose() }
}
