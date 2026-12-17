# Validate identity, entry-point bindings and pure guards. This never packages or publishes.
$ErrorActionPreference = 'Stop'
. "$PSScriptRoot\package-identity.ps1"
$checks = 0
function Require([bool]$ok, [string]$message) {
    if (!$ok) { throw $message }
    $script:checks++
}
function Must-Reject([scriptblock]$action, [string]$message) {
    $caught = $false
    try { & $action | Out-Null } catch { $caught = $true }
    Require $caught $message
}
function Read-Parser([string]$name) {
    $tokens = $null; $errors = $null
    $tree = [System.Management.Automation.Language.Parser]::ParseFile((Join-Path $PSScriptRoot $name), [ref]$tokens, [ref]$errors)
    if ($errors.Count) { throw "Could not parse $name" }
    return $tree
}
function Safe-BindingProbe($tree, [string]$prefix) {
    # Reuse the actual parameter declaration and a throw-only early guard.
    # Nothing after the guard, including external commands, is ever invoked.
    $guards = @($tree.EndBlock.Statements | Where-Object { $_.Extent.Text.StartsWith($prefix, [StringComparison]::Ordinal) })
    if ($guards.Count -ne 1 -or $guards[0] -isnot [System.Management.Automation.Language.IfStatementAst] -or
        $guards[0].Find({ param($node) $node -is [System.Management.Automation.Language.CommandAst] }, $true)) {
        throw 'Expected a single pure guard.'
    }
    return [scriptblock]::Create(($tree.ParamBlock.Extent.Text, $guards[0].Extent.Text, '$EngineRevision' -join [Environment]::NewLine))
}

$identityArgs = @{
    Date = '2026-12-17'
    GameVersion = '2026.12.17.011234'
    ForgeCommit = '24b9d9660371331996bd8e8b897072e05f9962cc'
    JavaVersion = '25.0.1'
}
$plain = Get-FabricPackageIdentity @identityArgs
$fresh = Get-FabricPackageIdentity @identityArgs -EngineRevision 'r20261217a'
Require ($plain.Version.engine -ceq 'forge-24b9d96-java25.0.1') 'Default engine ID changed'
Require ($fresh.Version.engine -ceq 'forge-24b9d96-r20261217a-java25.0.1') 'Incorrect revised engine ID'
Require ($fresh.Version.game -ceq $plain.Version.game) 'Engine revision must not change game version'
Require ($plain.FullArchive -ceq $fresh.FullArchive -and $fresh.FullArchive -ceq 'MTG-Fabric-2026-12-17.zip') 'Full archive naming changed'
Require ($plain.GameArchive -ceq $fresh.GameArchive -and $fresh.GameArchive -ceq 'MTG-Fabric-game-2026.12.17.011234.zip') 'Game archive naming changed'
Require ($fresh.EngineArchive -ceq "MTG-Fabric-engine-$($fresh.Version.engine).zip") 'Revised engine archive drifted'
Require ($plain.EngineArchive -ceq "MTG-Fabric-engine-$($plain.Version.engine).zip") 'Default engine archive drifted'
$preview = $identityArgs.Clone()
$preview.JavaVersion = '26-ea+9'
Require ((Get-FabricPackageIdentity @preview -EngineRevision 'r2').Version.engine -ceq 'forge-24b9d96-r2-java26-ea+9') 'Real Java build identifier was lost'
$roundTrip = $fresh.Version | ConvertTo-Json | ConvertFrom-Json
Require ($roundTrip.game -ceq $fresh.Version.game -and $roundTrip.engine -ceq $fresh.Version.engine) 'Version JSON roundtrip drifted'

$package = Read-Parser 'package-windows.ps1'
$release = Read-Parser 'release.ps1'
$releaseProbe = Safe-BindingProbe $release 'if ($EngineRevision -and ($Resume'
$packageProbe = Safe-BindingProbe $package 'if ($EngineRevision -and !$RunId)'
Require ((& $releaseProbe -EngineRevision 'r2') -ceq 'r2') 'Fresh local release should bind the revision'
Require ((& $packageProbe -RunId '20261217-011234-12' -EngineRevision 'r2') -ceq 'r2') 'Fresh named package should bind the revision'
Require ([string]::IsNullOrEmpty((& $releaseProbe))) 'Default release must not pick any revision'
Require ([string]::IsNullOrEmpty((& $packageProbe))) 'Default packaging must not pick any revision'
$invalidRevisions = @('','r','R2','r_2','r-2','r2/3','r2\3','r..','r 2','r"2','r2:stream',('r2' + [char]10),'r1234567890123456')
foreach ($invalid in $invalidRevisions) {
    Must-Reject { & $releaseProbe -EngineRevision $invalid } "Release allowed invalid revision $invalid"
    Must-Reject { & $packageProbe -RunId '20261217-011234-12' -EngineRevision $invalid } "Packaging allowed invalid revision $invalid"
}
Must-Reject { & $releaseProbe -EngineRevision 'r2' -Resume '20261217-011234-12' } 'Resume accepted a relabel'
Must-Reject { & $releaseProbe -EngineRevision 'r2' -Interactive } 'Interactive retry could accept a relabel'
Must-Reject { & $releaseProbe -EngineRevision 'r2' -PublishedEngineReceipt 'unused.json' } 'Retained receipt accepted a new engine ID'
Must-Reject { & $packageProbe -EngineRevision 'r2' } 'Unnamed package accepted a relabel'
$badSource = $identityArgs.Clone(); $badSource.ForgeCommit = 'ref: refs/heads/forge'
Must-Reject { Get-FabricPackageIdentity @badSource -EngineRevision 'r2' } 'Invalid Forge identity entered revised ID'
$badSource = $identityArgs.Clone(); $badSource.JavaVersion = '25.0.1/somewhere'
Must-Reject { Get-FabricPackageIdentity @badSource -EngineRevision 'r2' } 'Invalid Java identity entered revised ID'

$packageCode = $package.Extent.Text
$releaseCode = $release.Extent.Text
$publisherCode = (Read-Parser 'publish-update.ps1').Extent.Text
Require ($packageCode.Contains('$identity.Version | ConvertTo-Json') -and
    $packageCode.Contains('$zip = Join-Path $dist $identity.FullArchive') -and
    $packageCode.Contains('$gameZip = Join-Path $dist $identity.GameArchive') -and
    $packageCode.Contains('$engineZip = Join-Path $dist $identity.EngineArchive')) 'Packaging no longer consumes the shared identity'
Require ($packageCode.Contains('if ($EngineRevision -and (Test-Path -LiteralPath (Join-Path $root "dist\releases\$RunId")))') -and
    $releaseCode.Contains('$packageArgs.EngineRevision = $EngineRevision')) 'Fresh-run guard or revision forwarding went missing'
Require ($packageCode.Contains('New-Item -ItemType Directory -Path $dist -ErrorAction Stop') -and
    $packageCode.Contains("tar.exe -a -c -f " + '$zip' + " 'MTG Fabric'") -and
    $packageCode.Contains("'MTG Fabric/version.json'")) 'Version ZIP paths or exclusive revision staging went missing'
Require ($publisherCode.Contains('$engineTag = "engine-$($v.engine)"') -and
    $publisherCode.Contains('"MTG-Fabric-engine-$($v.engine).zip"')) 'Publisher no longer derives names from version.json'
Write-Host "Engine revision: $checks offline checks passed (no package or publish)."
