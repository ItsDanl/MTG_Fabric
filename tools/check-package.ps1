param([Parameter(Mandatory)][string]$Dist, [switch]$Prepare, [switch]$PassThru)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.IO.Compression.FileSystem
$v = Get-Content -LiteralPath "$Dist\MTG Fabric\version.json" -Raw | ConvertFrom-Json
if ($v.game -notmatch '^\d{4}\.\d{2}\.\d{2}\.\d{6}$' -or $v.engine -notmatch '^forge-[\w.-]+-java[\w.+-]+$') {
    throw 'Invalid package version. Rebuild before publishing.'
}
$full = @(Get-ChildItem -LiteralPath $Dist -Filter 'MTG-Fabric-20*.zip' -File)
if ($full.Count -ne 1) { throw "Expected one full archive in $Dist." }
# The full installer and game update carry the bridge and its Forge modules; the engine
# update carries only Java and Forge data. Use Maven's pin, not any stale JAR in target/lib.
$root = Split-Path -Parent $PSScriptRoot
[xml]$bridgePom = Get-Content -LiteralPath (Join-Path $root 'bridge/pom.xml') -Raw
$forgeVersion = [string]$bridgePom.project.properties.'forge.version'
if ($forgeVersion -notmatch '^[\w.-]+$') { throw 'Invalid Forge version in bridge/pom.xml.' }
$forgeLibraries = 'ai', 'core', 'game', 'gui' | ForEach-Object { "engine/bridge/target/lib/forge-$_-$forgeVersion.jar" }
# These checks ensure the project's notice and source files are carried with both copies
# of Forge's JARs. They do not certify any third-party licensing obligations.
$notices = [ordered]@{
    'LICENSES/Fonts.md' = 'Fonts'
    'LICENSES/Sounds.md' = 'Audio'
    'LICENSES/UI.md' = 'UI'
    'LICENSES/Mats.md' = 'Mats'
}
$noticeHashes = @{}
if ($Prepare) {
    foreach ($name in $notices.Keys) {
        $origin = Join-Path $root "unity/Assets/MTGFabric/Resources/$($notices[$name])/LICENSES.md"
        $noticeHashes[$name] = (Get-FileHash -Algorithm SHA256 -LiteralPath $origin).Hash
    }
}
$source = @('source/bridge/pom.xml','source/bridge/src/mtgbridge/human/HumanGameServer.java','source/patches/README.md',
    'source/patches/forge-0001-shared-turns-individual-life.patch','source/patches/forge-0002-max-life-loss-per-turn.patch',
    'source/patches/forge-0003-free-mulligan-commander.patch')
$game = @('MTG Fabric.exe','MTG Fabric_Data/Managed/MTGFabric.Runtime.dll','engine/bridge/target/mtg-bridge.jar','engine/package.txt',
    'LICENSES/NOTICE.txt','LICENSES/Forge-GPL-3.0.txt') + $forgeLibraries + @($notices.Keys) + $source
$engine = @('engine/runtime/bin/java.exe','engine/runtime/legal/java.base/LICENSE','engine/build/forge-gui/res/cardsfolder/cardsfolder.zip')
$excludedFolders = @('Sounds','engine/content/devtests')
$archives = [ordered]@{
    $full[0].Name = $game + $engine
    "MTG-Fabric-game-$($v.game).zip" = $game
    "MTG-Fabric-engine-$($v.engine).zip" = $engine
}
$receipt = "$Dist\verified.json"
$hashes = [ordered]@{}
foreach ($name in $archives.Keys) {
    $path = Join-Path $Dist $name
    $zip = [IO.Compression.ZipFile]::OpenRead($path)
    try {
        foreach ($file in $archives[$name]) {
            $entry = $zip.GetEntry("MTG Fabric/$file")
            if (!$entry) { throw "$name missing $file" }
            if ($entry.Length -le 0) { throw "$name has empty $file" }
            if ($noticeHashes.ContainsKey($file)) {
                $stream = $entry.Open()
                try { $actual = (Get-FileHash -Algorithm SHA256 -InputStream $stream).Hash }
                finally { $stream.Dispose() }
                if ($actual -ne $noticeHashes[$file]) { throw "$name does not match repository notice $file" }
            }
        }
        foreach ($entry in $zip.Entries) {
            # Windows paths are case-insensitive, including archives written with backslashes.
            $member = $entry.FullName.Replace([char]92, [char]47).TrimEnd('/')
            foreach ($folder in $excludedFolders) {
                $prefix = "MTG Fabric/$folder"
                if ($member.Equals($prefix, [StringComparison]::OrdinalIgnoreCase) -or
                    $member.StartsWith("$prefix/", [StringComparison]::OrdinalIgnoreCase)) {
                    throw "$name contains excluded folder $folder"
                }
            }
        }
        if ($name -like 'MTG-Fabric-game-*' -and $zip.GetEntry('MTG Fabric/engine/runtime/bin/java.exe')) {
            throw 'Game download unexpectedly contains the Java runtime.'
        }
        $reader = [IO.StreamReader]::new($zip.GetEntry('MTG Fabric/version.json').Open())
        try { $inside = $reader.ReadToEnd() | ConvertFrom-Json } finally { $reader.Dispose() }
        if ($inside.game -ne $v.game -or $inside.engine -ne $v.engine) { throw "$name version mismatch" }
    } finally { $zip.Dispose() }
    $hashes[$name] = (Get-FileHash -Algorithm SHA256 -LiteralPath $path).Hash
}
if ($Prepare) {
    $hashes | ConvertTo-Json | Set-Content -LiteralPath $receipt -Encoding UTF8 -ErrorAction Stop
} else {
    $saved = Get-Content -LiteralPath $receipt -Raw | ConvertFrom-Json
    foreach ($name in $archives.Keys) {
        if ($saved.$name -isnot [string] -or
            ![string]::Equals($saved.$name, $hashes[$name], [StringComparison]::OrdinalIgnoreCase)) {
            throw "$name changed since packaging. Rebuild before publishing."
        }
    }
}
Write-Host "Checked game $($v.game), engine $($v.engine) and full installer."
if ($PassThru) { return $hashes }
