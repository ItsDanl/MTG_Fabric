# Run in PowerShell, no editor, game, network or package writes.
$ErrorActionPreference = 'Stop'
. "$PSScriptRoot\commander-release-plan.ps1"
$plan = Get-CommanderReleasePlan -LogDirectory (Join-Path $PSScriptRoot 'unused log folder')
$checks = 0
function Require([bool]$ok, [string]$message) {
    if (!$ok) { throw $message }
    $script:checks++
}
function Make-Results([string[]]$names, [int]$passed = 20, [int]$skipped = 0) {
    $xml = [xml]("<test-run result='Passed' passed='$passed' failed='0' skipped='$skipped' inconclusive='0'/>")
    foreach ($name in $names) {
        $node = $xml.CreateElement('test-case')
        $node.SetAttribute('fullname', $name)
        $node.SetAttribute('result', 'Passed')
        [void]$xml.DocumentElement.AppendChild($node)
    }
    return $xml
}
function Must-Reject([xml]$xml, [string]$name) {
    $caught = $false
    try { Assert-CommanderReleaseResults -Plan $plan -Results $xml } catch { $caught = $true }
    Require $caught "$name was incorrectly accepted"
}

$patterns = $plan.Filter.Split(';')
$expected = @($plan.Cases | Sort-Object -CaseSensitive -Unique)
Require ($expected.Count -eq 20 -and $patterns.Count -eq 20) 'Expected 20 exact named cases'
Require ($plan.ResultPath.EndsWith('PlayMode-CommanderLocal.xml') -and $plan.Options.Contains("""$($plan.ResultPath)""")) 'Unexpected output command'
Require (!$plan.Filter.Contains('"')) 'NUnit quotes would break the Windows command line'
foreach ($name in $expected) {
    Require (@($patterns | Where-Object { $name -cmatch $_ }).Count -eq 1) "Filter did not uniquely select $name"
}
$playMode = Join-Path (Split-Path -Parent $PSScriptRoot) 'unity/Assets/MTGFabric/Tests/PlayMode'
$methods = $expected | ForEach-Object { $_.Split('(')[0] } | Sort-Object -CaseSensitive -Unique
foreach ($name in $methods) {
    $parts = $name.Split('.')
    $fixture = $parts[-2]
    $method = $parts[-1]
    $source = Get-Content -LiteralPath (Join-Path $playMode "$fixture.cs") -Raw
    $signature = '(?m)^(?<attributes>(?:[ \t]*\[[^\r\n]+\][ \t]*\r?\n)+)[ \t]*public[ \t]+(?:void|IEnumerator)[ \t]+' + [regex]::Escape($method) + '\('
    $m = [regex]::Match($source, $signature)
    Require ($m.Success -and $m.Groups['attributes'].Value -notmatch '\b(Explicit|Ignore)\b') "Missing or excluded PlayMode method $name"
}
foreach ($name in @(
    'MTGFabric.Tests.VerticalSliceTest.TableLookScreenshots(1280,"26-four-player-inspector")',
    'MTGFabric.Tests.VerticalSliceTest.FourPlayerInspectorStaysOnScreen(1440)',
    'MTGFabric.Tests.VerticalSliceTest.FourPlayerCommanderLifecycleExtra',
    'MTGFabric.Tests.VerticalSliceTest.FeelTimings',
    'MTGFabric.Tests.VerticalSliceTest.DecisionGallery'
)) {
    Require (@($patterns | Where-Object { $name -cmatch $_ }).Count -eq 0) "Filter broadened to $name"
}
Assert-CommanderReleaseResults -Plan $plan -Results (Make-Results $expected)
$checks++
Must-Reject (Make-Results @($expected | Select-Object -First 4) 4) 'Stock smoke alone'
Must-Reject (Make-Results @($expected | Select-Object -First 19)) 'Omitted result with misleading count'
Must-Reject (Make-Results (@($expected | Select-Object -First 19) + $expected[0])) 'Repeated case'
Must-Reject (Make-Results (@($expected | Select-Object -First 19) + 'WrongFixture.Case')) 'Unexpected case'
Must-Reject (Make-Results $expected 20 1) 'Skipped result'
$wrong = Make-Results $expected
$wrong.SelectSingleNode('//test-case').SetAttribute('result', 'Skipped')
Must-Reject $wrong 'Skipped case with misleading summary'
Write-Host "Commander release plan: $checks checks passed (no Unity invocation)."
