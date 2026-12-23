# Builds a playable test copy that can sit beside the installed game: dist\MTG Fabric Test\MTG Fabric Test.exe
#   .\tools\test-copy.ps1 [-To <folder>]
# It has its own name, so its own settings, decks, saves and logs (see Engine/TestCopy.cs), and no version.json,
# so it never offers an update. For this PC only: use release.ps1 for anything you give to someone else.
param([string]$To, [string]$Unity = $env:MTGFABRIC_UNITY, [string]$Jdk = $env:JAVA_HOME)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$name = 'MTG Fabric Test'
if (!$To) { $To = "$root\dist\$name" }
if ((Test-Path -LiteralPath $To) -and !(Test-Path -LiteralPath "$To\$name.exe")) { throw "$To exists and is not a test copy." }
if (!$Unity) { $Unity = 'D:\Unity\6000.3.2f1\Editor\Unity.exe' }
if (!$Jdk -or !(Test-Path "$Jdk\bin\jlink.exe")) { $Jdk = Split-Path (Split-Path (Get-Command java.exe).Source) }
foreach ($need in $Unity, "$Jdk\bin\jlink.exe", "$root\bridge\target\mtg-bridge.jar", "$root\build\forge-gui\res") {
    if (!(Test-Path -LiteralPath $need)) { throw "Missing: $need" }
}

$project = "$root\unity\ProjectSettings\ProjectSettings.asset"
$before = [IO.File]::ReadAllBytes($project)
$utf8 = New-Object Text.UTF8Encoding($false)
$log = "$root\build\test-copy.log"
try {
    [IO.File]::WriteAllText($project, $utf8.GetString($before).Replace("productName: MTG Fabric`n", "productName: $name`n").Replace("productName: MTG Fabric`r`n", "productName: $name`r`n"), $utf8)
    if (![IO.File]::ReadAllText($project).Contains("productName: $name")) { throw 'Could not set the test name.' }
    $run = Start-Process -WindowStyle Hidden -PassThru -FilePath $Unity -ArgumentList "-batchmode -quit -projectPath ""$root\unity"" -executeMethod MTGFabric.EditorTools.BuildWindows.Run -logFile ""$log"""
    $run.WaitForExit()
    if ($run.ExitCode -ne 0) { throw "Unity build failed (exit $($run.ExitCode)). See $log" }
} finally { [IO.File]::WriteAllBytes($project, $before) }

function Mirror($from, $into, [string[]]$extra = @()) {
    robocopy $from $into /MIR /R:1 /W:1 /NFL /NDL /NJH /NJS /NP @extra | Out-Null
    if ($LASTEXITCODE -ge 8) { throw "Copy failed: $from" }
}
$engine = "$To\engine"
Mirror "$root\unity\Builds\$name" $To @('/XD', "${name}_BurstDebugInformation_DoNotShip", $engine, "$To\Sounds")
if (!(Test-Path "$engine\runtime")) {
    & "$Jdk\bin\jlink.exe" --add-modules 'java.se,jdk.unsupported,jdk.zipfs,jdk.charsets' --strip-debug --no-header-files --no-man-pages --output "$engine\runtime"
    if ($LASTEXITCODE -ne 0) { throw 'jlink failed.' }
}
Mirror "$root\bridge\target\lib" "$engine\bridge\target\lib"
Copy-Item "$root\bridge\target\mtg-bridge.jar" "$engine\bridge\target\"
Mirror "$root\bridge\test-decks" "$engine\bridge\test-decks" @('/XF', 'test-*')
Mirror "$root\build\forge-gui" "$engine\build\forge-gui"
Mirror "$root\content" "$engine\content" @('/XD', "$root\content\devtests")
Set-Content "$engine\package.txt" "Test copy of MTG Fabric, $(git -C $root rev-parse --short HEAD). The game uses this folder as its engine."
Write-Host "OK: $To\$name.exe"
