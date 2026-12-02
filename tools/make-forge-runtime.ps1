# Builds a "runtime copy" of Forge's data folder for the game to use: build\forge-gui\res
#
# Why: Forge's card scripts are ~34,000 small .txt files. Opening that many files at every start is slow when
# antivirus or a file watcher checks each one (we measured 2.5 s on a good day, 55 s to 2+ minutes on a bad one).
# Forge's own releases ship the cards as ONE file, res\cardsfolder\cardsfolder.zip, and Forge reads it fast.
# Forge only uses the zip efficiently when the loose .txt files are NOT next to it, and vendor\forge must stay
# unchanged, so we build a copy: every other data folder is copied as-is, the cards become one zip.
#
# Usage (PowerShell, from the repo root):
#   .\tools\make-forge-runtime.ps1          # builds the copy if it is missing or Forge's commit changed
#   .\tools\make-forge-runtime.ps1 -Force   # rebuild anyway (e.g. after editing card scripts in vendor\forge)
#
# Unity uses build\forge-gui automatically when it exists (else vendor\forge\forge-gui, the slow way).
# build\ is git-ignored and can be deleted at any time; this script recreates it.
param([switch]$Force)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
Set-Location $root

$src = Join-Path $root 'vendor\forge\forge-gui\res'
$dst = Join-Path $root 'build\forge-gui\res'
$marker = Join-Path $root 'build\forge-gui\forge-commit.txt'
if (-not (Test-Path "$src\cardsfolder")) { throw "Forge data not found in $src. See DEVELOPMENT_STATUS.md (build instructions)." }

# The Forge commit identifies the data: rebuild only when it changes.
$commit = (Get-Content (Join-Path $root 'vendor\forge\.git\HEAD') -Raw).Trim()
if (-not $Force -and (Test-Path $marker) -and (Test-Path "$dst\cardsfolder\cardsfolder.zip") -and
    ((Get-Content $marker -Raw).Trim() -eq $commit)) {
    Write-Host "Up to date: build\forge-gui (Forge $($commit.Substring(0, 9))). Use -Force to rebuild."
    return
}

# Java's own 'jar' tool writes standard zip files (forward slashes, like Forge's release zip).
$jar = if ($env:JAVA_HOME -and (Test-Path "$env:JAVA_HOME\bin\jar.exe")) { "$env:JAVA_HOME\bin\jar.exe" }
       else { (Get-Command jar -ErrorAction SilentlyContinue).Source }
if (-not $jar) { throw "Java's 'jar' tool not found. Set JAVA_HOME to your JDK folder." }

Write-Host "1/2 Copying Forge's data folders (not the card scripts) to build\forge-gui\res ..."
# robocopy /MIR makes $dst an exact mirror of $src (it deletes files in $dst that are not in $src - only
# inside build\). /XD cardsfolder skips the card scripts. Exit codes below 8 mean success.
robocopy $src $dst /MIR /XD (Join-Path $src 'cardsfolder') /NFL /NDL /NJH /NJS /NP | Out-Null
if ($LASTEXITCODE -ge 8) { throw "robocopy failed (exit $LASTEXITCODE)." }

Write-Host "2/2 Packing the card scripts into one zip (about a minute) ..."
New-Item -ItemType Directory -Force "$dst\cardsfolder" | Out-Null
$tmp = Join-Path $root 'build\cardsfolder.zip.tmp'
if (Test-Path $tmp) { Remove-Item $tmp }
& $jar --create --no-manifest --file $tmp -C "$src\cardsfolder" .
if ($LASTEXITCODE -ne 0) { throw "jar failed (exit $LASTEXITCODE)." }
Move-Item -Force $tmp "$dst\cardsfolder\cardsfolder.zip"   # only a complete zip replaces the old one
Set-Content -Path $marker -Value $commit

$mb = [math]::Round((Get-Item "$dst\cardsfolder\cardsfolder.zip").Length / 1MB, 1)
Write-Host "OK: build\forge-gui\res\cardsfolder\cardsfolder.zip ($mb MB). Unity will use build\forge-gui from now on."
