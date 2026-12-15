param([Parameter(Mandatory)][string]$Dist, [switch]$Prepare)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.IO.Compression.FileSystem
$v = Get-Content -LiteralPath "$Dist\MTG Fabric\version.json" -Raw | ConvertFrom-Json
if ($v.game -notmatch '^\d{4}\.\d{2}\.\d{2}\.\d{6}$' -or $v.engine -notmatch '^forge-[\w.-]+-java[\w.+-]+$') {
    throw 'Invalid package version. Rebuild before publishing.'
}
$full = @(Get-ChildItem -LiteralPath $Dist -Filter 'MTG-Fabric-20*.zip' -File)
if ($full.Count -ne 1) { throw "Expected one full archive in $Dist." }
$game = @('MTG Fabric.exe','MTG Fabric_Data/Managed/MTGFabric.Runtime.dll','engine/bridge/target/mtg-bridge.jar','engine/package.txt')
$engine = @('engine/runtime/bin/java.exe','engine/build/forge-gui/res/cardsfolder/cardsfolder.zip')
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
            if ($zip.GetEntry("MTG Fabric/$file").Length -le 0) { throw "$name missing $file" }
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
        if ($saved.$name -ne $hashes[$name]) { throw "$name changed since packaging. Rebuild before publishing." }
    }
}
Write-Host "Checked game $($v.game), engine $($v.engine) and full installer."
