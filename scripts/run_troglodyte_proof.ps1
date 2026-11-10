<#
.SYNOPSIS
    Automated In-Game Troglodyte Wildlife Proof Harvester for Project Chimera Design Lab.
.DESCRIPTION
    Launches Godot directly into Scenes/TroglodyteProvingGround.tscn with --capture-proof-and-exit.
    Executes automated troglodyte wildlife cycles:
    1. Baseline ambient monitoring (Cavern Layer 1, flooded channel and Tower Cap mushroom trees).
    2. Dynamic hazard flood surge: troglodytes sensing rising water and scrambling up Tower Cap woody stems into glowing canopies.
    3. Buoyant water swimming across flooded channel with Archimedes buoyancy and bank climbing.
    Captures proof screenshots to docs/dashboard/design_lab/testing/09_subterranean_troglodytes/ and cleanly exits with exit code 0.
#>

$ErrorActionPreference = "Stop"
$OutputEncoding = [System.Text.Encoding]::UTF8
[Console]::OutputEncoding = [System.Text.Encoding]::UTF8

$GodotExe = "C:\Users\para-\chimera_tools\godot\Godot_v4.7.2-stable_mono_win64\Godot_v4.7.2-stable_mono_win64.exe"
$ProjectDir = "$PSScriptRoot\..\src\Chimera.Presentation.Godot"
$TargetDir = "$PSScriptRoot\..\docs\dashboard\design_lab\testing\09_subterranean_troglodytes"

if (-not (Test-Path $TargetDir)) {
    New-Item -ItemType Directory -Path $TargetDir -Force | Out-Null
}

Write-Host "===================================================================" -ForegroundColor Cyan
Write-Host "  PROJECT CHIMERA -- SUBTERRANEAN TROGLODYTES PROOF HARVESTER" -ForegroundColor Cyan
Write-Host "===================================================================" -ForegroundColor Cyan
Write-Host "Launching Godot to execute Troglodyte wildlife proofs..." -ForegroundColor Yellow

$proc = Start-Process -FilePath $GodotExe `
    -ArgumentList "--path `"$ProjectDir`" Scenes/TroglodyteProvingGround.tscn -- --capture-proof-and-exit" `
    -PassThru -Wait

Write-Host "Godot simulation finished with exit code: $($proc.ExitCode)" -ForegroundColor $(if ($proc.ExitCode -eq 0) { "Green" } else { "Red" })

$capturedFiles = Get-ChildItem -Path $TargetDir -Filter "*.png"
Write-Host "Captured Proof Screenshots: $($capturedFiles.Count)" -ForegroundColor Cyan
foreach ($f in $capturedFiles) {
    Write-Host " - $($f.Name) ($($f.Length) bytes, LastWrite: $($f.LastWriteTime))" -ForegroundColor White
}

if ($capturedFiles.Count -ge 3 -and $proc.ExitCode -eq 0) {
    Write-Host "[SUCCESS] Troglodyte proof screenshots harvested successfully!" -ForegroundColor Green
    exit 0
} else {
    Write-Host "[WARNING] Expected at least 3 screenshots, found $($capturedFiles.Count)." -ForegroundColor Yellow
    exit 1
}
