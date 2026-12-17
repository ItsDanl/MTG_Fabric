# Local by default. -Publish explicitly enables GitHub writes.
[CmdletBinding()]
param(
    [switch]$Publish,
    [switch]$Interactive,
    [ValidatePattern('^[0-9]{8}-[0-9]{6}-[0-9]+$')][string]$Resume,
    [string]$Unity = $env:MTGFABRIC_UNITY,
    [string]$PublishedEngineReceipt,
    [ValidateScript({ $_ -cmatch '\Ar[a-z0-9]{1,15}\z' })][string]$EngineRevision
)
$ErrorActionPreference = 'Stop'
if ($EngineRevision -and ($Resume -or $Interactive -or $PublishedEngineReceipt)) {
    throw '-EngineRevision requires a fresh non-interactive build and cannot use a retained engine receipt.'
}
$root = Split-Path -Parent $PSScriptRoot
Set-Location $root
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

function Invoke-UnityStep([string]$Name, [string]$Options) {
    Write-Host "Running $Name ... See $logs\$Name.log"
    $arguments = "-batchmode -projectPath ""$root\unity"" -logFile ""$logs\$Name.log"" $Options"
    $process = Start-Process -WindowStyle Hidden -FilePath $Unity -ArgumentList $arguments -PassThru
    if (!$process.WaitForExit(1200000)) { throw "$Name timed out. Check Unity PID $($process.Id) and $logs\$Name.log." }
    if ($process.ExitCode -ne 0) { throw "$Name failed ($($process.ExitCode)). Close Unity if open. See $logs\$Name.log" }
}

function Invoke-UnityTests([string]$Mode, [string]$Filter = '') {
    $xml = "$logs\$Mode.xml"
    Invoke-UnityStep $Mode "-runTests -testPlatform $Mode -testResults ""$xml"" $Filter"
    $result = ([xml](Get-Content -LiteralPath $xml -Raw)).'test-run'
    $minimum = if ($Mode -eq 'PlayMode') { 4 } else { 1 }
    if ($result.result -ne 'Passed' -or [int]$result.passed -lt $minimum) { throw "Check $xml" }
    Write-Host "$Mode passed ($($result.passed))"
}

New-Item -ItemType Directory -Force -Path "$root\build" | Out-Null
$lock = [IO.File]::Open("$root\build\release.lock",'OpenOrCreate','ReadWrite','None')
try {
    if ($Publish) {
        & gh auth status --active --hostname github.com
        if ($LASTEXITCODE) { throw 'Sign in with gh auth login first.' }
    }
    if (!$Resume) {
        $version = (Get-Content unity\ProjectSettings\ProjectVersion.txt -First 1).Split(' ')[-1]
        if (!$Unity) {
            $Unity = @("D:\Unity\$version\Editor\Unity.exe", "$env:ProgramFiles\Unity\Hub\Editor\$version\Editor\Unity.exe") |
                Where-Object { Test-Path -LiteralPath $_ } | Select-Object -First 1
        }
        if (!$Unity -or !(Test-Path -LiteralPath $Unity)) { throw "Set MTGFABRIC_UNITY to the Unity $version executable." }
        New-Item -ItemType Directory -Path $logs -Force | Out-Null
        $env:MTGFABRIC_SCREENSHOTS = ''
        & "$PSScriptRoot\build-bridge.ps1"
        Invoke-UnityTests EditMode
        Invoke-UnityTests PlayMode '-testFilter "SagittarsCanBlockTwice;FloatingManaAndIntruderAlarm;LongDecisionKeepsBothAnswersCompact;AttacksAndBlocksThroughTheUi"'
        Invoke-UnityStep Windows '-quit -executeMethod MTGFabric.EditorTools.BuildWindows.Run'
        if (!(Select-String -SimpleMatch '[MTG Fabric] Build Succeeded' -Path "$logs\Windows.log" -Quiet)) { throw 'No successful Windows build recorded.' }
        $packageArgs = @{ RunId = $run }
        if ($EngineRevision) { $packageArgs.EngineRevision = $EngineRevision }
        & "$PSScriptRoot\package-windows.ps1" @packageArgs
    }
    & "$PSScriptRoot\check-package.ps1" -Dist $dist -Prepare:(!$Resume)
    Write-Host "Verified release $run in $dist"
    Write-Host "To publish this exact package: .\tools\release.ps1 -Resume $run -Publish"
    if ($Interactive) {
        $Publish = (Read-Host 'Publish publicly to ItsDanl/MTG_Fabric on GitHub? Type YES to publish, or Enter to keep local') -eq 'YES'
    }
    if ($Publish) { & "$PSScriptRoot\publish-update.ps1" -Dist $dist -PublishedEngineReceipt $PublishedEngineReceipt }
    else { Write-Host 'Local only. No update was published.' }
} finally {
    $lock.Dispose()
}
