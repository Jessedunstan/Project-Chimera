<#
.SYNOPSIS
    Automated Far-LOD Horizon Mountain Impostor Proof Harvester for Project Chimera.
.DESCRIPTION
    Launches Godot with --capture-horizon-proof to verify that distant mountain landmarks
    outside the active 8-chunk (128m) voxel streaming perimeter are rendered as Far-LOD silhouettes
    without frame drops, saving visual proof to docs/dashboard/design_lab/testing/horizon_impostors/.
#>

$ErrorActionPreference = "Stop"
$OutputEncoding = [System.Text.Encoding]::UTF8
[Console]::OutputEncoding = [System.Text.Encoding]::UTF8

$GodotExe = "C:\Users\para-\chimera_tools\godot\Godot_v4.7.2-stable_mono_win64\Godot_v4.7.2-stable_mono_win64.exe"
$ProjectDir = "$PSScriptRoot\..\src\Chimera.Presentation.Godot"
$TargetDir = "$PSScriptRoot\..\TESTS\proofs\horizon_impostors"

if (-not (Test-Path $TargetDir)) {
    New-Item -ItemType Directory -Path $TargetDir -Force | Out-Null
}

Write-Host "===================================================================" -ForegroundColor Cyan
Write-Host "  PROJECT CHIMERA -- HORIZON MOUNTAIN IMPOSTOR PROOF HARVESTER" -ForegroundColor Cyan
Write-Host "===================================================================" -ForegroundColor Cyan
Write-Host "Launching Godot to verify Far-LOD horizon mountain silhouettes..." -ForegroundColor Yellow

$proc = Start-Process -FilePath $GodotExe `
    -ArgumentList "--path `"$ProjectDir`" res://Scenes/World.tscn -- --seed=3249654f4f44954 --capture-horizon-proof" `
    -PassThru -Wait

Write-Host "Godot finished with exit code: $($proc.ExitCode)" -ForegroundColor $(if ($proc.ExitCode -eq 0) { "Green" } else { "Red" })

$capturedFiles = Get-ChildItem -Path $TargetDir -Filter "*.png"
Write-Host "Captured Proof Screenshots: $($capturedFiles.Count)" -ForegroundColor Cyan
foreach ($f in $capturedFiles) {
    Write-Host " - $($f.Name) ($($f.Length) bytes, LastWrite: $($f.LastWriteTime))" -ForegroundColor White
}

if ($capturedFiles.Count -ge 1 -and $proc.ExitCode -eq 0) {
    Write-Host "[SUCCESS] Horizon mountain impostor proof screenshot harvested successfully!" -ForegroundColor Green
    exit 0
} else {
    Write-Host "[WARNING] Expected at least 1 screenshot, found $($capturedFiles.Count)." -ForegroundColor Yellow
    exit 1
}
